using Content.Shared.CF.Effects;
using Content.Shared.Interaction.Events;
using Content.IntegrationTests.Tests.CF.Character;
using Content.Shared.CF.Classes;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Charges.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>The Alchemist: versatile vials, Quick Alchemy, bomb training and the Bomber's splash.</summary>
[TestFixture]
[TestOf(typeof(CFQuickAlchemySystem))]
public sealed class CFAlchemistTest : GameTest
{
    private const int StartHp = 5000;

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    private static readonly EntProtoId Elixir = "CFElixirOfLifeMinor";
    private static readonly EntProtoId AcidVial = "CFVersatileVialAcid";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFAlchemistTestHero
  components:
  - type: CFCombatant
    level: 4
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Dexterity: 40
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFAlchemistTestHero
  id: CFAlchemistTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFQuickAlchemySystem Alchemy => SEntMan.System<CFQuickAlchemySystem>();

    private EntityUid Spawn(string id = "CFAlchemistTestHero", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private EntityUid Build(string cls, string choice)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        var build = new CFCharacterBuildData { Class = cls };
        build.ClassChoices.Add(choice);
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        return hero;
    }

    private bool HasAction(EntityUid hero, string id)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Any(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == id);
    }

    [Test]
    public async Task MethodologyAndFeatGrantSeparateLimitedKits()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid unused = default;
        await Server.WaitPost(() =>
        {
            var kits = SEntMan.System<CFPreparationKitSystem>();
            var investigator = Build("Investigator", "MethodAlchemicalSciences");
            var science = SEntMan.GetComponent<CFPreparationKitComponent>(investigator);
            Assert.That(science.Kind, Is.EqualTo(CFKitKind.Sciences));
            kits.Prepare(investigator, CFKitKind.Talismans, new() { 0 });
            kits.Prepare(investigator, CFKitKind.Sciences, new() { 255 });
            Assert.That(science.Used, Is.Zero);
            kits.Prepare(investigator, CFKitKind.Sciences, new() { 0 });
            Assert.That(science.Used, Is.EqualTo(1));
            Assert.That(SEntMan.System<SharedHandsSystem>().EnumerateHeld(investigator)
                .Any(item => SEntMan.HasComponent<TimedDespawnComponent>(item)), Is.True);

            var hero = Build("Thaumaturge", "ImplementAmulet");
            Assert.That(SEntMan.HasComponent<CFPreparationKitComponent>(hero), Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(hero,
                Server.ResolveDependency<IPrototypeManager>().Index<CFFeatPrototype>("CFTalismanEsoterica"));
            var kit = SEntMan.GetComponent<CFPreparationKitComponent>(hero);
            kits.Prepare(hero, CFKitKind.Talismans, new() { 0, 1 });
            kits.Prepare(hero, CFKitKind.Talismans, new() { 2 });
            Assert.That(kit.Used, Is.EqualTo(2));
            unused = kit.Temporary[1];
            SEntMan.EventBus.RaiseLocalEvent(kit.Temporary[0], new UseInHandEvent(hero));
            Assert.That(SEntMan.System<CFBonusSystem>().Total(hero, CFBonusStat.WeaponDice), Is.EqualTo(1));
            SEntMan.System<CFDailyUseSystem>().Restore(hero);
            Assert.That(kit.Used, Is.Zero);
        });
        await Server.WaitRunTicks(2);
        Assert.That(SEntMan.EntityExists(unused), Is.False);
    }

    [Test]
    public async Task DailySuppliesRespectLevelAndBudgetAndExpireAtRest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int rejected = -1, prepared = -1, limit = 0, reset = -1, spent = -1;
        EntityUid item = default;
        await Server.WaitPost(() =>
        {
            var hero = Build("Alchemist", "FieldBomber");
            var pool = SEntMan.GetComponent<CFVersatileVialsComponent>(Alchemy.VialAction(hero)!.Value);
            limit = Alchemy.DailyLimit(hero);
            var vials = Alchemy.Vials(hero);
            Alchemy.Prepare(hero, new() { 1, 7 });
            Alchemy.Prepare(hero, Enumerable.Repeat((byte) 1, limit + 1).ToList());
            rejected = pool.Prepared;
            Alchemy.Prepare(hero, Enumerable.Repeat((byte) 1, limit).ToList());
            Alchemy.Prepare(hero, new() { 2 });
            prepared = pool.Supplies.Count;
            item = pool.Supplies.First();
            spent = vials - Alchemy.Vials(hero);
            SEntMan.System<CFDailyUseSystem>().Restore(hero);
            reset = pool.Prepared;
        });

        await Server.WaitRunTicks(2);
        Assert.That(rejected, Is.Zero);
        Assert.That(prepared, Is.EqualTo(limit));
        Assert.That(spent, Is.Zero);
        Assert.That(reset, Is.Zero);
        Assert.That(SEntMan.EntityExists(item), Is.False);
    }

    [Test]
    public async Task AnAlchemistHasItsVialsAndIsTrainedWithBombs()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int vials = 0, most = 0, afterUse = 0, afterRest = 0;
        bool quick = false, quickVial = false, bomber = false;
        CFProficiencyRank alchemist = default, druid = default;
        await Server.WaitPost(() =>
        {
            var hero = Build("Alchemist", "FieldBomber");
            quick = HasAction(hero, "CFActQuickAlchemy");
            quickVial = HasAction(hero, "CFActQuickVial");
            bomber = SEntMan.GetComponent<CFCombatOptionsComponent>(hero).BomberField;
            most = Alchemy.MaxVials(hero);
            vials = Alchemy.Vials(hero);

            SEntMan.System<SharedChargesSystem>().TryUseCharge(Alchemy.VialAction(hero)!.Value);
            afterUse = Alchemy.Vials(hero);
            SEntMan.System<CFDailyUseSystem>().Restore(hero);
            afterRest = Alchemy.Vials(hero);

            var weapons = SEntMan.System<CFWeaponSystem>();
            var fire = Spawn("CFAlchemistsFireLesser");
            weapons.TryStats(fire, out var stats, thrown: true);
            alchemist = weapons.Rank(SEntMan.GetComponent<CFCombatantComponent>(hero), stats);
            druid = weapons.Rank(SEntMan.GetComponent<CFCombatantComponent>(Build("Druid", "OrderStorm")), stats);
        });

        Assert.Multiple(() =>
        {
            Assert.That(quick, Is.True);
            Assert.That(quickVial, Is.True);
            Assert.That(bomber, Is.True);
            Assert.That(most, Is.GreaterThanOrEqualTo(2));
            Assert.That(vials, Is.EqualTo(most), "The pool starts full");
            Assert.That(afterUse, Is.EqualTo(most - 1));
            Assert.That(afterRest, Is.EqualTo(most), "A long rest makes them all again");
            Assert.That(alchemist, Is.GreaterThanOrEqualTo(CFProficiencyRank.Trained), "Alchemical bombs are their own training");
            Assert.That(druid, Is.LessThan(CFProficiencyRank.Trained), "A bomb is a martial weapon to anyone else");
        });
    }

    [Test]
    public async Task QuickAlchemyMakesAShortLivedItemAndAVialGrowsWithLevel()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool held = false;
        int dice = 0, splash = 0;
        float bombLife = 0, elixirLife = 0, enduringLife = 0;
        await Server.WaitPost(() =>
        {
            var hero = Spawn();
            var vial = Alchemy.Make(hero, AcidVial, 6f, vial: true)!.Value;
            held = SEntMan.System<SharedHandsSystem>().IsHolding(hero, vial);
            dice = SEntMan.GetComponent<CFWeaponComponent>(vial).DamageDice;
            splash = SEntMan.GetComponent<CFBombComponent>(vial).Splash;
            bombLife = SEntMan.GetComponent<TimedDespawnComponent>(vial).Lifetime;

            elixirLife = SEntMan.GetComponent<TimedDespawnComponent>(Alchemy.Make(hero, Elixir, 6f, vial: false)!.Value).Lifetime;
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).EnduringAlchemy = true;
            enduringLife = SEntMan.GetComponent<TimedDespawnComponent>(Alchemy.Make(Spawn(x: 1), Elixir, 6f, vial: false)!.Value).Lifetime;
            enduringLife = SEntMan.GetComponent<TimedDespawnComponent>(Alchemy.Make(hero, Elixir, 6f, vial: false)!.Value).Lifetime;
        });

        Assert.Multiple(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(dice, Is.EqualTo(2), "Level 4: 2d6");
            Assert.That(splash, Is.EqualTo(2));
            Assert.That(bombLife, Is.EqualTo(6f));
            Assert.That(elixirLife, Is.EqualTo(6f));
            Assert.That(enduringLife, Is.EqualTo(12f), "Enduring Alchemy");
        });
    }

    [Test]
    public async Task ABombersSplashSparesItsAllies()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        int careless = 0, careful = 0;
        await Server.WaitPost(() =>
        {
            var strikes = SEntMan.System<CFStrikeSystem>();
            var weapons = SEntMan.System<CFWeaponSystem>();
            int AllyHurt(bool bomber)
            {
                var hero = Spawn();
                SEntMan.GetComponent<CFCombatOptionsComponent>(hero).BomberField = bomber;
                var ally = Spawn(x: 1);
                var most = 0;

                // A critical failure splashes nobody, so several throws.
                for (var i = 0; i < 6; i++)
                {
                    var foe = Spawn("CFAlchemistTestFoe", 1);
                    var bomb = Spawn("CFVersatileVialAcid");
                    weapons.TryStats(bomb, out var stats, thrown: true);
                    strikes.PerformStrike(hero, foe, stats, bomb, melee: false, countMap: false, fixedMap: 0);
                    most = System.Math.Max(most, StartHp - SEntMan.GetComponent<CFCombatantComponent>(ally).CurrentHp);
                    SEntMan.DeleteEntity(foe);
                }

                SEntMan.DeleteEntity(ally);
                SEntMan.DeleteEntity(hero);
                return most;
            }

            careless = AllyHurt(false);
            careful = AllyHurt(true);
        });

        Assert.Multiple(() =>
        {
            Assert.That(careless, Is.GreaterThan(0), "A bomb splashes whoever stands beside the target");
            Assert.That(careful, Is.EqualTo(0), "A Bomber's does not splash allies");
        });
    }
}
