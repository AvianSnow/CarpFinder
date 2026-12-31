using Robust.Shared.Prototypes;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.Physics;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Content.Server.CF.ZLevels.Ladder;
using Content.Shared.GameTicking;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Station.Components;
using Content.Server.Maps;
using Content.Shared.Atmos.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ghost;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// Stacked maps, falling through open air, stairs, ladders and holes. Levels are small bare maps built here and
/// joined into one network, as the station's own are at round start. Stairs are CrystallEdge's ramps and ladders
/// its wall ladders: the hero has no player, so the tests put it where a walker would be. A hole is an empty tile.
/// </summary>
[TestFixture]
[TestOf(typeof(CFZLevelsSystem))]
[TestOf(typeof(CFLadderCheckSystem))]
public sealed class CFZLevelTest : GameTest
{
    private const int Hp = 500;

    /// <summary>A fall of one level is 10 feet, which is 5 damage.</summary>
    private const int OneLevel = 5;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFZTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore

- type: entity
  parent: CFZTestHero
  id: CFZTestFaller
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60

- type: entity
  parent: CFSpellArea
  id: CFZTestBlast
  components:
  - type: CFAreaEffect
    shape: Burst
    sizeFeet: 10
    filter: All
  - type: CFDegreeEffects
    effects:
    - !type:CFDamageEffect
      flat: 5
      damageType: Fire
      scaleByDegree: false
";

