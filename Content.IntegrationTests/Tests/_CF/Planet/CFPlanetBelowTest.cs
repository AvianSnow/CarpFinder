using Content.Server.CF.Airship;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.ZLevels.Core.Overlays;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Lighting;
using Content.Shared.Light.Components;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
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
    public async Task BoundedWorldSkipsChunksOutsideItsEdges()
    {
        // Only one chunk in each of the four regions overlaps this world. The rest are
        // wholly outside on X, Y or both, including the final chunk of the final region.
        var bounds = new Box2i(-5, -4, 6, 7);
        var (_, planet) = await MakePlanet(31, comp =>
        {
            comp.Bounds = bounds;
            comp.QueueOnBegin = false;
        });
        await Server.WaitPost(() => Planets.QueueWorld(planet));
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Comp.Started, Has.Count.EqualTo(4));
            var surface = planet.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var tiles = SEntMan.System<SharedMapSystem>().GetAllTiles(surface, grid).ToArray();
            Assert.That(tiles, Has.Length.EqualTo(bounds.Area));
            Assert.That(tiles.All(tile => Planets.InBounds(planet.Comp, tile.GridIndices)), Is.True);
        });
    }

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
            Assert.That(planet.Comp.LevelMaps, Has.Count.EqualTo(4));
            for (var i = 0; i < planet.Comp.LevelMaps.Count; i++)
            {
                Assert.That(planet.Comp.LevelMaps[i], Is.EqualTo(Level(planet, planet.Comp.SurfaceDepth + 1 + i)));
            }

            // Each of those levels is cut into grids of a cell each, none of them the level's map.
            foreach (var ((level, _), cell) in planet.Comp.Cells)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(cell).MapUid, Is.EqualTo(planet.Comp.LevelMaps[level - 1]));
            }

            // Three levels of earth under the ground, for crypts and dungeons.
            Assert.That(planet.Comp.DeepMaps, Has.Count.EqualTo(3));
            for (var i = 0; i < planet.Comp.DeepMaps.Count; i++)
            {
                Assert.That(Level(planet, planet.Comp.SurfaceDepth - 1 - i), Is.EqualTo(planet.Comp.DeepMaps[i]));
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

    /// <summary>
    /// Night under the castle is moonlight: the sky levels and the ground keep a floor of light, so a level drawn below
    /// is dim at night, not black, for eyes without darkvision.
    /// </summary>
    [Test]
    public async Task NightOnThePlanetIsMoonlit()
    {
        var (_, planet) = await MakePlanet(11, comp => comp.LoadMargin = 0);
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            foreach (var depth in new[] { -1, -4, planet.Comp.SurfaceDepth })
            {
                var cycle = SEntMan.GetComponent<LightCycleComponent>(Level(planet, depth));
                Assert.That(cycle.MinLightLevel, Is.EqualTo(CFLightSystem.Moonlight), $"Depth {depth} has moonlight at night.");
            }
        });
    }

    [Test]
    public async Task CloudClosesTheViewAtTheRenderLimit()
    {
        var (_, planet) = await MakePlanet(11, comp => comp.LoadMargin = 0);
        await Server.WaitAssertion(() =>
        {
            var below = CFSharedZLevelsSystem.MaxZLevelsBelowRendering;
            Assert.Multiple(() =>
            {
                Assert.That(below, Is.EqualTo(5), "Five levels below the player are drawn.");
                Assert.That(-planet.Comp.SurfaceDepth, Is.GreaterThan(below), "The ground is beyond the castle's view.");
                Assert.That(CFZLevelMistOverlay.Closes(-below, -below, true), Is.True);
                Assert.That(CFZLevelMistOverlay.Closes(-below, -below, false), Is.False,
                    "The sky remains visible where the world ends.");
                Assert.That(CFZLevelMistOverlay.Closes(-2, -2, true), Is.False,
                    "A floor that blocks the view before the limit needs no cloud.");
                Assert.That(CFZLevelMistOverlay.Closes(-below, -below - 0.5f, true), Is.False,
                    "Cloud belongs only under the lowest map in a transit view.");
                Assert.That(CFZLevelMistOverlay.Closes(-below - 0.5f, -below - 0.5f, true), Is.True);
            });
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
                Assert.That(planet.Started, Is.Empty,
                    "Nothing is laid until someone goes down: a player who joins is sent the whole ground.");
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
            List<(string Id, EntityUid Uid)> On(int level, Vector2i tile)
            {
                var found = new List<(string, EntityUid)>();
                if (!Planets.TryLevelTile(planet.Comp, level, tile, out var grid, out var local))
                    return found;

                var anchored = maps.GetAnchoredEntities(grid, grid.Comp, local);
                while (anchored.MoveNext(out var uid))
                {
                    found.Add((SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID ?? "", uid.Value));
                }

                return found;
            }

            bool Floor(int level, Vector2i tile) =>
                Planets.TryLevelTile(planet.Comp, level, tile, out var grid, out var local) &&
                !maps.GetTileRef(grid, grid.Comp, local).Tile.IsEmpty;

            EntityCoordinates Centre(int level, Vector2i tile)
            {
                Assert.That(Planets.TryLevelTile(planet.Comp, level, tile, out var grid, out var local), $"Level {level} has a grid at {tile}.");
                return maps.GridTileToLocal(grid, grid.Comp, local);
            }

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
                var at = Centre(slope.Level, tile).Offset(new Vector2(slope.Up.X, slope.Up.Y) * 0.45f);
                var climber = SEntMan.SpawnAtPosition("CFPlanetTestFaller", at);
                physics.WakeBody(climber);
                climbers[climber] = slope.Level;
            }

            // And someone on the hill's top who steps into a pit.
            var pit = plan.Pits.First();
            // A pit is an opening in the hill's top, with no tile of its own: over it, on the level's map.
            faller = SEntMan.SpawnAtPosition("CFPlanetTestFaller",
                new EntityCoordinates(planet.Comp.LevelMaps[0], new Vector2(pit.X + 0.5f, pit.Y + 0.5f)));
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

    [Test]
    public async Task ACryptGoesThreeFloorsDownUnderABuilding()
    {
        var (_, planet) = await MakePlanet(16, comp =>
        {
            comp.LoadMargin = 0;
            comp.SiteChance = 1f;
            comp.Sites.Add(new CFPlanetSiteChance { Site = "Crypt", Descends = true, Halls = new() { CFDescentHall.Mausoleum } });
            comp.Terrain.HillThreshold = 2f;
            comp.Terrain.TreeChance = 0f;
        });

        await Server.WaitPost(() => Planets.Queue(planet, new Vector2(300.5f, 10.5f)));
        await Built(planet);

        var climbers = new Dictionary<EntityUid, EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            Assert.That(planet.Comp.Descents, Has.Count.EqualTo(1), "The far region's crypt went under the ground.");
            var descent = planet.Comp.Descents[0];
            Assert.That(descent.Floors, Has.Count.EqualTo(3), "Three floors down.");
            Assert.That(descent.Stairs, Has.Count.EqualTo(2), "With a stair up from the second and the third.");

            var surface = planet.Comp.SurfaceMap!.Value;
            var surfaceGrid = SEntMan.GetComponent<MapGridComponent>(surface);
            string[] On(EntityUid grid, Vector2i tile)
            {
                var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
                var anchored = maps.GetAnchoredEntities(grid, gridComp, tile);
                var ids = new List<string>();
                while (anchored.MoveNext(out var uid))
                {
                    ids.Add(SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID ?? "");
                }

                return ids.ToArray();
            }

            // The rail is held in place over the open tile, not anchored: nothing can be anchored to an empty tile.
            bool Rail(EntityUid grid, Vector2i tile) =>
                SEntMan.System<EntityLookupSystem>().GetLocalEntitiesIntersecting(grid, tile, 0f, LookupFlags.All)
                    .Any(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "CFStairOutline");

            bool Floor(EntityUid grid, Vector2i tile) =>
                !maps.GetTileRef(grid, SEntMan.GetComponent<MapGridComponent>(grid), tile).Tile.IsEmpty;

            // The building on the surface: walled, with a door, open over the stair, and floor to arrive on.
            var hall = CFPlanetDescent.Hall(descent.Entry, CFDescentHall.Mausoleum);
            Assert.Multiple(() =>
            {
                foreach (var wall in hall.Walls)
                {
                    Assert.That(On(surface, wall), Does.Contain("CFWallStonebrick"), $"The mausoleum has a wall at {wall}.");
                }

                Assert.That(On(surface, hall.Door), Does.Contain("CFIronDoor"), "And a door.");
                foreach (var open in descent.Entry.Opening)
                {
                    Assert.That(Floor(surface, open), Is.False, $"The surface is open at {open}, over the stair.");
                }

                Assert.That(Floor(surface, descent.Entry.Arrival), "There is floor to arrive on.");
                Assert.That(Rail(surface, descent.Entry.Tile), "A rail stands round the opening.");
                Assert.That(On(descent.Floors[0], descent.Entry.Tile), Does.Contain("CFZLevelStairsStone"), "A stair climbs from the first floor.");

                // Each floor is on its own level, with a stair up under an opening in the floor above.
                for (var i = 0; i < descent.Floors.Count; i++)
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(descent.Floors[i]).MapUid,
                        Is.EqualTo(Level(planet, planet.Comp.SurfaceDepth - 1 - i)), $"Floor {i + 1} is a level further down.");
                }

                for (var i = 0; i < descent.Stairs.Count; i++)
                {
                    var stair = descent.Stairs[i];
                    var lower = descent.Floors[i + 1];
                    var upper = descent.Floors[i];
                    Assert.That(On(lower, stair.Tile), Does.Contain("CFZLevelStairsStone"), $"Floor {i + 2} has its stair.");
                    foreach (var open in stair.Opening)
                    {
                        Assert.That(Floor(upper, open), Is.False, $"Floor {i + 1} is open over it at {open}.");
                    }

                    Assert.That(Floor(upper, stair.Arrival), $"And has floor to arrive on at {stair.Arrival}.");
                    Assert.That(Rail(upper, stair.Tile), "With a rail round the opening.");
                }
            });

            // Someone near the top of each stair, who should come out on the level above.
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var all = new List<(EntityUid Grid, CFDescentStair Stair, EntityUid Above)>
            {
                (descent.Floors[0], descent.Entry, surface),
            };
            for (var i = 0; i < descent.Stairs.Count; i++)
            {
                all.Add((descent.Floors[i + 1], descent.Stairs[i], SEntMan.GetComponent<TransformComponent>(descent.Floors[i]).MapUid!.Value));
            }

            foreach (var (grid, stair, above) in all)
            {
                var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
                var at = maps.GridTileToLocal(grid, gridComp, stair.Tile).Offset(new Vector2(stair.Climb.X, stair.Climb.Y) * 0.45f);
                var climber = SEntMan.SpawnAtPosition("CFPlanetTestFaller", at);
                physics.WakeBody(climber);
                climbers[climber] = above;
            }
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (climber, above) in climbers)
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(climber).MapUid, Is.EqualTo(above),
                        "A stair carries a walker up to the level above.");
                }
            });
        });
    }

    [Test]
    public async Task ACaveGoesOneFloorDownUnderAMouth()
    {
        var (_, planet) = await MakePlanet(16, comp =>
        {
            comp.LoadMargin = 0;
            comp.SiteChance = 1f;
            comp.Sites.Add(new CFPlanetSiteChance
            {
                Site = "Cave", Descends = true, Floors = 1, Halls = new() { CFDescentHall.CaveMouth },
            });
            comp.Terrain.HillThreshold = 2f;
            comp.Terrain.TreeChance = 0f;
        });

        await Server.WaitPost(() => Planets.Queue(planet, new Vector2(300.5f, 10.5f)));
        await Built(planet);

        EntityUid climber = default;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            Assert.That(planet.Comp.Descents, Has.Count.EqualTo(1), "The cave went under the ground.");
            var descent = planet.Comp.Descents[0];
            Assert.That(descent.Floors, Has.Count.EqualTo(1), "One floor down.");

            var surface = planet.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var hall = CFPlanetDescent.Hall(descent.Entry, CFDescentHall.CaveMouth);
            Assert.Multiple(() =>
            {
                foreach (var wall in hall.Walls)
                {
                    var anchored = maps.GetAnchoredEntities(surface, grid, wall);
                    var ids = new List<string>();
                    while (anchored.MoveNext(out var uid))
                        ids.Add(SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID ?? "");
                    Assert.That(ids, Does.Contain("CFWallDirt"), $"The mouth is earth at {wall}.");
                }

                var door = maps.GetAnchoredEntities(surface, grid, hall.Door);
                Assert.That(door.MoveNext(out _), Is.False, "The way into the mouth is open.");
                Assert.That(HasGround(planet, hall.Door), "And has ground.");
                foreach (var open in descent.Entry.Opening)
                {
                    Assert.That(HasGround(planet, open), Is.False, $"The surface is open at {open}.");
                }

                Assert.That(SEntMan.System<EntityLookupSystem>()
                    .GetLocalEntitiesIntersecting(surface, descent.Entry.Tile, 0f, LookupFlags.All)
                    .Any(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "CFStairOutline"),
                    "A rail stands round the opening.");
            });

            var floor = descent.Floors[0];
            var floorGrid = SEntMan.GetComponent<MapGridComponent>(floor);
            var at = maps.GridTileToLocal(floor, floorGrid, descent.Entry.Tile)
                .Offset(new Vector2(descent.Entry.Climb.X, descent.Entry.Climb.Y) * 0.45f);
            climber = SEntMan.SpawnAtPosition("CFPlanetTestFaller", at);
            SEntMan.System<SharedPhysicsSystem>().WakeBody(climber);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(climber).MapUid, Is.EqualTo(planet.Comp.SurfaceMap),
                "The stair carries a walker up out of the cave."));
    }

    [Test]
    public async Task AVillageOnThePlanetHasItsStoreysAndCellars()
    {
        var (top, planet) = await MakePlanet(18, comp =>
        {
            comp.LoadMargin = 0;
            comp.SiteChance = 1f;
            comp.Sites.Add(new CFPlanetSiteChance { Site = "Houses" });
            comp.Terrain.HillThreshold = 2f;
            comp.Terrain.TreeChance = 0f;
        });

        var mapsBefore = new HashSet<EntityUid>();
        await Server.WaitPost(() =>
        {
            var q = SEntMan.AllEntityQueryEnumerator<MapComponent>();
            while (q.MoveNext(out var uid, out _))
                mapsBefore.Add(uid);
            Planets.Queue(planet, new Vector2(300.5f, 10.5f));
        });
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            bool HasTiledGrid(EntityUid map, ICollection<EntityUid> except)
            {
                var q = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
                while (q.MoveNext(out var uid, out var grid, out var xform))
                {
                    if (uid == map || xform.MapUid != map || except.Contains(uid))
                        continue;

                    var tiles = maps.GetAllTiles(uid, grid);
                    if (tiles.MoveNext(out _))
                        return true;
                }

                return false;
            }

            var newMaps = new List<string>();
            var q2 = SEntMan.AllEntityQueryEnumerator<MapComponent>();
            while (q2.MoveNext(out var uid, out _))
            {
                // A level would be a world with air of its own; stock keeps the hand-mapped rooms' atlas loaded on a
                // bare map, which is not one.
                if (!mapsBefore.Contains(uid) && !SEntMan.IsQueuedForDeletion(uid) &&
                    SEntMan.HasComponent<Content.Shared.Atmos.Components.MapAtmosphereComponent>(uid))
                {
                    newMaps.Add(SEntMan.ToPrettyString(uid).ToString());
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(HasTiledGrid(Level(planet, planet.Comp.SurfaceDepth + 1), planet.Comp.Cells.Values),
                    "A storey stands on the planet's first level up, beside the hills' grid.");
                Assert.That(HasTiledGrid(planet.Comp.DeepMaps[0], new List<EntityUid>()), "A cellar is dug into the earth below.");
                Assert.That(newMaps, Is.Empty, "The village made no level of its own.");
            });

            // The ground laid round the village after it is built leaves the openings over its cellars' stairs.
            var surface = planet.Comp.SurfaceMap!.Value;
            var ground = SEntMan.GetComponent<MapGridComponent>(surface);
            var stairs = new List<Vector2i>();
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out var uid, out var grid, out var xform))
            {
                if (uid == planet.Comp.DeepMaps[0] || xform.MapUid != planet.Comp.DeepMaps[0])
                    continue;

                var anchored = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (anchored.MoveNext(out _, out var meta, out var at))
                {
                    if (at.GridUid == uid && at.Anchored && (meta.EntityPrototype?.ID ?? "").Contains("Stairs"))
                        stairs.Add(maps.CoordinatesToTile(uid, grid, at.Coordinates));
                }
            }

            Assert.That(stairs, Is.Not.Empty, "A cellar has a stair up.");
            Assert.That(stairs.Where(t => maps.GetTileRef(surface, ground, t).Tile.IsEmpty), Is.Not.Empty,
                "The ground over a cellar's stair is open.");
        });
    }
}
