using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// The planet below the Sky Castle, put under a bare map that stands in for the castle's: two levels of sky, then
/// ground laid region by region near players, sites far out at higher levels, a long fall from the top, and an
/// airship that sinks onto the ground and crushes what grew there.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFPlanetBelowTest : GameTest
{
    private const int Hp = 500;

    private static readonly Robust.Shared.Prototypes.ProtoId<Content.Shared.Maps.GameMapPrototype> Castle = "CFSkyCastle";

    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFPlanetTestFaller
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60
  - type: CFAbilityScore
";

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    /// <summary>A bare map at depth 0 with a planet under it, its middle over (0, 0).</summary>
    private async Task<(EntityUid Top, Entity<CFPlanetBelowComponent> Planet)> MakePlanet(int seed, System.Action<CFPlanetBelowComponent> setup = null)
    {
        EntityUid top = default;
        Entity<CFPlanetBelowComponent> planet = default;
        await Server.WaitPost(() =>
        {
            top = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            var holder = SEntMan.Spawn();
            var comp = SEntMan.AddComponent<CFPlanetBelowComponent>(holder);
            setup?.Invoke(comp);
            planet = (holder, comp);
            Planets.Begin(planet, top, Vector2.Zero, seed);
        });

        return (top, planet);
    }

    /// <summary>Runs ticks until no region is left to build.</summary>
    private async Task Built(params Entity<CFPlanetBelowComponent>[] planets)
    {
        for (var i = 0; i < 2000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = planets.Any(planet => Planets.Busy(planet.Comp)));
            if (!busy)
                return;

            await Pair.RunTicksSync(5);
        }

        Assert.Fail("The planet was still being built.");
    }

    private EntityUid Level(Entity<CFPlanetBelowComponent> planet, int depth)
    {
        Assert.That(SEntMan.System<CFZLevelsSystem>().TryGetMapAtDepth(planet.Comp.Network!.Value, depth, out var map),
            $"There is a level at depth {depth}.");
        return map;
    }

    private bool HasGround(Entity<CFPlanetBelowComponent> planet, Vector2i tile)
    {
        var surface = planet.Comp.SurfaceMap!.Value;
        var grid = SEntMan.GetComponent<MapGridComponent>(surface);
        return !SEntMan.System<SharedMapSystem>().GetTileRef(surface, grid, tile).Tile.IsEmpty;
    }

    private Task Seconds(float seconds) =>
        Pair.RunTicksSync((int) (Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().TickRate * seconds));

    [Test]
    public async Task TheStackGoesDownToTheSurface()
    {
        var (top, planet) = await MakePlanet(11, comp => comp.LoadMargin = 0);
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Level(planet, 0), Is.EqualTo(top), "The castle's map is depth 0.");
            Assert.That(planet.Comp.SurfaceDepth, Is.EqualTo(-7), "The ground is seven levels under the castle.");
            var high = Level(planet, -1);
            var low = Level(planet, -2);
            var surface = Level(planet, planet.Comp.SurfaceDepth);
            for (var depth = -1; depth > planet.Comp.SurfaceDepth; depth--)
            {
                Assert.That(SEntMan.HasComponent<CFPlanetGroundComponent>(Level(planet, depth)), Is.False, $"Depth {depth} is sky.");
            }

            // Grids for three tiers and the crowns over the third, on the levels just above the ground.
            Assert.That(planet.Comp.LevelGrids, Has.Count.EqualTo(4));
            for (var i = 0; i < planet.Comp.LevelGrids.Count; i++)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(planet.Comp.LevelGrids[i]).MapUid,
                    Is.EqualTo(Level(planet, planet.Comp.SurfaceDepth + 1 + i)));
            }

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFLongDropComponent>(high), "The first level of sky stands for the long drop.");
                Assert.That(SEntMan.HasComponent<CFLongDropComponent>(low), Is.False);
                Assert.That(surface, Is.EqualTo(planet.Comp.SurfaceMap));
                Assert.That(SEntMan.HasComponent<CFPlanetGroundComponent>(surface));
                Assert.That(SEntMan.HasComponent<CFVoidComponent>(surface), Is.False, "Nothing on the ground falls into the void.");
                Assert.That(SEntMan.HasComponent<CFVoidComponent>(high), "The sky is still sky.");
                Assert.That(HasGround(planet, new Vector2i(5, 5)), "The region under the castle is laid.");
                Assert.That(HasGround(planet, new Vector2i(127, 127)), "All of it.");
                Assert.That(HasGround(planet, new Vector2i(-5, 5)), Is.False, "LoadMargin 0 builds only the region under the castle.");
            });

            // Nothing grows on the landing field.
            var surfaceGrid = SEntMan.GetComponent<MapGridComponent>(surface);
            var maps = SEntMan.System<SharedMapSystem>();
            for (var x = 0; x < planet.Comp.LandingRadius; x++)
            {
                for (var y = 0; y < planet.Comp.LandingRadius; y++)
                {
                    var anchored = maps.GetAnchoredEntities(surface, surfaceGrid, new Vector2i(x, y));
                    Assert.That(anchored.MoveNext(out _), Is.False, $"Tile {x}, {y} of the landing field is clear.");
                }
            }
        });
    }

    [Test]
    public async Task ARegionIsBuiltWhereSomeoneStands()
    {
        var (_, planet) = await MakePlanet(12, comp => comp.LoadMargin = 0);
        await Built(planet);

        var far = new Vector2(300.5f, 10.5f);
        await Server.WaitPost(() =>
        {
            var surface = planet.Comp.SurfaceMap!.Value;
            var mob = SEntMan.SpawnAtPosition("CFPlanetTestFaller", new EntityCoordinates(surface, far));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, mob);
        });

        await Seconds(2);
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Comp.Started, Does.Contain(new Vector2i(2, 0)), "The region the player stands in was begun.");
            Assert.That(HasGround(planet, new Vector2i(300, 10)), "And has ground.");
            Assert.That(planet.Comp.Started, Does.Not.Contain(new Vector2i(-1, -1)), "Nobody stands near that one.");
        });
    }

    [Test]
    public async Task OneSeedOneWorld()
    {
        var (_, first) = await MakePlanet(13, comp => comp.LoadMargin = 0);
        var (_, second) = await MakePlanet(13, comp => comp.LoadMargin = 0);
        var (_, other) = await MakePlanet(14, comp => comp.LoadMargin = 0);
        await Built(first, second, other);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Describe(first), Is.EqualTo(Describe(second)), "The same seed lays the same ground.");
            Assert.That(Describe(first), Is.Not.EqualTo(Describe(other)), "Another seed lays other ground.");
        });
    }

    /// <summary>Every tile and anchored prototype of the region under the castle, as one string.</summary>
    private string Describe(Entity<CFPlanetBelowComponent> planet)
    {
        var surface = planet.Comp.SurfaceMap!.Value;
        var grid = SEntMan.GetComponent<MapGridComponent>(surface);
        var maps = SEntMan.System<SharedMapSystem>();
        var text = new System.Text.StringBuilder();
        for (var x = 0; x < planet.Comp.RegionSize; x++)
        {
            for (var y = 0; y < planet.Comp.RegionSize; y++)
            {
                var index = new Vector2i(x, y);
                text.Append(maps.GetTileRef(surface, grid, index).Tile.TypeId);
                var anchored = maps.GetAnchoredEntities(surface, grid, index);
                while (anchored.MoveNext(out var uid))
                {
                    text.Append(SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID);
                }

                text.Append(';');
            }
        }

        return text.ToString();
    }

    [Test]
    public async Task ASiteFarOutIsHarder()
    {
        var (_, planet) = await MakePlanet(15, comp =>
        {
            comp.LoadMargin = 0;
            comp.SiteChance = 1f;
            comp.Sites.Add(new CFPlanetSiteChance { Site = "Cave" });

            // No hills or trees, so whatever stands that the ground did not grow is the site's.
            comp.Terrain.HillThreshold = 2f;
            comp.Terrain.TreeChance = 0f;
        });

        await Server.WaitAssertion(() =>
        {
            var near = Planets.LevelOf(planet.Comp, new Vector2i(0, 0));
            var middle = Planets.LevelOf(planet.Comp, new Vector2i(2, 0));
            var far = Planets.LevelOf(planet.Comp, new Vector2i(5, 0));
            Assert.That(near, Is.InRange(0, 1));
            Assert.That(middle, Is.InRange(2, 3));
            Assert.That(far, Is.InRange(4, 5));
        });

        await Server.WaitPost(() => Planets.Queue(planet, new Vector2(600.5f, 10.5f)));
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            var surface = planet.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var maps = SEntMan.System<SharedMapSystem>();

            // Something stands in the far region that the ground did not grow there: the cave's walls.
            var box = Planets.BoxOf(planet.Comp, new Vector2i(4, 0));
            var built = 0;
            for (var x = box.Left; x < box.Right; x++)
            {
                for (var y = box.Bottom; y < box.Top; y++)
                {
                    var anchored = maps.GetAnchoredEntities(surface, grid, new Vector2i(x, y));
                    while (anchored.MoveNext(out var uid))
                    {
                        if (!SEntMan.HasComponent<CFPlanetFloraComponent>(uid))
                            built++;
                    }
                }
            }

            Assert.That(built, Is.GreaterThan(100), "A cave was built in the far region.");

            // The region under the castle holds no site, whatever the chance.
            var home = Planets.BoxOf(planet.Comp, new Vector2i(0, 0));
            for (var x = home.Left; x < home.Right; x++)
            {
                for (var y = home.Bottom; y < home.Top; y++)
                {
                    var anchored = maps.GetAnchoredEntities(surface, grid, new Vector2i(x, y));
                    while (anchored.MoveNext(out var uid))
                    {
                        Assert.That(SEntMan.HasComponent<CFPlanetFloraComponent>(uid),
                            $"Only the ground's own plants and rocks grow under the castle, not {SEntMan.ToPrettyString(uid)}.");
                    }
                }
            }
        });
    }

    [Test]
    public async Task AFallFromTheCastleHurtsLikeTwoHundredFeet()
    {
        var (top, planet) = await MakePlanet(16, comp => comp.LoadMargin = 0);
        await Built(planet);

        EntityUid faller = default;
        await Server.WaitPost(() =>
        {
            faller = SEntMan.SpawnAtPosition("CFPlanetTestFaller", new EntityCoordinates(top, new Vector2(5.5f, 5.5f)));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(faller);
        });

        await Seconds(14);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(faller).MapUid, Is.EqualTo(planet.Comp.SurfaceMap),
                "It fell all the way to the ground.");
            var hp = SEntMan.GetComponent<CFCombatantComponent>(faller).CurrentHp;
            Assert.That(Hp - hp, Is.EqualTo((70 + 200) / 2), "Seven levels and the long drop: 270 feet.");
            Assert.That(SEntMan.HasComponent<CFLongFallComponent>(faller), Is.False, "The extra feet were spent on landing.");
        });
    }

    [Test]
    public async Task AFallFromBelowTheSkyGetsNoExtra()
    {
        var (_, planet) = await MakePlanet(17, comp => comp.LoadMargin = 0);
        await Built(planet);

        EntityUid faller = default;
        await Server.WaitPost(() =>
        {
            faller = SEntMan.SpawnAtPosition("CFPlanetTestFaller", new EntityCoordinates(Level(planet, planet.Comp.SurfaceDepth + 1), new Vector2(5.5f, 5.5f)));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(faller);
        });

        await Seconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(faller).MapUid, Is.EqualTo(planet.Comp.SurfaceMap));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(faller).CurrentHp, Is.EqualTo(Hp - 5),
                "One level is 10 feet, which is 5.");
        });
    }

    [Test]
    public async Task AnAirshipSinksToTheSurface()
    {
        var (_, planet) = await MakePlanet(18, comp =>
        {
            comp.LoadMargin = 0;
            comp.LandingRadius = 40;
        });
        await Built(planet);

        EntityUid ship = default;
        EntityUid helm = default;
        EntityUid tree = default;
        await Server.WaitPost(() =>
        {
            var sky = Level(planet, planet.Comp.SurfaceDepth + 1);
            var mapId = SEntMan.GetComponent<MapComponent>(sky).MapId;
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var grid, offset: new Vector2(20, 20)),
                $"Failed to load {Ship}");
            ship = grid!.Value;

            var consoles = SEntMan.AllEntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship)
                    helm = uid;
            }

            Assert.That(helm, Is.Not.EqualTo(EntityUid.Invalid), "The airship has a helm.");

            // Something that grew on the ground right under the hull's middle: a hard wall standing in for a tree.
            var surface = planet.Comp.SurfaceMap!.Value;
            var surfaceGrid = SEntMan.GetComponent<MapGridComponent>(surface);
            var maps = SEntMan.System<SharedMapSystem>();
            var middle = SEntMan.System<SharedTransformSystem>().GetWorldPosition(ship);
            var under = maps.WorldToTile(surface, surfaceGrid, middle);
            tree = SEntMan.SpawnAtPosition("WallSolid", maps.GridTileToLocal(surface, surfaceGrid, under));
            SEntMan.EnsureComponent<CFPlanetFloraComponent>(tree);
        });

        await Server.WaitAssertion(() =>
        {
            var helms = SEntMan.System<CFAirshipHelmSystem>();
            Assert.That(helms.TryBegin(helm, null, false, out var why), $"The ship can sink onto the ground: {why}");
        });

        await Seconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(ship).MapUid, Is.EqualTo(planet.Comp.SurfaceMap),
                "The ship came down on the surface.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(ship).BodyType, Is.EqualTo(BodyType.Static),
                "It is set down, as on a planet.");
            Assert.That(SEntMan.Deleted(tree) || SEntMan.IsQueuedForDeletion(tree), "The hull crushed what grew under it.");
        });
    }

    [Test]
    public async Task TheSkyCastleHasAPlanetBelow()
    {
        EntityUid mapUid = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(Content.Shared.CF.CFCVars.PlanetBelow, true);
            var castle = Server.ProtoMan.Index(Castle);
            SEntMan.System<Content.Shared.GameTicking.GameTicker>().LoadGameMap(castle, out var mapId);
            mapUid = SEntMan.System<SharedMapSystem>().GetMap(mapId);
            SEntMan.System<SharedMapSystem>().InitializeMap(mapId);
            Server.CfgMan.SetCVar(Content.Shared.CF.CFCVars.PlanetBelow, false);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.System<CFZLevelsSystem>();
            Assert.That(levels.TryGetMapNetwork(mapUid, out var network), "The castle's island is in a network.");

            var found = false;
            var planets = SEntMan.AllEntityQueryEnumerator<CFPlanetBelowComponent>();
            while (planets.MoveNext(out _, out var planet))
            {
                if (planet.Network != network.Owner)
                    continue;

                found = true;
                Assert.That(levels.TryGetMapAtDepth(network.Owner, planet.SurfaceDepth, out var surface));
                Assert.That(surface, Is.EqualTo(planet.SurfaceMap));
                Assert.That(levels.TryGetMapAtDepth(network.Owner, 1, out _), "The castle's upper floors are still there.");
                Assert.That(planet.Started, Is.Not.Empty, "The ground under the castle is begun at once.");
            }

            Assert.That(found, "The castle has a planet below it, sharing its network.");
        });
    }

    /// <summary>
    /// A seed whose region under the castle has everything: a cave with a pit, a second tier, trees on the ground and on
    /// a hill, and straight slopes up from the ground facing all four ways.
    /// </summary>
    private static (int Seed, CFRegionTerrain Plan, CFPlanetTerrain Terrain) Hilly(CFPlanetBelowComponent comp)
    {
        var landing = new Box2i(-comp.LandingRadius, -comp.LandingRadius, comp.LandingRadius, comp.LandingRadius);
        var box = new Box2i(0, 0, comp.RegionSize, comp.RegionSize);
        for (var seed = 1; seed < 600; seed++)
        {
            var terrain = new CFPlanetTerrain(seed, comp.Terrain, new List<Box2i> { landing }, CFPlanetBelowSystem.GridLevels(comp));
            var plan = terrain.Plan(box);
            var headings = plan.Slopes.Values
                .Where(s => s.Level == 0 && s.Piece == CFSlopePiece.Straight)
                .Select(s => s.Up)
                .Distinct()
                .Count();

            if (plan.Pits.Count > 0 && plan.Heights.Values.Contains(3) && headings == 4 &&
                plan.Slopes.Values.Any(s => s.Level == 2 && s.Piece == CFSlopePiece.Straight) &&
                plan.Trees.Any(t => t.OnHill) && plan.Trees.Any(t => !t.OnHill) &&
                plan.Slopes.Values.Any(s => s.Level == 1 && s.Piece == CFSlopePiece.Straight))
            {
                return (seed, plan, terrain);
            }
        }

        Assert.Fail("No seed under 600 raises everything, three tiers included.");
        return default;
    }

    [Test]
    public async Task HillsRiseRingedBySlopesAndTreesReachTheLevelAbove()
    {
        var (seed, plan, terrain) = Hilly(new CFPlanetBelowComponent());
        var (_, planet) = await MakePlanet(seed, comp => comp.LoadMargin = 0);
        await Built(planet);

        var climbers = new Dictionary<EntityUid, int>();
        EntityUid faller = default;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var surface = planet.Comp.SurfaceMap!.Value;
            var grids = new List<EntityUid> { surface };
            grids.AddRange(planet.Comp.LevelGrids);

            List<(string Id, EntityUid Uid)> On(int level, Vector2i tile)
            {
                var grid = SEntMan.GetComponent<MapGridComponent>(grids[level]);
                var found = new List<(string, EntityUid)>();
                var anchored = maps.GetAnchoredEntities(grids[level], grid, tile);
                while (anchored.MoveNext(out var uid))
                {
                    found.Add((SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID ?? "", uid.Value));
                }

                return found;
            }

            bool Floor(int level, Vector2i tile) =>
                !maps.GetTileRef(grids[level], SEntMan.GetComponent<MapGridComponent>(grids[level]), tile).Tile.IsEmpty;

            Assert.Multiple(() =>
            {
                foreach (var (hill, height) in plan.Heights)
                {
                    var below = On(0, hill);
                    if (plan.Caves.Contains(hill))
                        Assert.That(below.Any(e => e.Id.StartsWith("CFWall")), Is.False, $"The cave at {hill} is dug out.");
                    else
                        Assert.That(below.Any(e => e.Id.StartsWith("CFWall")), $"The hill at {hill} is solid on the ground.");

                    if (!plan.Caves.Contains(hill) && terrain.IsEdge(hill))
                        Assert.That(below.Any(e => e.Id == "CFWallDirt"), $"Its edge at {hill} is dirt.");

                    for (var level = 1; level < height; level++)
                    {
                        Assert.That(Floor(level, hill) && On(level, hill).Any(e => e.Id.StartsWith("CFWall")),
                            $"The tier at {hill} is solid on level {level}, under its top.");
                    }

                    Assert.That(Floor(height, hill), Is.EqualTo(!plan.Pits.Contains(hill)),
                        $"The hill at {hill} has its top {height} levels up, but for a pit.");
                }

                foreach (var (tile, slope) in plan.Slopes)
                {
                    var proto = slope.Piece switch
                    {
                        CFSlopePiece.Straight => "CFZLevelStairsDirtCliff",
                        CFSlopePiece.Outer => "CFZLevelStairsDirtCliffCorner",
                        _ => "CFZLevelStairsDirtCliffCornerInner",
                    };

                    var piece = On(slope.Level, tile).FirstOrDefault(e => e.Id == proto);
                    Assert.That(piece.Uid, Is.Not.EqualTo(EntityUid.Invalid), $"A {proto} stands at {tile}, level {slope.Level}.");
                    if (piece.Uid != EntityUid.Invalid)
                    {
                        Assert.That(SEntMan.GetComponent<TransformComponent>(piece.Uid).LocalRotation.EqualsApprox(slope.Rotation, 0.001),
                            $"Turned to climb {slope.Up}.");
                    }

                    Assert.That(Floor(slope.Level + 1, tile), Is.False, $"The slope at {tile} opens onto the level above.");
                }

                foreach (var tree in plan.Trees)
                {
                    Assert.That(On(tree.Level, tree.Trunk).Any(e => e.Id.StartsWith("CFWallWooden")),
                        $"The tree at {tree.Trunk} has a wooden trunk.");
                    Assert.That(On(tree.Level + 1, tree.Trunk).Any(e => e.Id.StartsWith("CFWallLeaf")),
                        "And leaves a level above it.");
                }
            });

            // A walker near the top of a straight slope of each heading from the ground, and one on a second tier's.
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var starts = new List<(Vector2i Tile, CFPlanetSlope Slope)>();
            foreach (var heading in new[] { new Vector2i(0, 1), new Vector2i(1, 0), new Vector2i(0, -1), new Vector2i(-1, 0) })
            {
                var pair = plan.Slopes.First(p => p.Value.Level == 0 && p.Value.Piece == CFSlopePiece.Straight && p.Value.Up == heading);
                starts.Add((pair.Key, pair.Value));
            }

            foreach (var tier in new[] { 1, 2 })
            {
                var upper = plan.Slopes.First(p => p.Value.Level == tier && p.Value.Piece == CFSlopePiece.Straight);
                starts.Add((upper.Key, upper.Value));
            }

            foreach (var (tile, slope) in starts)
            {
                var grid = SEntMan.GetComponent<MapGridComponent>(grids[slope.Level]);
                var at = maps.GridTileToLocal(grids[slope.Level], grid, tile).Offset(new Vector2(slope.Up.X, slope.Up.Y) * 0.45f);
                var climber = SEntMan.SpawnAtPosition("CFPlanetTestFaller", at);
                physics.WakeBody(climber);
                climbers[climber] = slope.Level;
            }

            // And someone on the hill's top who steps into a pit.
            var pit = plan.Pits.First();
            var raisedGrid = SEntMan.GetComponent<MapGridComponent>(grids[1]);
            faller = SEntMan.SpawnAtPosition("CFPlanetTestFaller", maps.GridTileToLocal(grids[1], raisedGrid, pit));
            physics.WakeBody(faller);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (climber, level) in climbers)
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(climber).MapUid, Is.EqualTo(Level(planet, planet.Comp.SurfaceDepth + 1 + level)),
                        $"The slope from level {level} carries a walker up a level.");
                }
            });
        });

        await Seconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(faller).MapUid, Is.EqualTo(planet.Comp.SurfaceMap),
                "The pit drops into the cave below.");
        });
    }
}
