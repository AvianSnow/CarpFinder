using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>A voyage's world ends at a bounded box with an unbreakable cliff band on every level.</summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFVoyageBoundsTest : GameTest
{
    private static readonly ProtoId<CFAdventurePrototype> Wolfwood = "Wolfwood";
    private static readonly ProtoId<CFAdventurePrototype> Hamlet = "AbandonedHamlet";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    private async Task<Entity<CFPlanetBelowComponent>> Voyage(ProtoId<CFAdventurePrototype> id, int seed, bool queue = true,
        bool wait = true)
    {
        System.Threading.Tasks.Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index(id);
            job = Planets.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, seed, queue);
        });

        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var built = await job;
        Assert.That(built, Is.Not.Null, $"{id} built its world.");
        Entity<CFPlanetBelowComponent> world = default;
        await Server.WaitPost(() => world = (built!.Value.Map, SEntMan.GetComponent<CFPlanetBelowComponent>(built.Value.Map)));

        for (var i = 0; wait && i < 6000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(world.Comp));
            if (!busy)
                break;

            await Pair.RunTicksSync(5);
        }

        return world;
    }

    private static IEnumerable<EntityUid> Grids(CFPlanetBelowComponent comp)
    {
        yield return comp.SurfaceMap!.Value;
        foreach (var grid in comp.Cells.Values)
            yield return grid;
    }

    [TestCase("Wolfwood")]
    [TestCase("AbandonedHamlet")]
    public async Task NothingIsLaidOutsideTheBounds(string id)
    {
        var world = await Voyage(id, 31);
        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.Bounds, Is.Not.Null, "The bounds are fixed.");
            var bounds = world.Comp.Bounds!.Value;
            var maps = SEntMan.System<SharedMapSystem>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            foreach (var uid in Grids(world.Comp))
            {
                // A grid of a level above stands at its cell's corner, so its tiles are counted from there.
                var grid = SEntMan.GetComponent<MapGridComponent>(uid);
                var at = xforms.GetWorldPosition(uid);
                var origin = new Vector2i((int) MathF.Round(at.X), (int) MathF.Round(at.Y));
                var outside = 0;
                foreach (var tile in maps.GetAllTiles(uid, grid))
                {
                    if (!Planets.InBounds(world.Comp, tile.GridIndices + origin))
                        outside++;
                }

                Assert.That(outside, Is.Zero, $"{id}: tiles outside {bounds} on {SEntMan.ToPrettyString(uid)}.");
            }
        });
    }

    [TestCase("Wolfwood")]
    [TestCase("AbandonedHamlet")]
    public async Task TheEdgeIsSolidOnEveryLevel(string id)
    {
        var world = await Voyage(id, 32);
        await Server.WaitAssertion(() =>
        {
            var bounds = world.Comp.Bounds!.Value;
            var maps = SEntMan.System<SharedMapSystem>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            var band = CFPlanetRules.EdgeBand(bounds, world.Comp.EdgeThickness);

            // The surface, and every level above it: a level's grids are made cell by cell, and the edge has one in
            // every cell it crosses.
            for (var level = 0; level <= world.Comp.LevelMaps.Count; level++)
            {
                var missing = 0;
                foreach (var strip in band)
                {
                    for (var x = strip.Left; x < strip.Right; x++)
                    {
                        for (var y = strip.Bottom; y < strip.Top; y++)
                        {
                            var found = false;
                            if (Planets.TryLevelTile(world.Comp, level, new Vector2i(x, y), out var grid, out var tile))
                            {
                                foreach (var ent in maps.GetAnchoredEntities(grid, grid.Comp, tile))
                                {
                                    if (SEntMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == world.Comp.EdgeWall.Id)
                                        found = true;
                                }
                            }

                            if (!found)
                                missing++;
                        }
                    }
                }

                Assert.That(missing, Is.Zero, $"{id}: edge tiles with no wall on level {level} over the ground.");
            }
        });
    }

    [Test]
    public async Task NoRegionIsBuiltOutside()
    {
        var world = await Voyage(Wolfwood, 33);
        await Server.WaitAssertion(() =>
        {
            Planets.Queue(world, new Vector2(1000, 1000));
            Planets.Queue(world, new Vector2(-1000, 1000));
            Assert.That(world.Comp.Queue, Is.Empty, "Nothing far outside the bounds is queued.");
        });
    }

    [Test]
    public async Task BuildingWaitsForTheQueue()
    {
        var world = await Voyage(Wolfwood, 34, queue: false, wait: false);
        await Server.WaitAssertion(() =>
        {
            Assert.That(world.Comp.Queue, Is.Empty, "Nothing is queued until the navigator says so.");
            Planets.QueueWorld(world);

            var comp = world.Comp;
            var bounds = comp.Bounds!.Value;
            var expected = 0;
            for (var x = -40; x <= 40; x++)
            {
                for (var y = -40; y <= 40; y++)
                {
                    if (CFPlanetRules.Meets(Planets.BoxOf(comp, new Vector2i(x, y)), bounds))
                        expected++;
                }
            }

            Assert.That(expected, Is.GreaterThan(0));
            Assert.That(comp.Queue, Has.Count.EqualTo(expected), "Every region meeting the bounds, and no other.");
        });
    }

    [Test]
    public async Task TheWorldIsBuiltInFewerTicksThanChunks()
    {
        var world = await Voyage(Wolfwood, 35, queue: false, wait: false);
        var chunks = 0;
        var steps = 0;
        await Server.WaitPost(() =>
        {
            Planets.QueueWorld(world);
            var comp = world.Comp;
            var bounds = comp.Bounds!.Value;
            var perSide = comp.RegionSize / CFPlanetBelowSystem.ChunkSize;
            steps = comp.Queue.Count * (perSide * perSide + 2);
            foreach (var job in comp.Queue)
            {
                var box = Planets.BoxOf(comp, job.Region);
                for (var c = 0; c < perSide * perSide; c++)
                {
                    var origin = box.BottomLeft + new Vector2i(c % perSide, c / perSide) * CFPlanetBelowSystem.ChunkSize;
                    var chunk = new Box2i(origin, origin + new Vector2i(CFPlanetBelowSystem.ChunkSize, CFPlanetBelowSystem.ChunkSize));
                    if (CFPlanetRules.Meets(chunk, bounds))
                        chunks++;
                }
            }
        });

        var ticks = 0;
        var most = 0;
        var waited = 0;
        var busy = true;
        while (busy && ticks < 20000)
        {
            var before = 0;
            await Server.WaitPost(() => before = Progress(world.Comp));
            await Pair.RunTicksSync(1);
            ticks++;
            await Server.WaitPost(() =>
            {
                most = Math.Max(most, Progress(world.Comp) - before);
                if (Progress(world.Comp) == before)
                    waited++;
                busy = Planets.Busy(world.Comp);
            });
        }

        Assert.That(busy, Is.False, "The world finished.");
        Assert.That(most, Is.GreaterThan(1), "At least one tick did more than one step.");
        // A laid chunk can cost more than the 4 ms budget on a slow machine, so the bound is the steps Work takes in all
        // (a plan and a site step per region, and every chunk, laid or clipped away); it is the batching that is checked.
        Assert.That(ticks, Is.LessThan(steps), $"{ticks} ticks ({waited} with no step, most {most} in one) for {chunks} chunks inside the bounds, {steps} steps.");
    }

    /// <summary>Steps taken so far: whole regions done, plus the chunks of the one in progress.</summary>
    private int Progress(CFPlanetBelowComponent comp)
    {
        var perSide = comp.RegionSize / CFPlanetBelowSystem.ChunkSize;
        var total = comp.Started.Count * perSide * perSide;
        foreach (var job in comp.Queue)
            total -= perSide * perSide - job.NextChunk;
        return total;
    }
}
