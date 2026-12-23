using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Cover;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Difficult terrain: what makes it, how much it slows, and the options that ignore it.</summary>
[TestFixture]
[TestOf(typeof(CFTerrainSystem))]
public sealed class CFTerrainTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFTerrainTestHero
  components:
  - type: CFCombatant
    level: 5
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFTerrainTestHero
  id: CFTerrainTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private static readonly ProtoId<CFHeritagePrototype> TunnelRat = "TunnelRat";
    private CFTerrainSystem Terrain => SEntMan.System<CFTerrainSystem>();

    private EntityUid Spawn(int x, string id = "CFTerrainTestHero")
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private void Give(EntityUid mob, string feat)
    {
        SEntMan.System<CFCharacterFeatureSystem>().Apply(mob, Server.ProtoMan.Index<CFFeatPrototype>(feat).Grants, $"feat:{feat}");
    }

    private float Speed(EntityUid mob)
    {
        Terrain.Recheck(mob);
        return SEntMan.GetComponent<MovementSpeedModifierComponent>(mob).SprintSpeedModifier;
    }

    [Test]
    public async Task AcclimatedMountOnlyChangesAfterAnExpertPlansAndRests()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            const string feat = "CFAcclimatedMount";
            var hero = Spawn(0);
            var build = new CFCharacterBuildData
            {
                Level = 5, Class = "Champion", ClassFeat = "CFFaithfulSteed",
                ClassFeatLevel4 = feat, PetId = "CFPetHorse",
            };
            var option = Server.ProtoMan.Index<CFFeatPrototype>(feat);
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, "Human", option, 5), Is.False);
            build.ClassTrainedSkills.Add("Survival");
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, "Human", option, 5));
            var allowed = CFOptionChoices.Allowed(Server.ProtoMan, option.Choices.Single(), build, "Human");
            Assert.That(allowed, Does.Contain("Forest"));
            Assert.That(allowed, Does.Not.Contain("Aquatic"));
            Assert.That(allowed, Does.Not.Contain("Sky"));

            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(hero);
            xp.AncestryId = "Human";
            xp.Build = build;
            var forest = new CFOptionPick { Source = feat, Value = "Forest" };
            xp.OptionPicks.Add(forest);
            build.OptionPicks.Add(forest.Copy());
            Give(hero, feat);

            var steed = Spawn(1, "CFCompanionHorse");
            SEntMan.System<CFCompanionSystem>().Bind(hero, steed);
            SEntMan.GetComponent<CFCompanionComponent>(steed).PetId = build.PetId;
            var terrain = SEntMan.EnsureComponent<CFDifficultTerrainComponent>(Spawn(1, "CFTrainingDummy"));
            terrain.Cause = CFTerrainCause.Plants;
            Assert.That(Speed(steed), Is.EqualTo(1f));
            terrain.Greater = true;
            Assert.That(Speed(steed), Is.EqualTo(0.5f));
            terrain.Greater = false;

            var daily = SEntMan.System<CFDailyChoiceSystem>();
            var desert = new CFOptionPick { Source = feat, Value = "Desert" };
            Assert.That(daily.TrySetPlan(hero, new() { desert }), Is.False);
            build.SkillIncreaseLevel3 = "Survival";
            Assert.That(daily.TrySetPlan(hero, new() { new CFOptionPick { Source = feat, Value = "Sky" } }), Is.False);
            Assert.That(daily.TrySetPlan(hero, new() { desert }));
            Assert.That(Speed(steed), Is.EqualTo(1f));
            daily.Apply(hero);
            Assert.That(Speed(steed), Is.EqualTo(0.5f));
            terrain.Cause = CFTerrainCause.Sand;
            Assert.That(Speed(steed), Is.EqualTo(1f));
        });
    }

    [TestCase("CFRagingAthlete", 30)]
    [TestCase("CFFlamboyantAthlete", 15)]
    public async Task AthleticMovementLastsOnlyDuringRageOrPanache(string feat, int feet)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            SEntMan.SpawnAttachedTo("FloorWaterEntity", _map.Local(0, 0));
            var hero = Spawn(0);
            Give(hero, feat);
            SEntMan.GetComponent<CFCombatantComponent>(hero).SpeedFeet = 30;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            var activities = SEntMan.System<CFActivitySystem>();
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            void Check(bool active)
            {
                options.Raging = active && feat == "CFRagingAthlete";
                options.Panache = active && feat == "CFFlamboyantAthlete";
                Terrain.Recheck(hero);
                Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).ActiveSwimFeet, Is.EqualTo(active ? feet : 0));
                Assert.That(activities.LeapTiles(hero), Is.EqualTo(active ? 4 : 3));
                Assert.That(maneuvers.VerticalLeapFeet(hero), Is.EqualTo(active ? 5 : 3));
                Assert.That(maneuvers.JumpDc(hero, 30), Is.EqualTo(active ? 20 : 30));
            }

            Check(false);
            Check(true);
            Check(false);
        });
    }

    [Test]
    public async Task FloodedTerrainDistinguishesSteppingFromIgnoringTheSlowdown()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var tile = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(0, 0));
            var terrain = SEntMan.EnsureComponent<CFDifficultTerrainComponent>(tile);
            terrain.Cause = CFTerrainCause.Water;
            var hero = Spawn(0);
            Give(hero, "CFMarshRunner");
            Assert.That(Speed(hero), Is.EqualTo(0.5f));
            Assert.That(Terrain.CanStep(hero), Is.False);
            SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).SwimFeet = 15;
            Assert.That(Terrain.CanStep(hero));
            Assert.That(Speed(hero), Is.EqualTo(0.5f));
            Give(hero, "CFConvergentTides");
            Assert.That(Speed(hero), Is.EqualTo(0.5f));
            SEntMan.EnsureComponent<CFActiveStanceComponent>(hero).Stance = "CFActArcaneCascade";
            Assert.That(Speed(hero), Is.EqualTo(1f));
            terrain.Cause = CFTerrainCause.Stone;
            Assert.That(Speed(hero), Is.EqualTo(0.5f));
            Assert.That(Terrain.CanStep(hero), Is.False);
        });
    }

    [TestCase("WoodlandElf")]
    [TestCase("WoodstalkerLizardfolk")]
    public async Task ForestCoverNeedsNaturalFoliageAndLastsUntilLeavingIt(string heritage)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn(0);
            var foe = Spawn(3, "CFTerrainTestFoe");
            var grants = Server.ProtoMan.Index<CFHeritagePrototype>(heritage).Grants;
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, grants, $"heritage:{heritage}");
            var cover = SEntMan.System<CFCoverSystem>();
            Assert.That(cover.CanTakeCover(hero), Is.False);
            var bush = SEntMan.SpawnAttachedTo("CFHighBush", _map.Local(0, 0));
            var terrain = SEntMan.GetComponent<CFDifficultTerrainComponent>(bush);
            terrain.Magical = true;
            Assert.That(cover.CanTakeCover(hero), Is.False);
            terrain.Magical = false;
            Give(hero, "CFForestPassage");
            Assert.That(Speed(hero), Is.EqualTo(1f).Within(0.01));
            Assert.That(cover.Cover(hero, foe), Is.EqualTo(CFCover.None));
            Assert.That(cover.TryTakeCover(hero));
            Assert.That(cover.Cover(hero, foe, ranged: false), Is.EqualTo(CFCover.Standard));
            Assert.That(cover.StealthBonus(hero, foe), Is.EqualTo(2));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, _map.Local(1, 0));
            Assert.That(cover.Cover(hero, foe), Is.EqualTo(CFCover.None));
        });
    }

    [TestCase("CFCaveScree", CFTerrainCause.Stone)]
    [TestCase("CFCavePinch", CFTerrainCause.Tight)]
    public async Task CaveTerrainRewardsTheRightTraining(string terrain, CFTerrainCause cause)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var obstacle = SEntMan.SpawnAttachedTo(terrain, _map.Local(0, 0));
            Assert.That(SEntMan.GetComponent<CFDifficultTerrainComponent>(obstacle).Cause, Is.EqualTo(cause));
            Assert.That(Speed(Spawn(0)), Is.EqualTo(0.5f).Within(0.01));
            var dwarf = Spawn(0);
            Give(dwarf, "CFRockRunner");
            var rat = Spawn(0);
            var grants = Server.ProtoMan.Index(TunnelRat).Grants;
            SEntMan.System<CFCharacterFeatureSystem>().Apply(rat, grants, "heritage:TunnelRat");
            Assert.That(Speed(dwarf), Is.EqualTo(cause == CFTerrainCause.Stone ? 1f : 0.5f).Within(0.01));
            Assert.That(Speed(rat), Is.EqualTo(cause == CFTerrainCause.Tight ? 1f : 0.5f).Within(0.01));
        });
    }

    [TestCase("CFSteadyBalance", "CFLooseRoots", true)]
    [TestCase("CFSteadyBalance", "CFUnsteadyRock", true)]
    [TestCase("CFJungleStrider", "CFLooseRoots", true)]
    [TestCase("CFJungleStrider", "CFUnstableMarsh", false)]
    [TestCase("CFRockRunner", "CFUnsteadyRock", true)]
    [TestCase("CFRockRunner", "CFLooseRoots", false)]
    [TestCase("CFMarshRunner", "CFUnstableMarsh", true)]
    [TestCase("CFMarshRunner", "CFUnsteadyRock", false)]
    public async Task BalanceTrainingOnlyWorksOnTheRightGround(string feat, string obstacle, bool trained)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn(0);
            var foe = Spawn(3, "CFTerrainTestFoe");
            Give(hero, feat);
            var ground = SEntMan.SpawnAttachedTo(obstacle, _map.Local(0, 0));
            var cause = SEntMan.GetComponent<CFDifficultTerrainComponent>(ground).Cause;
            Terrain.Recheck(hero);
            var walker = Terrain.Walker(hero);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(hero, foe), Is.EqualTo(!trained));
            Assert.That(CFTerrainSystem.BalanceResult(walker, cause, CFDegree.Success),
                Is.EqualTo(trained ? CFDegree.CriticalSuccess : CFDegree.Success));
            Assert.That(CFTerrainSystem.BalanceResult(walker, cause, CFDegree.Failure), Is.EqualTo(CFDegree.Failure));
        });
    }

    [Test]
    public async Task BalanceCostsNothingAtRestAndOneActionForContinuousInput()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn(0);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Dexterity] = 80;
            SEntMan.SpawnAttachedTo("CFUnsteadyRock", _map.Local(0, 0));
            Terrain.Recheck(hero);
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(Terrain.Walker(hero).Multiplier, Is.Zero);

            SEntMan.GetComponent<InputMoverComponent>(hero).HeldMoveButtons = MoveButtons.Right;
            Terrain.Recheck(hero);
            Terrain.Recheck(hero);
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction).Within(0.01));
            Assert.That(Terrain.Walker(hero).Multiplier, Is.Positive);
        });
    }

    [TestCase(80)]
    [TestCase(-80)]
    public async Task BalanceCostsOneActionAndClearsOnSafeGround(int dexterity)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn(0);
            var foe = Spawn(3, "CFTerrainTestFoe");
            var conditions = SEntMan.System<CFConditionSystem>();
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Dexterity] = dexterity;
            Assert.That(maneuvers.CanUse(hero, CFBasicAction.Balance), Is.False);
            SEntMan.SpawnAttachedTo("CFUnsteadyRock", _map.Local(0, 0));
            Terrain.Recheck(hero);
            Assert.That(conditions.IsOffGuardTo(hero, foe));
            Assert.That(maneuvers.TryUse(hero, CFBasicAction.Balance));
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction).Within(0.01));
            Assert.That(maneuvers.CanUse(hero, CFBasicAction.Balance), Is.False);
            var walker = Terrain.Walker(hero);
            Assert.That(walker.Multiplier > 0, Is.EqualTo(dexterity > 0));

            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, _map.Local(1, 0));
            Terrain.Recheck(hero);
            Assert.That(walker.BalancingOffGuard, Is.False);
            Assert.That(walker.Multiplier, Is.EqualTo(1f));
            Assert.That(walker.BalanceUntil, Is.EqualTo(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task BushesSlowByHalfAndLeafWallsByTwoThirds()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        float open = 0, bush = 0, leaves = 0, halfling = 0, halflingLeaves = 0, dwarf = 0;
        await Server.WaitPost(() =>
        {
            open = Speed(Spawn(0));

            SEntMan.SpawnAttachedTo("CFHighBush", _map.Local(1, 0));
            bush = Speed(Spawn(1));

            SEntMan.SpawnAttachedTo("CFWallLeaf", _map.Local(2, 0));
            leaves = Speed(Spawn(2));

            var wildwood = Spawn(1);
            Give(wildwood, "CFForestPassage");
            halfling = Speed(wildwood);

            var throughLeaves = Spawn(2);
            Give(throughLeaves, "CFForestPassage");
            halflingLeaves = Speed(throughLeaves);

            var rockRunner = Spawn(1);
            Give(rockRunner, "CFRockRunner");
            dwarf = Speed(rockRunner);
        });

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.EqualTo(1f).Within(0.01f));
            Assert.That(bush, Is.EqualTo(0.5f).Within(0.01f), "A bush is difficult terrain.");
            Assert.That(leaves, Is.EqualTo(1f / 3f).Within(0.01f), "A leaf wall is greater difficult terrain.");
            Assert.That(halfling, Is.EqualTo(1f).Within(0.01f), "Ignoring plants ignores the bush.");
            Assert.That(halflingLeaves, Is.EqualTo(0.5f).Within(0.01f), "Ignoring makes greater difficult terrain only difficult.");
            Assert.That(dwarf, Is.EqualTo(0.5f).Within(0.01f), "Rock Runner only ignores stone.");
        });
    }

    [Test]
    public async Task DeepSnowTilesAreDifficult()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        float snow = 0, deeper = 0;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            maps.SetTile(_map.Grid, grid, _map.Origin, new Tile(tiles["CFFloorSnowDeep"].TileId));
            maps.SetTile(_map.Grid, grid, _map.Origin + new Vector2i(1, 0), new Tile(tiles["CFFloorSnowDeepDeep"].TileId));
            snow = Speed(Spawn(0));
            deeper = Speed(Spawn(1));
        });

        Assert.Multiple(() =>
        {
            Assert.That(snow, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(deeper, Is.EqualTo(1f / 3f).Within(0.01f));
        });
    }

    [Test]
    public async Task NoStepInDifficultTerrainWithoutFeatherStep()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool open = false, plain = true, feather = false, lightPaws = false;
        float pawsSpeed = 0;
        await Server.WaitPost(() =>
        {
            open = Terrain.CanStep(Spawn(0));

            SEntMan.SpawnAttachedTo("CFHighBush", _map.Local(1, 0));
            var walker = Spawn(1);
            Terrain.Recheck(walker);
            plain = Terrain.CanStep(walker);

            var nimble = Spawn(1);
            Give(nimble, "CFFeatherStep");
            Terrain.Recheck(nimble);
            feather = Terrain.CanStep(nimble);

            var cat = Spawn(1);
            Terrain.IgnoreAllFor(cat, 6f);
            pawsSpeed = Speed(cat);
            lightPaws = Terrain.CanStep(cat);
        });

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.True);
            Assert.That(plain, Is.False, "A Step cannot be taken in difficult terrain.");
            Assert.That(feather, Is.True);
            Assert.That(lightPaws, Is.True, "Light Paws ignores the terrain, so its Step is fine.");
            Assert.That(pawsSpeed, Is.EqualTo(1f).Within(0.01f));
        });
    }

    [Test]
    public async Task DragonStanceCrossesTheFirstSquareFreely()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid monk = default;
        float first = 0;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFHighBush", _map.Local(1, 0));
            monk = Spawn(1);
            var stance = SEntMan.EnsureComponent<CFActiveStanceComponent>(monk);
            stance.Stance = "CFActDragonStance";
            first = Speed(monk);
        });

        await Pair.RunSeconds(1f);
        var later = 0f;
        await Server.WaitPost(() => later = Speed(monk));

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(1f).Within(0.01f), "The first square is free.");
            Assert.That(later, Is.EqualTo(0.5f).Within(0.01f), "After that the bush slows the monk.");
        });
    }

    [Test]
    public async Task HamperingStanceSlowsEnemiesBesideTheGuardian()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid foe = default, ally = default, far = default;
        await Server.WaitPost(() =>
        {
            var guardian = Spawn(0);
            Give(guardian, "CFHamperingStance");
            SEntMan.EnsureComponent<CFActiveStanceComponent>(guardian).Stance = "CFActHamperingStance";
            foe = Spawn(1, "CFTerrainTestFoe");
            ally = Spawn(1);
            far = Spawn(3, "CFTerrainTestFoe");
        });

        await Pair.RunSeconds(1f);
        float foeSpeed = 0, allySpeed = 0, farSpeed = 0;
        await Server.WaitPost(() =>
        {
            foeSpeed = Speed(foe);
            allySpeed = Speed(ally);
            farSpeed = Speed(far);
        });

        Assert.Multiple(() =>
        {
            Assert.That(foeSpeed, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(allySpeed, Is.EqualTo(1f).Within(0.01f), "Allies cross freely.");
            Assert.That(farSpeed, Is.EqualTo(1f).Within(0.01f), "Only the 5 feet around the guardian.");
        });
    }

    [Test]
    public async Task RiverCarvingMountainsProtectsAtRangeAndLeavesAShortLivedTrail()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid caster = default;
        EntityUid foe = default;
        await Server.WaitAssertion(() =>
        {
            caster = Spawn(0);
            foe = Spawn(3, "CFTerrainTestFoe");
            var spell = SEntMan.Spawn("CFRiverCarvingMountains", MapCoordinates.Nullspace);
            SEntMan.System<CFEffectSystem>().ResolveTarget(spell, caster, caster);
            var cover = SEntMan.System<CFCoverSystem>();
            Assert.That(cover.Cover(caster, foe), Is.EqualTo(CFCover.Lesser));
            Assert.That(cover.Cover(caster, foe, ranged: false), Is.EqualTo(CFCover.None));
            var river = SEntMan.GetComponent<CFRiverStrideComponent>(caster);
            Assert.That(river.RemainingTiles, Is.EqualTo(7));
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(caster, _map.Local(1, 0));
            Assert.That(river.RemainingTiles, Is.EqualTo(6).Within(0.01));
            transform.SetCoordinates(foe, _map.Local(0, 0));
            Assert.That(Speed(foe), Is.EqualTo(0.5f).Within(0.01));
            Assert.That(Terrain.Walker(foe).Water, Is.EqualTo(CFWaterState.Dry));
            transform.SetCoordinates(caster, _map.Local(0, 0));
            transform.SetCoordinates(caster, _map.Local(1, 0));
            Assert.That(river.Crossed, Has.Count.EqualTo(2));
            SEntMan.System<CFEffectSystem>().ResolveTarget(spell, caster, caster);
            Assert.That(river.RemainingTiles, Is.EqualTo(7));
            Assert.That(river.Crossed, Is.Empty);
        });
        await Pair.RunSeconds(7f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Terrain.RiverMist(caster), Is.False);
            Assert.That(Speed(foe), Is.EqualTo(1f).Within(0.01));
        });
    }

    [Test]
    public async Task SnowdriftSpellLeavesSnowAroundTheTarget()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var snow = 0;
        float speed = 0;
        await Server.WaitPost(() =>
        {
            var druid = Spawn(-1);
            var foe = Spawn(1, "CFTerrainTestFoe");
            var frostbite = SEntMan.Spawn("CFFrostbite", MapCoordinates.Nullspace);
            var active = SEntMan.EnsureComponent<CFActiveSpellshapeComponent>(druid);
            active.Shape = "CFActSnowdriftSpell";

            var spellshapes = SEntMan.System<CFSpellshapeSystem>();
            spellshapes.NoteCast(druid, SEntMan.GetComponent<CFSpellComponent>(frostbite));
            spellshapes.NoteAffected(druid, frostbite, foe);

            var lookup = SEntMan.System<EntityLookupSystem>();
            snow = lookup.GetEntitiesInRange(_map.Local(1, 0), 2f, LookupFlags.All)
                .Count(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "CFFillSnowdrift");
            speed = Speed(foe);
        });

        Assert.Multiple(() =>
        {
            Assert.That(snow, Is.EqualTo(9), "The target's tile and the eight around it.");
            Assert.That(speed, Is.EqualTo(0.5f).Within(0.01f));
        });
    }
}