    private readonly List<(MapId Map, Entity<MapGridComponent> Grid)> _levels = new();

    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();
    private CFLadderCheckSystem Checks => SEntMan.System<CFLadderCheckSystem>();
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    /// <summary>
    /// A level with a square of floor <paramref name="half"/> tiles each way from the middle, or none at all for open
    /// air. A hero with no player has no mover friction, so after a leap it slides on for as long as the test runs,
    /// and off the edge of the floor it would fall: the leap test asks for a wide one.
    /// </summary>
    private MapId Level(bool floor = true, int half = 4)
    {
        Maps.CreateMap(out var id);
        var grid = Maps.CreateGridEntity(id);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -half; x <= half; x++)
        {
            for (var y = -half; y <= half; y++)
            {
                // A level of open air keeps one far tile so the grid exists.
                var open = !floor && (x, y) != (half, half);
                if (!open)
                    Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        _levels.Add((id, grid));
        return id;
    }

    /// <summary>Joins levels into one network, from the lowest up.</summary>
    private void Combine(params MapId[] maps)
    {
        var network = Levels.CreateMapNetwork();
        var depths = new Dictionary<EntityUid, int>();
        for (var i = 0; i < maps.Length; i++)
        {
            depths[Maps.GetMapOrInvalid(maps[i])] = i;
        }

        Assert.That(Levels.TryAddMapsIntoNetwork(network, depths));
    }

    /// <summary>The map so many levels from this one, or null.</summary>
    private MapId? Offset(MapId map, int offset)
    {
        if (!Levels.TryMapOffset(Maps.GetMapOrInvalid(map), offset, out _, out var found))
            return null;

        return found.MapId;
    }

    /// <summary>Takes the floor out of that tile: a hole, or the way out at the top of stairs or a ladder.</summary>
    private void Open(MapId map, int x, int y)
    {
        var (_, grid) = _levels.Find(l => l.Map == map);
        Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), Tile.Empty);
    }

    private EntityCoordinates At(MapId map, int x, int y)
    {
        var (_, grid) = _levels.Find(l => l.Map == map);
        return Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y));
    }

    private EntityUid Hero(MapId map, int x = 0, int y = 0)
    {
        return SEntMan.SpawnAtPosition("CFZTestHero", At(map, x, y));
    }

    /// <summary>A hero that always fails its Reflex save at an opening (<see cref="Content.Shared.CF.ZLevels.Ledge.CFLedgeGraceSystem"/>), so it falls.</summary>
    private EntityUid Faller(MapId map, int x = 0, int y = 0)
    {
        return SEntMan.SpawnAtPosition("CFZTestFaller", At(map, x, y));
    }

    private Task Seconds(float seconds) =>
        Pair.RunTicksSync((int) (Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().TickRate * seconds));

    private MapId MapOf(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).MapID;

    private int Health(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    [SetUp]
    public void Reset()
    {
        _levels.Clear();
    }

    [TestCase(5, 0)]
    [TestCase(10, 5)]
    [TestCase(20, 10)]
    [TestCase(1500, 750)]
    [TestCase(5000, 750)]
    public void FallDamageFollowsTheRule(int feet, int damage)
    {
        Assert.That(CFFallRules.Damage(feet), Is.EqualTo(damage));
    }

    [TestCase(1f, 10)]
    [TestCase(2f, 20)]
    [TestCase(0.95f, 10)]
    public void TheLandingSpeedSaysHowFarItFell(float levels, int feet)
    {
        var speed = MathF.Sqrt(2 * 9.8f * levels);
        Assert.That(CFFallRules.FeetFromImpact(speed, 9.8f), Is.EqualTo(feet));
    }

    [Test]
    public async Task LevelsKnowTheirNeighbours()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);

            Assert.That(Offset(low, 1), Is.EqualTo(high));
            Assert.That(Offset(high, -1), Is.EqualTo(low));
            Assert.That(Offset(low, -1), Is.Null);
            Assert.That(Offset(high, 1), Is.Null);
            Assert.That(SEntMan.GetComponent<CFZMapComponent>(Maps.GetMapOrInvalid(high)).Depth, Is.EqualTo(1));
        });
    }

    /// <summary>Taking a level out of the middle of a stack leaves a hole: nothing skips over it.</summary>
    [Test]
    public async Task RemovingAMiddleLevelLeavesAHole()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var mid = Level();
            var high = Level();
            var network = Levels.CreateMapNetwork();
            var depths = new Dictionary<EntityUid, int>
            {
                { Maps.GetMapOrInvalid(low), 0 },
                { Maps.GetMapOrInvalid(mid), 1 },
                { Maps.GetMapOrInvalid(high), 2 },
            };
            Assert.That(Levels.TryAddMapsIntoNetwork(network, depths));

            Assert.That(Levels.TryRemoveMapsFromNetwork(network, new[] { Maps.GetMapOrInvalid(mid) }));

            Assert.That(Offset(low, 1), Is.Null);
            Assert.That(Offset(high, -1), Is.Null);
            Assert.That(Levels.TryGetLevelBounds(network.AsNullable(), out var min, out var max));
            Assert.That((min, max), Is.EqualTo((0, 2)));
        });
    }

    [Test]
    public async Task SteppingInAHoleFallsAndHurts()
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 0, 0);
            hero = Faller(high, 3, 3);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, At(high, 0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
        });

        // Its save at the opening fails, so it falls at once (CFLedgeGraceSystem). Not so long that it stands again.
        await Seconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(Health(hero), Is.EqualTo(Hp - OneLevel), "A 10-foot fall deals 5.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), "Taking fall damage leaves you prone.");
        });
    }

    [TestCase(1, true)]
    [TestCase(2, false)]
    public async Task ALeapClearsAHoleUnlessItLandsInIt(int holeX, bool clears)
    {
        MapId low = default;
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level(half: 40);
            high = Level(half: 40);
            Combine(low, high);
            Open(high, holeX, 0);
            hero = Faller(high, 0, 0);
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetWorldRotation(hero, new Vector2(1f, 0f).ToWorldAngle());
            SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
            SEntMan.System<CFActivitySystem>().Leap(hero);
        });

        await Seconds(4.5f);

        await Server.WaitAssertion(() =>
        {
            var pos = SEntMan.System<SharedTransformSystem>().GetWorldPosition(hero);
            Assert.That(MapOf(hero), Is.EqualTo(clears ? high : low), $"It came to rest at {pos}.");
        });
    }

    [Test]
    public async Task FallsPassThroughOpenAir()
    {
        MapId bottom = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            bottom = Level();
            var air = Level(floor: false);
            var sky = Level(floor: false);
            Combine(bottom, air, sky);
            hero = Hero(sky);
        });

        await Seconds(4.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(bottom));
            Assert.That(Health(hero), Is.EqualTo(Hp - 2 * OneLevel), "Two levels is 20 feet, which is 10 damage.");
        });
    }

    [Test]
    public async Task LooseFurnitureFallsThroughOpenAir()
    {
        MapId bottom = default;
        MapId air = default;
        EntityUid overAir = default;
        EntityUid onFloor = default;
        await Server.WaitPost(() =>
        {
            bottom = Level();
            air = Level(floor: false);
            Combine(bottom, air);
            overAir = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", At(air, 0, 0));
            onFloor = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", At(bottom, 2, 2));
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(overAir), Is.EqualTo(bottom), "A crate over nothing falls to the floor below.");
            Assert.That(MapOf(onFloor), Is.EqualTo(bottom), "A crate on a floor stays where it is.");
            Assert.That(SEntMan.GetComponent<CFZPhysicsComponent>(overAir).LocalPosition, Is.EqualTo(0f).Within(0.05f), "It comes to rest on the floor.");
        });
    }

    [Test]
    public async Task NothingBelowMeansNoFall()
    {
        MapId air = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            air = Level(floor: false);
            Combine(air, Level());
            hero = Hero(air);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(air), "With no level below there is nowhere to fall to.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
        });
    }

    /// <summary>
    /// A level here is a map holding a grid, as the Sky Castle's are. Its tiles change on the grid, not on the map,
    /// and what rests on a tile that is taken up must still fall.
    /// </summary>
    [Test]
    public async Task TakingUpTheFloorDropsWhatRestsOnIt()
    {
        MapId low = default;
        MapId high = default;
        EntityUid crate = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", At(high, 0, 0));
        });

        await Pair.RunTicksSync(60);
        await Server.WaitPost(() => Open(high, 0, 0));
        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(crate), Is.EqualTo(low), "The crate falls through the hole left under it.");
        });
    }

    /// <summary>
    /// Rising into a ceiling is not a fall. The creature drops one level back to its floor, which is 10 feet.
    /// </summary>
    [Test]
    public async Task HittingTheCeilingDoesNoFallDamage()
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            Combine(low, Level());
            hero = Hero(low);
        });

        await Pair.RunTicksSync(30);
        await Server.WaitPost(() => Levels.SetZVelocity(hero, 8f));
        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "The floor above holds it back.");
            Assert.That(Health(hero), Is.EqualTo(Hp - OneLevel), "Only the 10-foot drop back down hurts.");
        });
    }

    /// <summary>A map being edited in mapping is paused, and nothing on it may fall away while it is.</summary>
    [Test]
    public async Task NothingFallsOnAPausedMap()
    {
        MapId air = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var bottom = Level();
            air = Level(floor: false);
            Combine(bottom, air);
            Maps.SetPaused(air, true);
            hero = Hero(air);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(air));
        });
    }

    /// <summary>
    /// CrystallEdge's stairs: a stone ramp on the lower level at the tile given, climbing north, with the tile above
    /// its top left open on the upper level.
    /// </summary>
    private EntityUid Stairs(MapId low, MapId high, int x, int y)
    {
        Open(high, x, y);
        return SEntMan.SpawnAtPosition("CFZLevelStairsStone", At(low, x, y));
    }

    /// <summary>Puts the hero so far north of the middle of that tile on whatever level it is on now.</summary>
    private void Step(EntityUid hero, int x, int y, float north)
    {
        var coords = At(MapOf(hero), x, y).Offset(new Vector2(0, north));
        SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, coords);
        SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
    }

    [Test]
    public async Task StairsCarryYouUpToTheLevelAbove()
    {
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);

            hero = Hero(low, 0, -2);
            Step(hero, 0, 0, 0.45f);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high), "The top of the ramp is the floor of the level above.");
            Assert.That(Health(hero), Is.EqualTo(Hp), "Stairs do not hurt.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), Is.False);
        });
    }

    private void StartGrab(EntityUid puller, EntityUid target)
    {
        // Even a natural one only reduces this critical success to a success. The stairs
        // tests need an established hold and must exercise the real pull events once.
        SEntMan.GetComponent<CFCombatantComponent>(puller).PrintedSkills["Athletics"] = 60;
        var pool = SEntMan.GetComponent<CFActionPoolComponent>(puller);
        pool.Stamina = pool.MaxActions;
        Assert.That(SEntMan.System<PullingSystem>().TryStartPull(puller, target));
        Assert.That(SEntMan.System<CFConditionSystem>().IsGrabbing(puller, target), "The grab is made before the climb.");
    }

    /// <summary>
    /// A grab is not lost on the stairs: the pull carried up a level resumes as the same hold, with no new Grapple,
    /// which a grabber with no actions left could not make.
    /// </summary>
    [Test]
    public async Task AGrabCarriedUpALevelHoldsWithoutANewRoll()
    {
        MapId high = default;
        EntityUid puller = default;
        EntityUid target = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);

            puller = Hero(low, 0, -1);
            target = Hero(low, 0, -2);

            var pool = SEntMan.GetComponent<CFActionPoolComponent>(puller);
            pool.NpcRegenSeconds = 10000f;
            pool.RegenSeconds = 10000f;
            StartGrab(puller, target);

            // A creature with no player tries to Escape every 6 seconds, and the roll could win: not what is tested.
            SEntMan.GetComponent<CFConditionComponent>(target).NextEscape = TimeSpan.MaxValue;

            pool.Stamina = 0f;
            Step(puller, 0, 0, 0.45f);
            Assert.That(Levels.TryMoveUp(puller));
            Step(target, 0, 0, 0.45f);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(target), Is.EqualTo(high), "The one being pulled comes up the stairs too.");
            Assert.That(SEntMan.System<CFConditionSystem>().IsGrabbing(puller, target),
                "The hold carries over without a roll the grabber could not pay for.");
            Assert.That(SEntMan.GetComponent<PullerComponent>(puller).Pulling, Is.EqualTo(target));
        });
    }

    /// <summary>
    /// The pass on the Grapple roll is the climbing grabber's alone: while the one it held is carried up, anyone else
    /// who pulls it still has to win a grab, which a creature with no actions cannot pay for.
    /// </summary>
    [Test]
    public async Task OnlyTheClimbingGrabberSkipsTheRoll()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);

            var puller = Hero(low, 0, -1);
            var target = Hero(low, 0, -2);
            var stranger = Hero(low, 1, -2);

            var pulling = SEntMan.System<PullingSystem>();
            StartGrab(puller, target);
            Step(puller, 0, 0, 0.45f);
            Assert.That(Levels.TryMoveUp(puller));
            Assert.That(SEntMan.HasComponent<Content.Shared.CF.ZLevels.Pulling.CFZLevelPullingTransitionComponent>(target));

            var strangerPool = SEntMan.GetComponent<CFActionPoolComponent>(stranger);
            strangerPool.NpcRegenSeconds = 10000f;
            strangerPool.RegenSeconds = 10000f;
            strangerPool.Stamina = 0f;
            Assert.That(pulling.TryStartPull(stranger, target), Is.False,
                "A stranger with no actions cannot take the creature without a Grapple.");
        });
    }

    /// <summary>
    /// The renderer draws the levels below only where something can be seen through. Every grid in view counts: a
    /// lattice on a small grid over a floored one is an opening, and the floor of one grid covers the open sky past
    /// the edge of another. The old search looked only at the grid under the view's corner.
    /// </summary>
    [Test]
    public async Task AnOpeningOnAnyGridInViewCounts()
    {
        await Server.WaitAssertion(() =>
        {
            var level = Level(half: 12);
            var map = Maps.GetMapOrInvalid(level);
            var zLevels = SEntMan.System<CFSharedZLevelsSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();

            // A small grid over the big one's floor, east of the middle: plating, with a lattice at its middle.
            var side = Maps.CreateGridEntity(level);
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(side, new Vector2(5f, 0f));
            for (var x = 0; x <= 2; x++)
            {
                for (var y = 0; y <= 2; y++)
                {
                    var tile = (x, y) == (1, 1) ? tiles["Lattice"] : tiles["Plating"];
                    Maps.SetTile(side.Owner, side.Comp, new Vector2i(x, y), new Tile(tile.TileId));
                }
            }

            Assert.That(zLevels.HasOpeningInView(map, new Box2(-4f, -4f, 2f, 4f)), Is.False,
                "Floor right across the view hides the levels below.");
            Assert.That(zLevels.HasOpeningInView(map, new Box2(-4f, -4f, 9f, 4f)), Is.True,
                "The lattice on the small grid shows them, though the view's corner is on the big one.");

            Maps.SetTile(side.Owner, side.Comp, new Vector2i(1, 1), new Tile(tiles["Plating"].TileId));
            Assert.That(zLevels.HasOpeningInView(map, new Box2(-4f, -4f, 9f, 4f)), Is.False,
                "Round the small grid the big one's floor covers what would be open sky past its edge.");
            Assert.That(zLevels.HasOpeningInView(map, new Box2(8f, -4f, 15f, 4f)), Is.True,
                "Past the big grid's edge there is open sky.");
        });
    }

    /// <summary>Every ramp prototype, in every shape, spawns and is high ground.</summary>
    [TestCase("CFZLevelStairsWooden")]
    [TestCase("CFZLevelStairsWoodenCorner")]
    [TestCase("CFZLevelStairsWoodenCornerInner")]
    [TestCase("CFZLevelStairsStone")]
    [TestCase("CFZLevelStairsStoneCorner")]
    [TestCase("CFZLevelStairsStoneCornerInner")]
    [TestCase("CFZLevelStairsRoofRed")]
    [TestCase("CFZLevelStairsRoofRedCorner")]
    [TestCase("CFZLevelStairsRoofRedCornerInner")]
    [TestCase("CFZLevelStairsRoofGreen")]
    [TestCase("CFZLevelStairsRoofGreenCorner")]
    [TestCase("CFZLevelStairsRoofGreenCornerInner")]
    [TestCase("CFZLevelStairsRoofBlue")]
    [TestCase("CFZLevelStairsRoofBlueCorner")]
    [TestCase("CFZLevelStairsRoofBlueCornerInner")]
    [TestCase("CFZLevelStairsDirtCliff")]
    [TestCase("CFZLevelStairsDirtCliffCorner")]
    [TestCase("CFZLevelStairsDirtCliffCornerInner")]
    public async Task EveryRampIsHighGround(string id)
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var ramp = SEntMan.SpawnAtPosition(id, At(low, 0, 0));
            Assert.That(SEntMan.HasComponent<CFZLevelHighGroundComponent>(ramp));
            Assert.That(SEntMan.GetComponent<TransformComponent>(ramp).Anchored);
        });
    }

    /// <summary>
    /// The open tile over the top of a ramp is on no grid, and a level in the sky has no gravity of its own. Whoever is
    /// there stands on the ramp. Beside the ramp, and under the open sky of the lowest level, nothing holds anyone.
    /// </summary>
    [Test]
    public async Task ARampHoldsYouWhereTheLevelHasNoGravity()
    {
        MapId low = default;
        MapId high = default;
        EntityUid onRamp = default;
        EntityUid overFloor = default;
        EntityUid outside = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level(floor: false);
            Combine(low, high);
            SEntMan.SpawnAtPosition("CFZLevelStairsDirtCliff", At(low, 0, 0));
            onRamp = SEntMan.Spawn("CFZTestHero", new MapCoordinates(new Vector2(0.5f, 0.9f), high));
            overFloor = SEntMan.Spawn("CFZTestHero", new MapCoordinates(new Vector2(-2.5f, 0.5f), high));
            outside = SEntMan.Spawn("CFZTestHero", new MapCoordinates(new Vector2(20.5f, 0.5f), low));
        });

        await Pair.RunTicksSync(1);

        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.System<SharedGravitySystem>();
            Assert.That(MapOf(onRamp), Is.EqualTo(high));
            Assert.That(gravity.IsWeightless(onRamp), Is.False, "It stands on the ramp.");
            Assert.That(gravity.IsWeightless(overFloor), "Floor a whole level down holds nobody up.");
            Assert.That(gravity.IsWeightless(outside), "Off the edge of the lowest level there is only sky.");
        });
    }

    /// <summary>The slowdown of a slope is for whoever stands on it, and ends however it is left.</summary>
    [Test]
    public async Task ASlopeSlowsOnlyWhoeverStandsOnIt()
    {
        MapId low = default;
        MapId high = default;
        MapId elsewhere = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level(floor: false);
            elsewhere = Level();
            Combine(low, high);
            SEntMan.SpawnAtPosition("CFZLevelStairsDirtCliff", At(low, 0, 0));
            hero = SEntMan.Spawn("MobHuman", new MapCoordinates(new Vector2(0.5f, 0.33f), low));
        });

        float Pace() => SEntMan.GetComponent<MovementSpeedModifierComponent>(hero).SprintSpeedModifier;

        await Pair.RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Assert.That(Pace(), Is.LessThan(0.5f), "It stands on the steepest of the slope.");
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(hero, new MapCoordinates(new Vector2(0.5f, -0.2f), low));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Assert.That(Pace(), Is.EqualTo(1f), "It stands beside the ramp, a pixel or two over it.");
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(hero, new MapCoordinates(new Vector2(0.5f, 0.33f), low));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Assert.That(Pace(), Is.LessThan(0.5f));
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(hero, new MapCoordinates(new Vector2(0.5f, 0.5f), elsewhere));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(Pace(), Is.EqualTo(1f), "Taken off to a map with no levels."));
    }

    /// <summary>
    /// Whoever starts down a row of ramps and crosses from one tile to the next in the same step comes onto a new open
    /// tile with the slope already below. That is a step down, not a hole to catch oneself at.
    /// </summary>
    [Test]
    public async Task ComingOntoASlopeFromAboveIsNoHole()
    {
        MapId low = default;
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level(floor: false);
            Combine(low, high);
            SEntMan.SpawnAtPosition("CFZLevelStairsDirtCliff", At(low, 0, 0));
            hero = SEntMan.Spawn("CFZTestHero", new MapCoordinates(new Vector2(0.5f, 0.4f), high));
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(hero), Is.False, "It is not held over the slope.");
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(hero), Is.False);
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(Health(hero), Is.EqualTo(Hp), "A step down does not hurt.");
        });
    }

    [Test]
    public async Task StairsCarryYouDownWithoutAFall()
    {
        MapId low = default;
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);

            hero = Hero(high, 0, 2);
            Step(hero, 0, 0, 0.45f);
        });

        await Pair.RunTicksSync(15);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high), "The open tile over the top of the stairs is not a hole.");
        });

        // Down the ramp, a bit at a time, as a walker would.
        for (var north = 0.3f; north >= -0.45f; north -= 0.15f)
        {
            var at = north;
            await Server.WaitPost(() => Step(hero, 0, 0, at));
            await Pair.RunTicksSync(5);
        }

        await Server.WaitPost(() => Step(hero, 0, -1, 0f));
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "The foot of the ramp is the lower level.");
            Assert.That(Health(hero), Is.EqualTo(Hp), "Walking down is not a fall.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), Is.False);
        });
    }

    /// <summary>
    /// A stair rail over a two-tile opening, turned for a stair climbing <paramref name="climb"/>: its sides and its
    /// far end are rails a creature cannot cross, and its arrival end and both open tiles are clear. It holds its place
    /// over the empty tiles.
    /// </summary>
    [TestCase(0, 1)]
    [TestCase(1, 0)]
    [TestCase(0, -1)]
    [TestCase(-1, 0)]
    public async Task AStairRailClosesItsSidesAndFarEndInEveryDirection(int climbX, int climbY)
    {
        var climb = new Vector2i(climbX, climbY);
        var side = new Vector2i(climb.Y, -climb.X);
        EntityUid rail = default;
        await Server.WaitPost(() =>
        {
            var high = Level();
            Open(high, 0, 0);
            Open(high, -climb.X, -climb.Y);
            rail = SEntMan.SpawnAtPosition("CFStairOutline", At(high, 0, 0));
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(rail, CFHouseShaper.Turn(-climb));
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.System<SharedTransformSystem>();
            var matrix = xform.GetWorldMatrix(rail);
            var boxes = new List<Box2>();
            foreach (var fixture in SEntMan.GetComponent<FixturesComponent>(rail).Fixtures.Values)
            {
                Assert.That(fixture.Hard, $"Climbing {climb}: each rail is hard.");
                Assert.That(fixture.CollisionLayer & (int) CollisionGroup.MobMask, Is.Not.Zero,
                    $"Climbing {climb}: a walking creature is stopped by the rail.");
                // The loader turns each box into a polygon: the rail is the box round its corners in the world.
                var poly = (PolygonShape) fixture.Shape;
                var first = Vector2.Transform(poly.Vertices[0], matrix);
                var box = new Box2(first, first);
                for (var i = 1; i < poly.VertexCount; i++)
                {
                    box = box.ExtendToContain(Vector2.Transform(poly.Vertices[i], matrix));
                }

                boxes.Add(box);
            }

            var centre = xform.GetWorldPosition(rail);
            var back = centre - (Vector2) climb;
            bool Railed(Vector2 point) => boxes.Exists(box => box.Contains(point));
            Vector2 Off(Vector2 at, Vector2i way) => at + (Vector2) way * 0.46f;

            Assert.Multiple(() =>
            {
                Assert.That(Railed(Off(centre, side)) && Railed(Off(centre, -side)),
                    $"Climbing {climb}: both sides of the stair's tile are railed.");
                Assert.That(Railed(Off(back, side)) && Railed(Off(back, -side)),
                    $"Climbing {climb}: both sides of the tile behind it are railed.");
                Assert.That(Railed(Off(back, -climb)), $"Climbing {climb}: the far end is railed.");
                Assert.That(Railed(Off(centre, climb)), Is.False, $"Climbing {climb}: the end at the arrival is open.");
                Assert.That(Railed(centre) || Railed(back), Is.False, $"Climbing {climb}: the middle of the opening is open.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(rail).BodyType, Is.EqualTo(BodyType.Static),
                    $"Climbing {climb}: it holds its place over the open tiles.");
            });
        });
    }

    /// <summary>A rail round the opening does not stop anyone walking in from the arrival and down the stairs.</summary>
    [Test]
    public async Task AStairRailLetsYouWalkInAndDown()
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            Open(high, 0, -1);
            SEntMan.SpawnAtPosition("CFStairOutline", At(high, 0, 0));

            hero = Hero(high, 0, 2);
            Step(hero, 0, 0, 0.45f);
        });

        await Pair.RunTicksSync(15);

        for (var north = 0.3f; north >= -0.45f; north -= 0.15f)
        {
            var at = north;
            await Server.WaitPost(() => Step(hero, 0, 0, at));
            await Pair.RunTicksSync(5);
        }

        await Server.WaitPost(() => Step(hero, 0, -1, 0f));
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "Through the open end and down the ramp to the lower level.");
            Assert.That(Health(hero), Is.EqualTo(Hp), "Walking down past the rail is not a fall.");
        });
    }

    /// <summary>
    /// CrystallEdge's wall ladder on the lower level at that tile, hanging on a wall north of it, with the tile
    /// above it open. The grip zone is the wall side of its tile.
    /// </summary>
    private Entity<CFLadderCheckComponent> Ladder(MapId low, MapId high, int x, int y, int dc = 0)
    {
        SEntMan.SpawnAtPosition("CFWallStonebrick", At(low, x, y + 1));
        var ladder = SEntMan.SpawnAtPosition("CFWoodenLadder", At(low, x, y));
        Open(high, x, y);
        var check = SEntMan.GetComponent<CFLadderCheckComponent>(ladder);
        check.Dc = dc;
        return (ladder, check);
    }

    [Test]
    public async Task WalkingIntoALadderTakesHold()
    {
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            Ladder(low, high, 0, 0);

            hero = Hero(low, 0, -2);
            Step(hero, 0, 0, 0.2f);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFLadderClimberComponent>(hero), "Touching the wall side of the ladder tile takes hold.");
        });
    }

    /// <summary>
    /// The opening over a ladder is the way onto it, not a hazard: a creature that would pass any save at a hole is not
    /// put back on the floor, and goes down.
    /// </summary>
    [Test]
    public async Task SteppingIntoALaddersOpeningGoesDown()
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Ladder(low, high, 0, 0);

            hero = Hero(high, 0, -2);
            SEntMan.GetComponent<CFCombatantComponent>(hero).PrintedReflex = 60;
        });

        await Pair.RunTicksSync(10);
        // On the wall side of the opening, where the ladder hangs.
        await Server.WaitPost(() => Step(hero, 0, 0, 0.2f));
        await Seconds(3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "It was not caught and put back: it went down the ladder's opening.");
            Assert.That(Health(hero), Is.EqualTo(Hp), "Holding the ladder on the way, it took no fall.");
        });
    }

    /// <summary>
    /// Only the wall side of a ladder's opening, where the ladder hangs, takes hold of whoever steps in. The room side
    /// of the same opening is a hole like any other: a nimble creature catches itself there.
    /// </summary>
    [Test]
    public async Task TheRoomSideOfALaddersOpeningIsStillAHole()
    {
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            high = Level();
            Combine(low, high);
            Ladder(low, high, 0, 0);

            hero = Hero(high, 0, -1);
            SEntMan.GetComponent<CFCombatantComponent>(hero).PrintedReflex = 60;
        });

        await Pair.RunTicksSync(10);
        await Server.WaitPost(() => Step(hero, 0, 0, -0.4f));
        await Seconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high), "Out of the ladder's reach it rolled its save, made it, and is back on the floor.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
        });
    }

    [Test]
    public async Task AHardClimbIsAnAthleticsCheckWithFreeHands()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            var ladder = Ladder(low, high, 1, 1, dc: 90);
            var hero = Hero(low, 1, 0);
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Strength] = -60;

            var item = SEntMan.SpawnAtPosition("CFHoodedLantern", At(low, 1, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(hero, item, checkActionBlocker: false));
            Assert.That(Checks.TryGrip(ladder, hero), Is.False, "Climbing takes two free hands.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), Is.False, "Full hands are not a roll.");

            SEntMan.DeleteEntity(item);
            ladder.Comp.Verdicts.Clear();
            // A natural 20 promotes even this critical failure to a failure. Seed the synchronous roll.
            Server.ResolveDependency<IRobustRandom>().SetSeed(17);
            Assert.That(Checks.TryGrip(ladder, hero), Is.False, "A critical failure makes no progress.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), "From the ground it leaves you prone.");
            Assert.That(Checks.TryGrip(ladder, hero), Is.False, "The verdict holds for a while.");

            ladder.Comp.Verdicts.Clear();
            var options = SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero);
            options.ClimbSpeed = true;
            Assert.That(Checks.TryGrip(ladder, hero), "A climb Speed needs no check.");

            options.ClimbSpeed = false;
            ladder.Comp.Verdicts.Clear();
            options.RagingAthlete = options.Raging = true;
            Assert.That(Checks.TryGrip(ladder, hero), "Raging Athlete");
            options.Raging = false;
            ladder.Comp.Verdicts.Clear();
            options.FlamboyantAthlete = options.Panache = true;
            Assert.That(Checks.TryGrip(ladder, hero), "Flamboyant Athlete");
            options.Panache = false;
            ladder.Comp.Verdicts.Clear();
            ladder.Comp.Dc = 0;
            Assert.That(Checks.TryGrip(ladder, hero), "A trivial climb asks nothing.");
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task VerticalLeapSpendsOnceAndCannotRepeatInMidair(bool raging)
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            Combine(low, Level());
            var hero = Hero(low);
            var options = SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero);
            options.RagingAthlete = true;
            options.Raging = raging;
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 3f;
            var moves = SEntMan.System<CFManeuverSystem>();
            Assert.That(moves.TryVerticalLeap(hero));
            var z = SEntMan.GetComponent<CFZPhysicsComponent>(hero);
            var apex = z.Velocity * z.Velocity * CFFallRules.LevelFeet
                       / (2 * CFSharedZLevelsSystem.ZGravityForce * z.GravityMultiplier);
            Assert.That(apex, Is.EqualTo(raging ? 5f : 3f).Within(0.01f));
            Assert.That(moves.TryVerticalLeap(hero), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(3f - pool.StaminaPerAction));
        });
    }

    [Test]
    public async Task CriticalFailureOnTheWayDownLetsGo()
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            var ladder = Ladder(low, high, 1, 1, dc: 90);
            hero = Hero(low, 1, 1);
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Strength] = -60;

            // Coming down through the opening: the ladder is reached from near the ceiling.
            SEntMan.System<CFSharedZLevelsSystem>().SetZPosition(hero, 0.9f);
            // Use the same non-20 roll as the grounded check above.
            Server.ResolveDependency<IRobustRandom>().SetSeed(17);
            Assert.That(Checks.TryGrip(ladder, hero), Is.False, "A critical failure on the way down is a fall.");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero), Is.False, "Nothing to land prone on yet.");
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(SEntMan.HasComponent<CFLadderClimberComponent>(hero), Is.False, "It never took hold.");
        });
    }

    [Test]
    public async Task GhostsCanShiftLevels()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            var ghost = SEntMan.SpawnAtPosition("MobObserver", At(low, 0, 0));

            var mover = SEntMan.GetComponent<CFZLevelGhostMoverComponent>(ghost);
            Assert.That(mover.ZLevelUpActionEntity, Is.Not.Null, "The ghost should get its action buttons.");
            Assert.That(mover.ZLevelDownActionEntity, Is.Not.Null);
            Assert.That(Levels.TryMoveUp(ghost));
            Assert.That(MapOf(ghost), Is.EqualTo(high));
            Assert.That(Levels.TryMoveUp(ghost), Is.False, "There is nothing higher.");
        });
    }

    [Test]
    public async Task AreaEffectsStayOnTheirLevel()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);

            var caster = Hero(high, 3, 3);
            var sameLevel = Hero(high);
            var otherLevel = Hero(low);
            var blast = SEntMan.Spawn("CFZTestBlast");
            var xforms = SEntMan.System<SharedTransformSystem>();

            SEntMan.System<CFEffectSystem>().ResolveArea(blast, caster, xforms.ToMapCoordinates(At(high, 0, 0)));

            Assert.That(Health(sameLevel), Is.EqualTo(Hp - 5));
            Assert.That(Health(otherLevel), Is.EqualTo(Hp), "The same spot on another level is out of reach.");
        });
    }

    [Test]
    public async Task TestStationLoadsBothLevelsAndLinksThem()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>("CFZLevelTest"));
            SEntMan.System<GameTicker>().LoadGameMap(map, out var ground);

            var below = Offset(ground, -1);
            Assert.That(below, Is.Not.Null, "The cellar should load under the station.");

            var cellar = Maps.GetMapOrInvalid(below!.Value);
            Assert.That(SEntMan.GetComponent<MapAtmosphereComponent>(cellar).Space, Is.False, "Saved maps keep the sky air.");

            var ladders = 0;
            var ramps = 0;
            var query = SEntMan.AllEntityQueryEnumerator<TransformComponent>();
            while (query.MoveNext(out var uid, out var xform))
            {
                if (xform.MapID != below.Value)
                    continue;

                if (SEntMan.HasComponent<CFLadderComponent>(uid))
                    ladders++;
                if (SEntMan.HasComponent<CFZLevelHighGroundComponent>(uid))
                    ramps++;
            }

            Assert.That(ladders, Is.EqualTo(1), "The ladder hangs in the cellar and climbs to the ground.");
            Assert.That(ramps, Is.EqualTo(1), "The stairs stand in the cellar and climb to the ground.");

            Maps.InitializeMap(ground);
        });
    }

    /// <summary>
    /// The round map is the first stack built in the editor. It is loaded the way a round loads it, so this catches a
    /// level file that lost its air, or a ground that stock would not make a station of.
    /// </summary>
    [Test]
    public async Task TheRoundMapLoadsItsUpperLevelWithAirAndAStation()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>("CFDragonDungeon"));
            SEntMan.System<GameTicker>().LoadGameMap(map, out var ground);

            var above = Offset(ground, 1);
            Assert.That(above, Is.Not.Null, "The upper floor loads over the ground.");
            Assert.That(Offset(ground, -1), Is.Null, "Nothing is below the ground.");

            var upper = Maps.GetMapOrInvalid(above!.Value);
            Assert.That(SEntMan.TryGetComponent(upper, out MapAtmosphereComponent air) && !air.Space, "The upper floor has air.");
            Assert.That(SEntMan.TryGetComponent(upper, out GravityComponent gravity) && gravity.Enabled, "The upper floor has gravity.");

            var groundUid = Maps.GetMapOrInvalid(ground);
            Assert.That(SEntMan.HasComponent<StationMemberComponent>(groundUid), "The ground is the station, so jobs and spawn points work.");

            Maps.InitializeMap(ground);
        });
    }
}
