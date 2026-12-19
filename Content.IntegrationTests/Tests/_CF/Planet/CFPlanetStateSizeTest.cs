using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Roof;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Light.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// What a planet costs a client that comes to it. A grid is sent whole the first time a client sees it, and a game
/// state that does not fit in the engine's unreliable window (128 packets of <c>net.mtu</c>, 700 bytes: about 87 KB
/// after compression) is never delivered and the client is stuck for good. So every grid of a planet stays small,
/// what can come into view at once stays under a budget, and the grids that cannot be small, the ground and the earth
/// under it, are sent to every client while they are still empty.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFPlanetStateSizeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    private async Task<Entity<CFPlanetBelowComponent>> MakePlanet(int seed, System.Action<CFPlanetBelowComponent> setup = null)
    {
        Entity<CFPlanetBelowComponent> planet = default;
        await Server.WaitPost(() =>
        {
            var top = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            var holder = SEntMan.Spawn();
            var comp = SEntMan.AddComponent<CFPlanetBelowComponent>(holder);
            setup?.Invoke(comp);
            planet = (holder, comp);
            Planets.Begin(planet, top, Vector2.Zero, seed);
        });

        return planet;
    }

    private async Task Built(Entity<CFPlanetBelowComponent> planet)
    {
        for (var i = 0; i < 4000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(planet.Comp));
            if (!busy)
                return;

            await Pair.RunTicksSync(5);
        }

        Assert.Fail("The planet was still being built.");
    }

    /// <summary>Every grid on a level of the planet's network, with its depth.</summary>
    private List<(EntityUid Uid, int Depth)> Grids(Entity<CFPlanetBelowComponent> planet)
    {
        var depths = new Dictionary<EntityUid, int>();
        foreach (var (depth, map) in SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Comp.Network!.Value).ZLevels)
        {
            depths[map] = depth;
        }

        var grids = new List<(EntityUid, int)>();
        var query = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is { } map && depths.TryGetValue(map, out var depth))
                grids.Add((uid, depth));
        }

        return grids.OrderByDescending(g => g.Item2).ToList();
    }

    /// <summary>
    /// How far round a viewer the engine sends a grid: one with tiles inside the view box, which is
    /// <c>net.pvs_priority_range</c> across, 32.5 tiles, so 16.25 each way. A little more here.
    /// </summary>
    private const float ViewRange = 17f;

    /// <summary>What one grid may cost, compressed: several come into view together.</summary>
    private const int GridBudget = 20 * 1024;

    /// <summary>
    /// What every grid that comes into view at one moment may cost together, compressed. The engine cannot send more
    /// than about 87 KB, and the creatures and things standing there come in the same states.
    /// </summary>
    private const int ArrivalBudget = 60 * 1024;

    /// <summary>What a region may add to the ground's roof, compressed.</summary>
    private const int RoofBudgetPerRegion = 500;

    /// <summary>
    /// The tiles a grid's own roof holds, how many of those a level above cast where a wall or roof already stands,
    /// and its chunks. A roof a site laid itself over its own walls is not counted: that one is the site's to keep.
    /// </summary>
    private (int Bits, int Walled, int Chunks) RoofBits(EntityUid uid)
    {
        if (!SEntMan.TryGetComponent<RoofComponent>(uid, out var roof))
            return (0, 0, 0);

        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(uid);
        var cast = SEntMan.TryGetComponent<CFZLevelCastRoofComponent>(uid, out var castComp) ? castComp.Cast : null;
        var bits = 0;
        var walled = 0;
        var chunks = 0;
        foreach (var (origin, mask) in roof.Data)
        {
            if (mask == 0)
                continue;

            chunks++;
            for (var i = 0; i < RoofComponent.ChunkSize * RoofComponent.ChunkSize; i++)
            {
                if ((mask & ((ulong) 1 << i)) == 0)
                    continue;

                bits++;
                var index = origin * RoofComponent.ChunkSize +
                            new Vector2i(i % RoofComponent.ChunkSize, i / RoofComponent.ChunkSize);
                if (cast == null || !cast.Contains(index))
                    continue;

                foreach (var ent in maps.GetAnchoredEntities(uid, grid, index))
                {
                    if (!SEntMan.TryGetComponent<IsRoofComponent>(ent, out var isRoof) || !isRoof.Enabled)
                        continue;

                    walled++;
                    break;
                }
            }
        }

        return (bits, walled, chunks);
    }

    /// <summary>The box of world tiles a grid's own tiles cover.</summary>
    private Box2 WorldBox(EntityUid uid)
    {
        var grid = SEntMan.GetComponent<MapGridComponent>(uid);
        return SEntMan.System<SharedTransformSystem>().GetWorldMatrix(uid).TransformBox(grid.LocalAABB);
    }

    /// <summary>
    /// Measures every grid of the planet's levels, and works out the most that can come into view at once: a viewer
    /// at any depth, anywhere over the ground that is laid, is sent every grid with tiles in view on the levels drawn
    /// from there. The grids that are maps are left out of that: every client has had those since they were empty.
    /// Each grid is counted as compressed alone, which is a little more than they cost together.
    /// </summary>
    private (int Largest, int WorstArrival) Sizes(Entity<CFPlanetBelowComponent> planet, string title)
    {
        var serializer = Server.ResolveDependency<IRobustSerializer>();
        var grids = Grids(planet);
        var largest = 0;
        var pieces = new List<(Box2 Box, int Depth, int Size)>();
        TestContext.Out.WriteLine($"== {title}: {planet.Comp.Started.Count} regions, {grids.Count} grids");
        foreach (var depth in grids.GroupBy(g => g.Depth).OrderByDescending(g => g.Key))
        {
            var sizes = depth.Select(g => (g.Uid, Size: CFStateSize.Measure(SEntMan, serializer, g.Uid))).ToList();
            var maps = sizes.Where(s => SEntMan.HasComponent<MapComponent>(s.Uid)).ToList();
            var loose = sizes.Where(s => !SEntMan.HasComponent<MapComponent>(s.Uid)).ToList();
            foreach (var (uid, size) in loose)
            {
                pieces.Add((WorldBox(uid), depth.Key, size.Compressed));
                largest = Math.Max(largest, size.Compressed);
            }

            var line = $"   depth {depth.Key,3}: ";
            if (maps.Count > 0)
                line += $"the map {maps.Sum(s => s.Size.Compressed) / 1024f:0.0}KB ({maps.Sum(s => s.Size.Tiles)} tiles); ";

            if (loose.Count > 0)
            {
                var top = loose.MaxBy(s => s.Size.Compressed);
                var parts = string.Join(", ", top.Size.ByComponent.OrderByDescending(p => p.Value).Take(3)
                    .Select(p => $"{p.Key} {p.Value / 1024f:0.0}KB"));
                line += $"{loose.Count} grids, all {loose.Sum(s => s.Size.Compressed) / 1024f:0.0}KB, largest " +
                        $"{top.Size.Compressed / 1024f:0.0}KB ({top.Size.Tiles} tiles, {top.Size.Fixtures} fixtures: {parts})";
            }

            TestContext.Out.WriteLine(line);
        }

        var worst = 0;
        var worstAt = Vector2.Zero;
        var worstDepth = 0;
        if (pieces.Count > 0)
        {
            var left = pieces.Min(p => p.Box.Left);
            var right = pieces.Max(p => p.Box.Right);
            var bottom = pieces.Min(p => p.Box.Bottom);
            var top = pieces.Max(p => p.Box.Top);
            var depths = grids.Select(g => g.Depth).Distinct().ToList();
            for (var x = left; x <= right; x += 16)
            {
                for (var y = bottom; y <= top; y += 16)
                {
                    var view = Box2.CenteredAround(new Vector2(x, y), new Vector2(ViewRange * 2, ViewRange * 2));
                    foreach (var viewer in depths)
                    {
                        var arrival = 0;
                        foreach (var piece in pieces)
                        {
                            if (piece.Depth >= viewer - CFSharedZLevelsSystem.MaxZLevelsBelowRendering &&
                                piece.Depth <= viewer + CFSharedZLevelsSystem.MaxZLevelsAboveRendering &&
                                piece.Box.Intersects(view))
                            {
                                arrival += piece.Size;
                            }
                        }

                        if (arrival <= worst)
                            continue;

                        worst = arrival;
                        worstAt = new Vector2(x, y);
                        worstDepth = viewer;
                    }
                }
            }
        }

        TestContext.Out.WriteLine($"   largest grid {largest / 1024f:0.0}KB, worst arrival {worst / 1024f:0.0}KB at {worstAt}, depth {worstDepth}");
        return (largest, worst);
    }

    private async Task Check(string title, Entity<CFPlanetBelowComponent> planet)
    {
        await Server.WaitAssertion(() =>
        {
            var (largest, worst) = Sizes(planet, title);

            // A roof is sent whole each time a tile of it changes, and the ground's goes to every client. It holds
            // the hills' shade and the sites' roofs, never a patch for each tree.
            var serializer = Server.ResolveDependency<IRobustSerializer>();
            var ground = CFStateSize.Measure(SEntMan, serializer, planet.Comp.SurfaceMap!.Value);
            var roof = ground.ByComponent.GetValueOrDefault("Roof");
            var regions = Math.Max(1, planet.Comp.Started.Count);
            TestContext.Out.WriteLine($"   the ground's roof {roof / 1024f:0.0}KB, {roof / regions} bytes a region");
            TestContext.Out.WriteLine($"   the ground whole {ground.Compressed / 1024f:0.0}KB ({ground.Tiles} tiles, {ground.Fixtures} fixtures): " +
                string.Join(", ", ground.ByComponent.OrderByDescending(p => p.Value).Take(5)
                    .Select(p => $"{p.Key} {p.Value / 1024f:0.0}KB")));
            var (bits, walled, chunks) = RoofBits(planet.Comp.SurfaceMap!.Value);
            TestContext.Out.WriteLine($"   {bits} roofed tiles in {chunks} chunks, {walled} of them cast under a wall");
            Assert.That(walled, Is.Zero, $"{title}: a wall is a roof already, so no roof is cast on the ground under one.");
            Assert.Multiple(() =>
            {
                Assert.That(roof, Is.LessThanOrEqualTo(RoofBudgetPerRegion * regions + 1024),
                    $"{title}: the ground's roof stays small however much ground is laid.");
                Assert.That(largest, Is.LessThanOrEqualTo(GridBudget), $"{title}: no one grid is too much to send.");
                Assert.That(worst, Is.LessThanOrEqualTo(ArrivalBudget), $"{title}: what comes into view at once can be sent.");
            });
        });
    }

    [Test]
    public async Task TheHillsAndTreesComeInSmallPieces()
    {
        var planet = await MakePlanet(11);
        await Built(planet);
        await Check("No sites, the regions under the castle", planet);

        await Server.WaitPost(() =>
        {
            for (var x = -192; x <= 192; x += 128)
            {
                for (var y = -192; y <= 192; y += 128)
                {
                    Planets.Queue(planet, new Vector2(x, y));
                }
            }
        });
        await Built(planet);
        await Check("No sites, explored further", planet);
    }

    [Test]
    public async Task ASiteComesInSmallPieces()
    {
        var planet = await MakePlanet(12, comp =>
        {
            comp.SiteChance = 1f;
            comp.Sites = new List<CFPlanetSiteChance>
            {
                new() { Site = "Forest", Weight = 3 },
                new() { Site = "Cave", Weight = 2 },
                new() { Site = "Houses", Weight = 2 },
                new() { Site = "Crypt", Descends = true },
            };
        });
        await Server.WaitPost(() =>
        {
            Planets.Queue(planet, new Vector2(192, 0));
            Planets.Queue(planet, new Vector2(-192, 0));
        });
        await Built(planet);
        await Check("A site in every region away from the middle", planet);
    }

    /// <summary>A voyage's world is built whole before anyone arrives, and its pieces are as small.</summary>
    [TestCase("BarrowOfTheNameless")]
    [TestCase("Wolfwood")]
    [TestCase("AbandonedHamlet")]
    [TestCase("DragonsDescent")]
    public async Task AVoyageWorldComesInSmallPieces(string id)
    {
        System.Threading.Tasks.Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index(new ProtoId<CFAdventurePrototype>(id));
            job = Planets.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, 7);
        });

        for (var i = 0; i < 4000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var built = await job;
        Assert.That(built, Is.Not.Null, $"{id} built its world.");
        Entity<CFPlanetBelowComponent> world = default;
        await Server.WaitPost(() => world = (built!.Value.Map, SEntMan.GetComponent<CFPlanetBelowComponent>(built.Value.Map)));
        await Built(world);
        await Check(id, world);
    }

    /// <summary>
    /// The ground is one grid however much of it is laid, so it cannot be small. A client is sent it at once, empty,
    /// whether or not it is in view, and after that only the chunks that change.
    /// </summary>
    [Test]
    public async Task EveryClientHasTheGroundBeforeItIsLaid()
    {
        var planet = await MakePlanet(13, comp => comp.QueueOnBegin = false);
        await Pair.RunTicksSync(10);

        var surface = planet.Comp.SurfaceMap!.Value;
        await Server.WaitAssertion(() =>
        {
            var serializer = Server.ResolveDependency<IRobustSerializer>();
            Assert.That(CFStateSize.Measure(SEntMan, serializer, surface).Compressed, Is.LessThan(8 * 1024),
                "The ground costs next to nothing while nothing is laid.");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(surface), out _),
                "A client that is nowhere near the planet has its ground.");
        });

        await Server.WaitPost(() => Planets.Queue(planet, Vector2.Zero));
        await Built(planet);
        await Pair.RunTicksSync(30);

        var laid = 0;
        await Server.WaitPost(() => laid = Tiles(SEntMan, surface));
        await Client.WaitAssertion(() =>
        {
            Assert.That(laid, Is.GreaterThan(0));
            Assert.That(Tiles(CEntMan, CEntMan.GetEntity(SEntMan.GetNetEntity(surface))), Is.EqualTo(laid),
                "The ground laid since has reached the client chunk by chunk.");
        });
    }

    private static int Tiles(IEntityManager entities, EntityUid grid)
    {
        var count = 0;
        var tiles = entities.System<SharedMapSystem>().GetAllTiles(grid, entities.GetComponent<MapGridComponent>(grid));
        while (tiles.MoveNext(out _))
        {
            count++;
        }

        return count;
    }
}
