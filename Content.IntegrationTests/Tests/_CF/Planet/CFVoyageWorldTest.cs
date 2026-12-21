using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// An adventure built as a small planet below (<see cref="CFPlanetBelowSystem.BuildVoyage"/>): open sky at the top for
/// the airship, the ground five levels down with its hills and trees, and the adventure's one site, a crypt three floors
/// under it, a cave one, a farmstead in three layers, or a forest whose trees are the world's.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFVoyageWorldTest : GameTest
{
    private static readonly ProtoId<CFAdventurePrototype> Barrow = "BarrowOfTheNameless";
    private static readonly ProtoId<CFAdventurePrototype> Cellars = "GoblinCellars";
    private static readonly ProtoId<CFAdventurePrototype> Hollow = "OvergrownHollow";
    private static readonly ProtoId<CFAdventurePrototype> Wolfwood = "Wolfwood";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    /// <summary>Builds the adventure's world and waits until every region queued is built.</summary>
    private async Task<(CFPlanet Planet, Entity<CFPlanetBelowComponent> World)> Voyage(ProtoId<CFAdventurePrototype> id, int seed)
    {
        System.Threading.Tasks.Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index(id);
            job = Planets.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, seed);
        });

        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var built = await job;
        Assert.That(built, Is.Not.Null, $"{id} built its world.");
        var planet = built!.Value;
        Entity<CFPlanetBelowComponent> world = default;
        await Server.WaitPost(() => world = (planet.Map, SEntMan.GetComponent<CFPlanetBelowComponent>(planet.Map)));

        for (var i = 0; i < 2000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(world.Comp));
            if (!busy)
                break;

            await Pair.RunTicksSync(5);
        }

        return (planet, world);
    }

    private EntityUid Level(Entity<CFPlanetBelowComponent> world, int depth)
    {
        Assert.That(SEntMan.System<CFZLevelsSystem>().TryGetMapAtDepth(world.Comp.Network!.Value, depth, out var map),
            $"The world has a level at depth {depth}.");
        return map;
    }

    /// <summary>Every grid on a map, the map itself included when it is one.</summary>
    private List<Entity<MapGridComponent>> Grids(EntityUid map)
    {
        var grids = new List<Entity<MapGridComponent>>();
        var query = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (uid == map || xform.MapUid == map)
                grids.Add((uid, grid));
        }

        return grids;
    }

    private bool HasTiles(EntityUid map)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        return Grids(map).Any(g => maps.GetAllTiles(g, g.Comp).MoveNext(out _));
    }

    private IEnumerable<string> Anchored(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = SEntMan.System<SharedMapSystem>().GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            yield return SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID ?? "";
        }
    }

    [Test]
    public async Task ACryptVoyageGoesDownItsFloors()
    {
        var (planet, world) = await Voyage(Barrow, 101);
        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.SurfaceDepth, Is.EqualTo(CFPlanetBelowSystem.VoyageSurfaceDepthOf(SProtoMan.Index(Barrow).World!)), "The ground is its world's layers under the airship.");
            Assert.That(Level(world, 0), Is.EqualTo(planet.Map), "The airship arrives at the top.");
            Assert.That(HasTiles(planet.Map), Is.False, "The top is open sky.");
            Assert.That(world.Comp.Descents, Has.Count.EqualTo(1));
            Assert.That(world.Comp.Descents[0].Floors, Has.Count.EqualTo(SProtoMan.Index(Barrow).World!.Floors), "As many floors down as the world asks.");

            var deepest = Level(world, world.Comp.SurfaceDepth - world.Comp.DescentFloors);
            var core = SEntMan.AllEntityQueryEnumerator<CFDungeonCoreComponent, TransformComponent>();
            var onDeepest = false;
            while (core.MoveNext(out _, out _, out var xform))
                onDeepest |= xform.MapUid == deepest;
            Assert.That(onDeepest, "The dungeon core waits on the last floor.");

            for (var depth = 0; depth >= world.Comp.SurfaceDepth - world.Comp.DescentFloors; depth--)
            {
                Assert.That(SEntMan.HasComponent<CFLongDropComponent>(Level(world, depth)), Is.False,
                    $"No long drop on a voyage, at depth {depth}.");
            }
        });
    }

    /// <summary>
    /// The hall over a crypt's stairs has a pitched roof on the level above the ground: red roof tiles over its floor and
    /// walls, a slope on every rim tile, and the opening down left alone.
    /// </summary>
    [Test]
    public async Task ACryptHallHasAPitchedRoof()
    {
        var (_, world) = await Voyage(Barrow, 7);
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var hall = world.Comp.Descents[0].Hall!;
            // The roof is on the grids of the first level up, each tile on its cell's.
            List<string> OnRoof(Vector2i tile)
            {
                return Planets.TryLevelTile(world.Comp, 1, tile, out var cell, out var local)
                    ? Anchored(cell, local).ToList()
                    : new List<string>();
            }

            foreach (var tile in hall.Floor.Concat(hall.Walls))
            {
                Assert.That(Planets.TryLevelTile(world.Comp, 1, tile, out var cell, out var local) &&
                            !maps.GetTileRef(cell, cell.Comp, local).Tile.IsEmpty, $"Roof over {tile}.");
            }

            var slopes = 0;
            foreach (var tile in hall.Walls)
            {
                slopes += OnRoof(tile).Count(id => id.StartsWith("CFZLevelStairsRoofRed"));
            }

            Assert.That(slopes, Is.GreaterThan(0), "Slopes stand round the ridge.");
            foreach (var tile in hall.Walls)
            {
                Assert.That(OnRoof(tile).Any(id => id.StartsWith("CFZLevelStairsRoofRed")),
                    $"A slope on the rim tile {tile}.");
            }

            var surface = world.Comp.SurfaceMap!.Value;
            var surfaceGrid = SEntMan.GetComponent<MapGridComponent>(surface);
            foreach (var tile in world.Comp.Descents[0].Entry.Opening)
            {
                Assert.That(maps.GetTileRef(surface, surfaceGrid, tile).Tile.IsEmpty, "The opening down stays open.");
            }
        });
    }

    [Test]
    public async Task GoblinCellarsIsAFarmsteadInThreeLayers()
    {
        var (_, world) = await Voyage(Cellars, 102);
        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.Descents, Is.Empty, "The farmstead stands on the ground.");
            var cellar = Grids(Level(world, world.Comp.SurfaceDepth - 1)).Where(g => g.Owner != world.Comp.DeepMaps[0]).ToList();
            Assert.That(cellar.Any(g => SEntMan.System<SharedMapSystem>().GetAllTiles(g, g.Comp).MoveNext(out _)),
                "Its cellar is dug into the earth under the ground.");
            var roofLevel = Level(world, world.Comp.SurfaceDepth + 1);
            Assert.That(Grids(roofLevel).Any(g => !world.Comp.Cells.Values.Contains(g.Owner) &&
                                                  SEntMan.System<SharedMapSystem>().GetAllTiles(g, g.Comp).MoveNext(out _)),
                "Its roof is on the level above the ground.");
        });
    }

    /// <summary>
    /// The ground laid round a site before it is built is grown like the rest: plants and rocks stand round a crypt's
    /// building, not a bare square of grass.
    /// </summary>
    [Test]
    public async Task TheGroundRoundASiteIsGrown()
    {
        var (_, world) = await Voyage(Barrow, 101);
        await Server.WaitAssertion(() =>
        {
            var middle = world.Comp.Descents[0].Entry.Tile;
            var surface = world.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var maps = SEntMan.System<SharedMapSystem>();
            var near = 0;
            var query = SEntMan.AllEntityQueryEnumerator<CFPlanetFloraComponent, MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var meta, out var xform))
            {
                if (xform.MapUid != surface || (meta.EntityPrototype?.ID ?? "").StartsWith("CFWall"))
                    continue;

                var tile = maps.CoordinatesToTile(surface, grid, xform.Coordinates);
                if (Math.Abs(tile.X - middle.X) <= 40 && Math.Abs(tile.Y - middle.Y) <= 40 &&
                    !world.Comp.Keep.Any(k => k.Contains(tile)))
                {
                    near++;
                }
            }

            Assert.That(near, Is.GreaterThan(10), "Plants and rocks grow round the crypt's building.");
        });
    }

    /// <summary>
    /// The ground laid round the farmstead once its region is built must leave the opening over the cellar's stair open:
    /// it is the only way down to the goblins.
    /// </summary>
    [Test]
    public async Task TheCellarStairStaysOpenUnderTheGround()
    {
        var (_, world) = await Voyage(Cellars, 102);
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var surface = world.Comp.SurfaceMap!.Value;
            var ground = SEntMan.GetComponent<MapGridComponent>(surface);
            var stairs = new List<Vector2i>();
            foreach (var cellar in Grids(Level(world, world.Comp.SurfaceDepth - 1)).Where(g => g.Owner != world.Comp.DeepMaps[0]))
            {
                var tiles = maps.GetAllTiles(cellar, cellar.Comp);
                while (tiles.MoveNext(out var tile))
                {
                    if (Anchored(cellar, tile.Value.GridIndices).Any(id => id.Contains("Stairs")))
                        stairs.Add(tile.Value.GridIndices);
                }
            }

            Assert.That(stairs, Is.Not.Empty, "The cellar has a stair up.");
            Assert.That(stairs.Where(t => maps.GetTileRef(surface, ground, t).Tile.IsEmpty), Is.Not.Empty,
                "The ground over the cellar's stair is open.");
        });
    }

    [Test]
    public async Task OvergrownHollowIsACaveUnderAMouthAmongHills()
    {
        var (_, world) = await Voyage(Hollow, 103);
        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.Descents, Has.Count.EqualTo(1));
            var descent = world.Comp.Descents[0];
            Assert.That(descent.Floors, Has.Count.EqualTo(1), "The cave is one floor down.");

            var surface = world.Comp.SurfaceMap!.Value;
            var grid = (surface, SEntMan.GetComponent<MapGridComponent>(surface));
            var hall = CFPlanetDescent.Hall(descent.Entry, CFDescentHall.CaveMouth);
            Assert.That(hall.Walls.All(w => Anchored(grid, w).Contains("CFWallDirt")), "Under a mouth of earth.");

            // Hills round the landing: some tile near it stands a level up.
            var terrain = new CFPlanetTerrain(world.Comp.Seed, world.Comp.Terrain, world.Comp.Keep, world.Comp.LevelMaps.Count);
            var hills = 0;
            foreach (var region in new[] { new Vector2i(0, 0), new Vector2i(-1, 0), new Vector2i(0, -1), new Vector2i(-1, -1) })
            {
                hills += terrain.Plan(Planets.BoxOf(world.Comp, region)).Heights.Count;
            }

            Assert.That(hills, Is.GreaterThan(0), "Hills rise round the landing.");
        });
    }

    [Test]
    public async Task WolfwoodGrowsTreesRoundItsTrail()
    {
        var (_, world) = await Voyage(Wolfwood, 104);
        await Server.WaitAssertion(() =>
        {
            var leaves = 0;
            foreach (var levelGrid in world.Comp.Cells.Values)
            {
                var grid = (levelGrid, SEntMan.GetComponent<MapGridComponent>(levelGrid));
                var anchored = SEntMan.System<SharedMapSystem>().GetAllTiles(levelGrid, grid.Item2);
                while (anchored.MoveNext(out var tile))
                {
                    if (Anchored(grid, tile.Value.GridIndices).Any(id => id.StartsWith("CFWallLeaf")))
                        leaves++;
                }
            }

            Assert.That(leaves, Is.GreaterThan(20), "The forest's trees have their crowns on the level above.");
            Assert.That(world.Comp.KeepTiles, Is.Not.Empty, "The forest keeps its clearings and trail.");

            var surface = world.Comp.SurfaceMap!.Value;
            var surfaceGrid = (surface, SEntMan.GetComponent<MapGridComponent>(surface));
            Assert.Multiple(() =>
            {
                foreach (var tile in world.Comp.KeepTiles)
                {
                    Assert.That(Anchored(surfaceGrid, tile).Any(id => id.StartsWith("CFWallWooden") || id == "CFWallDirt" || id == "CFWallStone"),
                        Is.False, $"No trunk or hill stands on the forest's way at {tile}.");
                }
            });
        });
    }

    [Test]
    public async Task EverySiteTileHasGroundUnderIt([Values("GoblinCellars", "Wolfwood")] string id)
    {
        var (_, world) = await Voyage(id, 105);
        await Server.WaitAssertion(() =>
        {
            var surface = world.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var maps = SEntMan.System<SharedMapSystem>();
            var tiles = new HashSet<Vector2i>(world.Comp.KeepTiles);
            foreach (var box in world.Comp.Keep)
            {
                for (var x = box.Left; x < box.Right; x++)
                {
                    for (var y = box.Bottom; y < box.Top; y++)
                    {
                        tiles.Add(new Vector2i(x, y));
                    }
                }
            }

            Assert.That(tiles, Is.Not.Empty);
            // The edge band's keep reaches regions nobody has come near yet, which are not laid.
            var bare = tiles.Where(t => !world.Comp.Holes.Contains(t) &&
                world.Comp.Started.Contains(CFPlanetRules.RegionOf(t - world.Comp.Centre, world.Comp.RegionSize)) && maps.GetTileRef(surface, grid, t).Tile.IsEmpty).ToList();
            Assert.That(bare, Is.Empty, $"{id}: every tile the site keeps has ground under it.");
        });
    }

    [Test]
    public async Task TheWholeWorldIsAtTheAdventuresLevel()
    {
        var (_, world) = await Voyage(Cellars, 106);
        await Server.WaitAssertion(() =>
        {
            var level = SProtoMan.Index(Cellars).Level;
            foreach (var region in new[] { new Vector2i(0, 0), new Vector2i(3, 0), new Vector2i(6, 6) })
            {
                Assert.That(Planets.LevelOf(world.Comp, region), Is.EqualTo(level), $"Region {region} is at the adventure's level.");
            }
        });
    }
}
