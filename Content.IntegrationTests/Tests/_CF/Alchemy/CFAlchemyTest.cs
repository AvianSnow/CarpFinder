using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Alchemy;
using Content.Server.CF.Character;
using Content.Server.CF.Crafting;
using Content.Server.CF.Temperature;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Overlays;
using Content.Shared.Placeable;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>
/// Potions drunk for their effects, and bombs thrown for a Strike that splashes. Brewing them is <c>CFBrewTest</c>. Ability modifiers are extreme, so a roll can only move one step from success.
/// </summary>
[TestFixture]
[TestOf(typeof(CFAlchemicalItemSystem))]
[TestOf(typeof(CFBombSystem))]
public sealed class CFAlchemyTest : GameTest
{
    private const int Extreme = 60;

    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFAlchemyTestHuman
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: MobHuman
  id: CFAlchemyTestEnemy
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private SharedInteractionSystem Interaction => SEntMan.System<SharedInteractionSystem>();

    private string Proto(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;

    /// <summary>A trained crafter with both crafting feats, at (0, 0).</summary>
    private EntityUid Brewer(int intelligence = Extreme, int dexterity = 0)
    {
        var mob = SEntMan.SpawnAttachedTo("CFAlchemyTestHuman", _map.Local(0, 0));
        var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(mob);
        abilities.AbilityModifiers[CFAbility.Intelligence] = intelligence;
        abilities.AbilityModifiers[CFAbility.Dexterity] = dexterity;
        SEntMan.GetComponent<CFCombatantComponent>(mob).TrainedSkills.Add(CFCraftingRules.Skill);
        var spawn = SEntMan.System<CFCharacterSpawnSystem>();
        spawn.ApplyFeat(mob, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFAlchemicalCrafting")));
        spawn.ApplyFeat(mob, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFMagicalCrafting")));
        return mob;
    }

    private async Task<EntityUid> Drink(string prototype)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        EntityUid bottle = default;
        await Server.WaitAssertion(() =>
        {
            hero = Brewer();
            SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp = 5;
            bottle = SEntMan.SpawnAttachedTo(prototype, _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, bottle, checkActionBlocker: false));
            Interaction.UseInHandInteraction(hero, bottle, checkCanUse: false, checkCanInteract: false);
        });
        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(bottle), "The drink consumes one bottle."));
        return hero;
    }

    [TestCase("CFHealingPotionLesser", 7, 21)]
    [TestCase("CFHealingPotionModerate", 13, 34)]
    public async Task StrongerHealingPotionsRestoreTheirPrintedRange(string prototype, int min, int max)
    {
        var hero = await Drink(prototype);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.InRange(5 + min, 5 + max)));
    }

    [Test]
    public async Task QuicknessAppliesHaste()
    {
        var hero = await Drink("CFPotionOfQuickness");
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFConditionSystem>().Has(hero, CFConditionKind.Quickened)));
    }

    [TestCase("CFPotionOfAcidResistanceLesser", "Acid", 5)]
    [TestCase("CFPotionOfAcidResistanceModerate", "Acid", 10)]
    [TestCase("CFPotionOfColdResistanceLesser", "Cold", 5)]
    [TestCase("CFPotionOfColdResistanceModerate", "Cold", 10)]
    [TestCase("CFPotionOfElectricityResistanceLesser", "Electricity", 5)]
    [TestCase("CFPotionOfElectricityResistanceModerate", "Electricity", 10)]
    [TestCase("CFPotionOfFireResistanceLesser", "Fire", 5)]
    [TestCase("CFPotionOfFireResistanceModerate", "Fire", 10)]
    [TestCase("CFPotionOfSonicResistanceLesser", "Sonic", 5)]
    [TestCase("CFPotionOfSonicResistanceModerate", "Sonic", 10)]
    public async Task ResistancePotionsProtectAgainstOneEnergy(string prototype, string energy, int amount)
    {
        var hero = await Drink(prototype);
        await Server.WaitAssertion(() =>
        {
            var bonuses = SEntMan.System<CFBonusSystem>();
            foreach (var type in new[] { "Acid", "Cold", "Electricity", "Fire", "Sonic" })
            {
                Assert.That(bonuses.ModifyDamage(hero, type, 20), Is.EqualTo(type == energy ? 20 - amount : 20), type);
            }
        });
    }

    [Test]
    public async Task DrinkingAPotionAppliesItsEffects()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        EntityUid elixir = default;
        await Server.WaitPost(() =>
        {
            hero = Brewer();
            elixir = SEntMan.SpawnAttachedTo("CFCheetahsElixirLesser", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, elixir, checkActionBlocker: false));
            Interaction.UseInHandInteraction(hero, elixir, checkCanUse: false, checkCanInteract: false);
        });

        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(elixir), "An elixir is drunk up.");
            Assert.That(SEntMan.System<CFBonusSystem>().TotalOfType(hero, CFBonusStat.Speed, CFBonusType.Status), Is.EqualTo(5), "Cheetah's Elixir: +5 feet of Speed.");
        });

        EntityUid escape = default;
        await Server.WaitPost(() =>
        {
            escape = SEntMan.SpawnAttachedTo("CFPotionOfEmergencyEscape", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, escape, checkActionBlocker: false));
            Interaction.UseInHandInteraction(hero, escape, checkCanUse: false, checkCanInteract: false);
        });

        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(escape));
            Assert.That(SEntMan.System<CFBonusSystem>().TotalOfType(hero, CFBonusStat.Speed, CFBonusType.Status), Is.EqualTo(40), "Status bonuses do not stack: the escape's +40 counts.");
            Assert.That(SEntMan.System<CFConditionSystem>().IsCalmed(hero), "Fleeing: no hostile actions for a minute.");
        });

        EntityUid darkvision = default;
        await Server.WaitPost(() =>
        {
            darkvision = SEntMan.SpawnAttachedTo("CFDarkvisionElixirLesser", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, darkvision, checkActionBlocker: false));
            Interaction.UseInHandInteraction(hero, darkvision, checkCanUse: false, checkCanInteract: false);
        });

        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(darkvision));
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(hero), "Darkvision Elixir: the drinker sees in the dark.");
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(hero).TimedDarkvision, "A human's darkvision from an elixir ends.");
        });
    }

    [Test]
    public async Task DarkvisionElixirUpgradesLowLightAndRestoresItOnExpiry()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        Color low = default;
        await Server.WaitAssertion(() =>
        {
            hero = Brewer();
            SEntMan.System<CFCharacterFeatureSystem>().GrantSense(hero, CFSense.LowLightVision);
            low = SEntMan.GetComponent<NightVisionComponent>(hero).LightingColor;
            var dose = SEntMan.SpawnAttachedTo("CFDarkvisionElixirLesser", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, dose, checkActionBlocker: false));
            Interaction.UseInHandInteraction(hero, dose, checkCanUse: false, checkCanInteract: false);
        });
        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFLightSystem>().SeesInDarkness(hero));
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(hero).LightingColor.A, Is.GreaterThan(low.A));
            var state = SEntMan.GetComponent<CFConditionComponent>(hero);
            var original = state.DarkvisionUntil;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyDarkvision(hero, 30f);
            Assert.That(state.DarkvisionUntil, Is.EqualTo(original));
            conditions.ApplyDarkvision(hero, 900f);
            Assert.That(state.DarkvisionUntil, Is.GreaterThan(original));
            state.DarkvisionUntil = TimeSpan.FromTicks(1);
        });
        await Pair.RunTicksSync(Timing.TickRate);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFLightSystem>().SeesInDarkness(hero), Is.False);
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(hero).LightingColor, Is.EqualTo(low));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RageAndTemporaryDarkvisionCanEndInEitherOrder(bool rageFirst)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Brewer();
            var actions = SEntMan.System<CFActivitySystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var light = SEntMan.System<CFLightSystem>();
            SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero).RageDarkvision = true;
            actions.SetRaging(hero, true);
            conditions.ApplyDarkvision(hero, 60f);
            if (rageFirst)
                actions.SetRaging(hero, false);
            else
                conditions.EndCondition(hero, CFConditionKind.Darkvision);

            Assert.That(light.SeesInDarkness(hero));
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(hero));
            if (rageFirst)
                conditions.EndCondition(hero, CFConditionKind.Darkvision);
            else
                actions.SetRaging(hero, false);

            Assert.That(light.SeesInDarkness(hero), Is.False);
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(hero), Is.False);
        });
    }

    [Test]
    public async Task TemporarySightPreservesExternalNightVision()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Brewer();
            var existing = SEntMan.EnsureComponent<NightVisionComponent>(hero);
            existing.LightingColor = Color.Green;
            existing.NoiseAmount = 0.25f;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyDarkvision(hero, 60f);
            conditions.EndCondition(hero, CFConditionKind.Darkvision);
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(hero).LightingColor, Is.EqualTo(Color.Green));
            Assert.That(existing.NoiseAmount, Is.EqualTo(0.25f));
        });
    }

    [Test]
    public async Task AThrownBombStrikesTheTargetAndSplashesItsNeighbour()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid thrower = default;
        EntityUid target = default;
        EntityUid neighbour = default;
        EntityUid bomb = default;
        int targetHp = 0;
        int neighbourHp = 0;
        await Server.WaitPost(() =>
        {
            thrower = Brewer(dexterity: Extreme);
            // Enemies with no mind, so they stand where the splash can be measured.
            target = SEntMan.SpawnAttachedTo("CFAlchemyTestEnemy", _map.Local(3, 0));
            neighbour = SEntMan.SpawnAttachedTo("CFAlchemyTestEnemy", _map.Local(4, 0));
            targetHp = SEntMan.GetComponent<CFCombatantComponent>(target).CurrentHp;
            neighbourHp = SEntMan.GetComponent<CFCombatantComponent>(neighbour).CurrentHp;
            bomb = SEntMan.SpawnAttachedTo("CFAlchemistsFireLesser", _map.Local(0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(target);
            SEntMan.System<ThrowingSystem>().TryThrow(bomb, new Vector2(5f, 0f), user: thrower);
        });

        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(bomb), "A bomb breaks on its Strike.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(target).CurrentHp, Is.LessThan(targetHp - 1), "The target takes the fire and the splash.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(neighbour).CurrentHp, Is.LessThan(neighbourHp), "The creature beside it takes the splash.");
            });
        });
    }
}
