using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Buckle;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.CF.Effects;
using Robust.Shared.Map;
using Content.Shared.Actions;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;
using Content.Shared.Verbs;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Scent;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Sound.Components;
using Robust.Shared.Containers;
using Content.Shared.CF.Items;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>The right-click skill actions: Steal, Perform, Subsist, Track, Cover Tracks, Treat Poison and Repair.</summary>
[TestFixture]
[TestOf(typeof(CFSkillActionSystem))]
public sealed class CFSkillActionTest : GameTest
{
    private const int Extreme = 60;

    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSkillActionTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSkillActionTestHero
  id: CFSkillActionTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFSkillActionSystem Skills => SEntMan.System<CFSkillActionSystem>();

    /// <summary>A hero who cannot fail, or with <paramref name="modifier"/> negative cannot succeed, at anything.</summary>
    private EntityUid Hero(int x, int modifier = Extreme)
    {
        var hero = SEntMan.SpawnAttachedTo("CFSkillActionTestHero", _map.Local(x, 0));
        var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers;
        foreach (var ability in new[] { CFAbility.Strength, CFAbility.Dexterity, CFAbility.Constitution, CFAbility.Intelligence, CFAbility.Wisdom, CFAbility.Charisma })
        {
            scores[ability] = modifier;
        }

        return hero;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SqueezeNeedsTrainingAndCrossesOneTileOfRock(bool quick)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default, gap = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero(0);
            gap = SEntMan.SpawnAttachedTo("CFCaveCrevice", _map.Local(1, 0));
            Assert.That(Skills.StartSqueeze(hero, gap), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Acrobatics");
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).QuickSqueeze = quick;
            Assert.That(Skills.StartSqueeze(hero, gap));
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).Coordinates, Is.EqualTo(_map.Local(quick ? 2 : 0, 0)));
        });
        if (!quick)
            await RunSeconds(14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).Coordinates, Is.EqualTo(_map.Local(2, 0)));
            Assert.That(SEntMan.EntityExists(gap), "Crossing the gap does not destroy the wall.");
        });
    }

    [Test]
    public async Task SqueezeRechecksTheExitBeforeMoving()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default, gap = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero(0);
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Acrobatics");
            gap = SEntMan.SpawnAttachedTo("CFCaveCrevice", _map.Local(1, 0));
            Assert.That(Skills.StartSqueeze(hero, gap));
            SEntMan.SpawnAttachedTo("CFWallStone", _map.Local(2, 0));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).Coordinates, Is.EqualTo(_map.Local(0, 0)));
            Assert.That(Skills.StartSqueeze(hero, gap), Is.False);
        });
    }

    [Test]
    public async Task SqueezeReleasesTheCharacterIfTheCreviceIsMinedAway()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero(0);
            var state = SEntMan.EnsureComponent<CFSkillActionsComponent>(hero);
            state.Crevice = SEntMan.SpawnAttachedTo("CFCaveCrevice", _map.Local(1, 0));
            state.Wedged = true;
            SEntMan.DeleteEntity(state.Crevice);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(hero).Wedged, Is.False));
    }

    private static readonly ProtoId<CFFeatPrototype> PlantEvidence = "CFPlantEvidence";
    private static readonly ProtoId<CFFeatPrototype> Mug = "CFMug";

    [TestCase(true)]
    [TestCase(false)]
    public async Task PlantEvidenceMovesOneHeldCoinIntoAnEmptyPocket(bool shove)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0);
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            var outfit = SEntMan.SpawnAttachedTo("CFClothingCommonOutfit", _map.Local(1, 0));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(foe, outfit, "jumpsuit", silent: true));
            var previous = SEntMan.SpawnAttachedTo("CFRation", _map.Local(1, 0));
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(foe, previous, "pocket1", silent: true, force: true));
            var coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(0, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, coin));
            Assert.That(Skills.TryPlant(user, foe, coin), Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(PlantEvidence));
            Assert.That(Skills.TryPlant(user, foe, coin, shove: true), Is.False);
            SEntMan.GetComponent<CFCombatOptionsComponent>(user).AnyWeaponSneak = shove;
            Assert.That(Skills.TryPlant(user, foe, coin, shove));
            Assert.That(inventory.TryGetSlotEntity(foe, "pocket1", out var kept) && kept == previous);
            Assert.That(inventory.TryGetSlotEntity(foe, "pocket2", out var planted) && planted == coin);
            Assert.That(hands.IsHolding(user, coin), Is.False);
            Assert.That(Skills.TryPlant(user, foe, coin), Is.False, "A stale verb cannot plant it again.");
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
            Assert.That(SEntMan.System<CFActionPoolSystem>().MapPenalty(user, false) != 0, Is.EqualTo(shove));
        });
    }

    [Test]
    public async Task PlantEvidenceFailsWithoutDroppingTheItem()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0, -Extreme);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(PlantEvidence));
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            var coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(0, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, coin));
            Assert.That(Skills.TryPlant(user, Hero(2), coin), Is.False);
            Assert.That(Skills.TryPlant(user, foe, coin), Is.False, "An empty clothing slot provides no pockets.");
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(3f));
            var outfit = SEntMan.SpawnAttachedTo("CFClothingCommonOutfit", _map.Local(1, 0));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(foe, outfit, "jumpsuit", silent: true));
            Assert.That(Skills.TryPlant(user, foe, coin), Is.False);
            Assert.That(hands.IsHolding(user, coin));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MugOnlyStealsOnASneakAttack(bool sneak)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0);
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            combat.ArmorClass = -100;
            var loot = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(1, 0));
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(foe, loot, "pocket1", silent: true, force: true));
            Assert.That(Skills.TryMug(user, foe), Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(Mug));
            SEntMan.GetComponent<CFCombatOptionsComponent>(user).SneakAttack = sneak;
            SEntMan.System<CFConditionSystem>().SetOffGuardTo(foe, user, 6f);
            Assert.That(Skills.TryMug(user, foe));
            Assert.That(combat.CurrentHp, Is.InRange(1, 199));
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(user, loot), Is.EqualTo(sneak));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(1f));
            Assert.That(SEntMan.System<CFActionPoolSystem>().MapPenalty(user, false), Is.EqualTo(-5));
        });
    }

    private static readonly ProtoId<CFFeatPrototype> Sabotage = "CFSabotage";

    [TestCase("CFShortbow", 6)]
    [TestCase("CFCrossbow", 10)]
    [TestCase("CFArquebus", 10)]
    public async Task SabotageBreaksButCannotDestroyAHeldWeapon(string id, int threshold)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid item = default, owner = default;
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.Level = 10;
            combat.TrainedSkills.Add("Thievery");
            owner = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            SEntMan.GetComponent<CFAbilityScoreComponent>(owner).AbilityModifiers[CFAbility.Intelligence] = Extreme;
            SEntMan.GetComponent<CFCombatantComponent>(owner).TrainedSkills.Add("Crafting");
            item = SEntMan.SpawnAttachedTo(id, _map.Local(1, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(owner, item));
            var wield = SEntMan.GetComponent<WieldableComponent>(item);
            Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((item, wield), owner));
            var baseline = new ShotAttemptedEvent { User = owner, Used = (item, SEntMan.GetComponent<GunComponent>(item)) };
            SEntMan.EventBus.RaiseLocalEvent(item, ref baseline);
            Assert.That(baseline.Cancelled, Is.False, "The weapon must be ready before it can be sabotaged.");
            Assert.That(Skills.Sabotage(user, owner, item), Is.Null);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(Sabotage));
            Assert.That(Skills.Sabotage(user, owner, item)!.Value.IsSuccess());
            var ranged = SEntMan.GetComponent<CFRangedWeaponComponent>(item);
            Assert.That(ranged.MechanismDamage, Is.EqualTo(threshold));
            Assert.That(Skills.Sabotage(user, owner, item), Is.Null);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
            var attempt = new ShotAttemptedEvent { User = owner, Used = (item, SEntMan.GetComponent<GunComponent>(item)) };
            SEntMan.EventBus.RaiseLocalEvent(item, ref attempt);
            Assert.That(attempt.Cancelled);

            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(item, owner, typeof(InteractionVerb))
                .Single(v => v.Text == Robust.Shared.Localization.Loc.GetString("cf-skill-repair"));
            verb.Act();
        });

        await RunSeconds(14);
        await Server.WaitAssertion(() =>
        {
            var ranged = SEntMan.GetComponent<CFRangedWeaponComponent>(item);
            Assert.That(ranged.MechanismDamage, Is.Zero);
            var attempt = new ShotAttemptedEvent { User = owner, Used = (item, SEntMan.GetComponent<GunComponent>(item)) };
            SEntMan.EventBus.RaiseLocalEvent(item, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);
        });
    }

    [Test]
    public async Task SabotageRespectsIncapacitationAndHasNoEffectOnSwords()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0, -Extreme);
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Thievery");
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(Sabotage));
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(foe).Level = 10;
            var bow = SEntMan.SpawnAttachedTo("CFShortbow", _map.Local(1, 0));
            var sword = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(1, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(foe, bow));
            Assert.That(hands.TryPickupAnyHand(foe, sword));
            Assert.That(Skills.Sabotage(user, foe, sword), Is.Null);
            Assert.That(Skills.Sabotage(user, foe, bow), Is.EqualTo(CFDegree.CriticalFailure));
            Assert.That(Skills.Sabotage(user, foe, bow), Is.Null);
            Assert.That(SEntMan.GetComponent<CFRangedWeaponComponent>(bow).MechanismDamage, Is.Zero);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
        });
    }

    private static readonly ProtoId<CFFeatPrototype> Magpie = "CFMagpieSnatch";

    [TestCase("hands")]
    [TestCase("range")]
    [TestCase("held")]
    public async Task MagpieSnatchRefusesInvalidTargetsBeforeCharging(string reason)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(Magpie));
            SEntMan.GetComponent<CFCombatantComponent>(user).SpeedFeet = 5;
            var target = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(reason == "range" ? 6 : 1, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            if (reason == "held")
                Assert.That(hands.TryPickupAnyHand(Hero(1), target));
            if (reason == "hands")
            {
                for (var i = 0; i < 2; i++)
                    Assert.That(hands.TryPickupAnyHand(user, SEntMan.SpawnAttachedTo("CFRation", _map.Local(0, 0))));
            }

            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(user).Single(a => SEntMan.HasComponent<CFMagpieSnatchComponent>(a.Owner));
            actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(3f));
            Assert.That(SEntMan.EnsureComponent<CFSkillActionsComponent>(user).SnatchTarget, Is.Null);
        });
    }

    [TestCase("snatch")]
    [TestCase("claimed")]
    [TestCase("detour")]
    [TestCase("wait")]
    public async Task MagpieSnatchOnlyCollectsTheSelectedLooseItemWithinTwoStrides(string mode)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        EntityUid user = default, coin = default, nearby = default, other = default;
        await Server.WaitAssertion(() =>
        {
            user = Hero(0);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(Magpie));
            SEntMan.GetComponent<CFCombatantComponent>(user).SpeedFeet = 10;
            coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(5, 0));
            nearby = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(0, 0));
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(user).Single(a => SEntMan.HasComponent<CFMagpieSnatchComponent>(a.Owner));
            actions.PerformAction(user, action, new CFActivityTargetEvent { Target = coin });
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).SnatchTarget, Is.EqualTo(coin));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(1f));
            if (mode == "claimed")
            {
                other = Hero(5);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(other, coin));
            }
        });

        await RunSeconds(mode == "wait" ? 7 : 1);
        await Server.WaitAssertion(() =>
        {
            var move = SEntMan.System<SharedTransformSystem>();
            if (mode == "detour")
                move.SetCoordinates(user, _map.Local(-1, 0));
            move.SetCoordinates(user, _map.Local(4, 0));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.IsHolding(user, coin), Is.EqualTo(mode == "snatch"));
            Assert.That(hands.IsHolding(user, nearby), Is.False);
            if (mode == "claimed")
                Assert.That(hands.IsHolding(other, coin));
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).SnatchTarget, Is.Null);
        });
    }

    [Test]
    public async Task PalmPicksUpEvenWhenOneObserverNotices()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0, 0);
            // Classless witnesses use commoner Perception unless their stat block specifies a modifier.
            var sharp = Hero(1);
            var distracted = Hero(-1);
            SEntMan.GetComponent<CFCombatantComponent>(sharp).PrintedPerception = Extreme;
            SEntMan.GetComponent<CFCombatantComponent>(distracted).PrintedPerception = -Extreme;
            SEntMan.EnsureComponent<CFSensesComponent>(sharp).Darkvision = true;
            SEntMan.EnsureComponent<CFSensesComponent>(distracted).Darkvision = true;
            var coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(0, 0));
            var sound = SEntMan.GetComponent<EmitSoundOnPickupComponent>(coin).Sound;
            Assert.That(Skills.TryPalm(user, coin, out var seen));
            Assert.That(seen, Does.Contain(sharp));
            Assert.That(seen, Does.Not.Contain(distracted));
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(user, coin));
            Assert.That(SEntMan.GetComponent<EmitSoundOnPickupComponent>(coin).Sound, Is.SameAs(sound));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task PalmRejectsAnAttendedItemOrOneWithBulkWithoutSpendingAnAction()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(0);
            var owner = Hero(1);
            var coin = SEntMan.SpawnAttachedTo("CFCopperCoin1", _map.Local(1, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(owner, coin));
            Assert.That(Skills.TryPalm(user, coin, out _), Is.False);
            Assert.That(hands.IsHolding(owner, coin));
            var bar = SEntMan.SpawnAttachedTo("CFCrowbar", _map.Local(0, 0));
            Assert.That(Skills.TryPalm(user, bar, out _), Is.False);
            var bag = SEntMan.SpawnAttachedTo("ClothingBackpack", _map.Local(0, 0));
            SEntMan.EnsureComponent<CFBulkComponent>(bag).Bulk = 0;
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(bar, containers.GetContainer(bag, "storagebase"), force: true));
            Assert.That(Skills.TryPalm(user, bag, out _), Is.False, "A container includes its contents.");
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(3f));
        });
    }

    [Test]
    public async Task StealTakesWhatIsInAPocket()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(1, 0));
            var loot = SEntMan.SpawnAttachedTo("CFRation", _map.Local(1, 0));
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(foe, loot, "pocket1", silent: true, force: true));

            Assert.That(Skills.TrySteal(hero, foe));
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(hero, loot), "The thief has it in hand.");
            Assert.That(inventory.TryGetSlotEntity(foe, "pocket1", out _), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(2f), "Steal is 1 action.");

            var ally = Hero(2);
            Assert.That(Skills.TrySteal(hero, ally), Is.False, "Nobody picks a friend's pocket.");
        });
    }

    [Test]
    public async Task AvertGazeProtectsOnlyWhenLookingAtTheSource()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, action = default;
        await Server.WaitAssertion(() =>
        {
            user = Hero(0, 0);
            action = SEntMan.Spawn("CFActFascinatingPerformance", MapCoordinates.Nullspace);
            var traits = SEntMan.GetComponent<CFTraitComponent>(action).Traits;
            var conditions = SEntMan.System<CFConditionSystem>();
            var normal = conditions.DefenseModifier(user, CFDefenseType.Will, traits);
            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(user, user, typeof(InteractionVerb))
                .Single(v => v.Text.StartsWith("Avert Gaze"));
            verb.Act();
            Assert.That(conditions.GazeDefenseModifier(user, CFDefenseType.Will, traits), Is.EqualTo(normal + 2));
            Assert.That(conditions.DefenseModifier(user, CFDefenseType.Will, traits), Is.EqualTo(normal));
            Assert.That(conditions.GazeDefenseModifier(user, CFDefenseType.Will, null), Is.EqualTo(normal));
            Assert.That(conditions.TryAvertGaze(user), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
            SEntMan.System<CFBonusSystem>().AddBonus(user, CFBonusStat.Will, CFBonusType.Circumstance, 3, 2f);
            Assert.That(conditions.GazeDefenseModifier(user, CFDefenseType.Will, traits), Is.EqualTo(normal + 3));
        });

        await RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var traits = SEntMan.GetComponent<CFTraitComponent>(action).Traits;
            Assert.That(conditions.GazeDefenseModifier(user, CFDefenseType.Will, traits),
                Is.EqualTo(conditions.DefenseModifier(user, CFDefenseType.Will, traits)));
            Assert.That(conditions.CanAvertGaze(user));
        });
    }

    [Test]
    public async Task HustleDoublesBothSpeedsAndStopsAtTheFirstAttack()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        float sprint = 0f, walk = 0f;
        await Server.WaitAssertion(() =>
        {
            user = Hero(0, 0);
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(user);
            sprint = speed.SprintSpeedModifier;
            walk = speed.WalkSpeedModifier;
            Assert.That(Skills.HustleLeft(user), Is.EqualTo(600f));
            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(user, user, typeof(InteractionVerb))
                .Single(v => v.Text.StartsWith("Hustle at double speed"));
            verb.Act();
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(sprint * 2f).Within(0.001f));
            Assert.That(speed.WalkSpeedModifier, Is.EqualTo(walk * 2f).Within(0.001f));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(user);
            var left = Skills.HustleLeft(user);
            Assert.That(left, Is.InRange(590f, 599.9f));
            Assert.That(Skills.SetHustle(user, false));
            Assert.That(Skills.HustleLeft(user), Is.EqualTo(left));
            Assert.That(Skills.SetHustle(user, true));
            var foe = SEntMan.SpawnAttachedTo("CFSkillActionTestFoe", _map.Local(2, 0));
            SEntMan.System<CFFightSystem>().NoteAttack(foe, user);
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).Hustling, Is.False);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(sprint).Within(0.001f));
            Assert.That(speed.WalkSpeedModifier, Is.EqualTo(walk).Within(0.001f));
            Assert.That(Skills.SetHustle(user, true), Is.False);
        });
    }

    [Test]
    public async Task HustleRunsOutAndWarmarchDoublesTheBudget()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = Hero(0, 2);
            var status = SEntMan.EnsureComponent<CFSkillActionsComponent>(user);
            Assert.That(Skills.HustleLeft(user), Is.EqualTo(1200f));
            SEntMan.GetComponent<CFCombatOptionsComponent>(user).Warmarch = true;
            Assert.That(Skills.HustleLeft(user), Is.EqualTo(2400f));
            status.HustledSeconds = 2399.9f;
            Assert.That(Skills.SetHustle(user, true));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).Hustling, Is.False);
            Assert.That(Skills.HustleLeft(user), Is.Zero);
            Assert.That(Skills.SetHustle(user, true), Is.False);
        });
    }

    [Test]
    public async Task HustleOnlyWorksOnFoot()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = Hero(0, 1);
            var walker = SEntMan.EnsureComponent<CFTerrainWalkerComponent>(user);
            walker.Water = CFWaterState.Swimming;
            Assert.That(Skills.SetHustle(user, true), Is.False);
            walker.Water = CFWaterState.Dry;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.TrueFlightUntil = System.TimeSpan.MaxValue;
            Assert.That(Skills.SetHustle(user, true), Is.False);
            combat.TrueFlightUntil = System.TimeSpan.Zero;
            Assert.That(Skills.SetHustle(user, true));
            combat.Size = CFSize.Small;
            var mount = SEntMan.SpawnAttachedTo("CFTrainedHorse", _map.Local(1, 0));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, mount));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).Hustling, Is.False);
            Assert.That(Skills.SetHustle(user, true), Is.False);
        });
    }

    [Test]
    public async Task WarmarchSalvagesOnlyAnOrdinaryFailureAndForagerWins()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var user = Hero(0);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            options.Warmarch = true;
            Skills.ResolveSubsist(user, CFDegree.CriticalFailure);
            Assert.That(hands.EnumerateHeld(user), Is.Empty);
            Assert.That(Skills.ResolveSubsist(user, CFDegree.Failure), Is.EqualTo(CFDegree.Failure));
            var food = hands.EnumerateHeld(user).Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(food).EntityPrototype?.ID, Is.EqualTo("CFScantRation"));

            var other = Hero(2);
            Skills.ResolveSubsist(other, CFDegree.Failure);
            Assert.That(hands.EnumerateHeld(other), Is.Empty);
            var better = SEntMan.GetComponent<CFCombatOptionsComponent>(other);
            better.Warmarch = better.Forager = true;
            Assert.That(Skills.ResolveSubsist(other, CFDegree.Failure), Is.EqualTo(CFDegree.Success));
            Assert.That(hands.EnumerateHeld(other).Select(item =>
                SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID), Is.EquivalentTo(new[] { "CFRation", "CFRation" }));
        });
    }

    [Test]
    public async Task PerformSubsistAndTrackFollowTheirChecks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var clumsy = Hero(2, -Extreme);

            // A natural 1 makes a critical success a success, so none of these ask for the critical.
            Assert.That(Skills.TryPerform(hero)?.IsSuccess(), Is.True);

            Assert.That(Skills.Subsist(hero).IsSuccess());
            var held = 0;
            foreach (var item in SEntMan.System<SharedHandsSystem>().EnumerateHeld(hero))
            {
                if (SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "CFRation")
                    held++;
            }

            Assert.That(held, Is.InRange(1, 2), "A success finds a ration, a critical success two.");

            // Forager turns the worst result into a success.
            SEntMan.System<CFCharacterFeatureSystem>().SetOption(clumsy, CFCombatOption.Forager);
            Assert.That(Skills.Subsist(clumsy), Is.EqualTo(CFDegree.Success));

            Assert.That(SEntMan.HasComponent<CFSmellerComponent>(hero), Is.False);
            Assert.That(Skills.Track(hero).IsSuccess());
            Assert.That(SEntMan.GetComponent<CFSmellerComponent>(hero).Sniffing, "A tracker sees the trails.");
            Assert.That(Skills.Track(clumsy).IsSuccess(), Is.False);
            Assert.That(SEntMan.HasComponent<CFSmellerComponent>(clumsy), Is.False);
        });
    }

    [Test]
    public async Task TreatPoisonHelpsTheNextSaveAndRepairMendsAShield()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var patient = Hero(1);

            // A creature with no class saves with its printed number: this low, the venom always takes hold.
            SEntMan.GetComponent<CFCombatantComponent>(patient).PrintedFortitude = -Extreme;
            var afflictions = SEntMan.System<CFAfflictionSystem>();
            afflictions.Expose(patient, "HuntingSpiderVenom");
            Assert.That(afflictions.Has(patient, CFConditionKind.Poisoned));

            Assert.That(Skills.Treat(hero, patient, CFConditionKind.Poisoned)?.IsSuccess(), Is.True);
            Assert.That(SEntMan.GetComponent<CFAfflictionsComponent>(patient).Active[0].TreatBonus, Is.InRange(2, 4));
            Assert.That(Skills.Treat(hero, hero, CFConditionKind.Poisoned), Is.Null, "Nothing to treat on a healthy creature.");

            var shieldUid = SEntMan.SpawnAttachedTo("CFSteelShield", _map.Local(0, 0));
            var shield = SEntMan.GetComponent<CFShieldComponent>(shieldUid);
            shield.Hp = 4;
            Skills.Repair(hero, (shieldUid, shield));
            Assert.That(shield.CurrentHp, Is.AnyOf(9, 14), "An untrained crafter restores 5, or 10 on a critical success.");

            var clumsy = Hero(2, -Extreme);
            shield.Hp = 20;
            Skills.Repair(clumsy, (shieldUid, shield));
            Assert.That(shield.CurrentHp, Is.LessThanOrEqualTo(20), "A critical failure never mends.");
        });
    }

    [Test]
    public async Task CoveringTracksHalvesSpeed()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            var before = speed.CurrentWalkSpeed;

            // The verb asks for training in Survival. The component is what halves the Speed and stops the trail.
            var skills = SEntMan.EnsureComponent<CFSkillActionsComponent>(hero);
            skills.CoveringTracks = true;
            SEntMan.System<Content.Shared.Movement.Systems.MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(hero);
            Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(before * CFSharedSkillActionSystem.CoverTracksSpeed).Within(0.01f));
        });
    }
}
