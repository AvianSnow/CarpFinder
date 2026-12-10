// The room kinds here are built in code, because this test runs with no game and no prototype manager.
#pragma warning disable RA0039
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The forest on its own, with no game: it is pure, so any seed can be checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFForestShaper))]
public sealed class CFForestShaperTest
{
    private static readonly EntProtoId Tree = "TestTree";
    private static readonly EntProtoId Ridge = "TestRidge";
    private static readonly EntProtoId Cliff = "TestCliff";
    private static readonly EntProtoId End = "TestCliffEnd";
    private static readonly EntProtoId Bush = "TestBush";
    private static readonly EntProtoId Fire = "TestFire";

    private static readonly ProtoId<ContentTileDefinition> Dirt = "TestDirt";

    private static CFSiteShape Build(
        int seed,
        float climbChance = 0.35f,
        Vector2i? facing = null,
        Vector2i? from = null,
        bool throughWay = false)
    {
        var gen = new CFForestGenerator
        {
            Trees = new List<EntProtoId> { Tree },
            ThicketDensity = 0.35f,
            RidgeWall = Ridge,
            Cliff = Cliff,
            CliffEndLeft = End,
            CliffEndRight = End,
            ClimbChance = climbChance,
            Trail = Dirt,
            Undergrowth = new List<CFSiteScatter> { new() { Chance = 0.05f, Entities = new List<EntProtoId> { Bush } } },
        };
        var kinds = new List<CFSiteRoomPrototype>
        {
            new()
            {
                Items = new List<CFRoomItem>
                {
                    new() { Spot = CFRoomSpot.Centre, Min = 1, Max = 1, Entities = new List<EntProtoId> { Fire } },
                },
            },
        };

        var shape = new CFSiteShape();
        CFForestShaper.Shape(gen, kinds, seed, Vector2i.Zero, shape, facing, from, throughWay);
        return shape;
    }

    private static HashSet<Vector2i> TilesOf(CFSiteShape shape, params EntProtoId[] ids)
    {
        return shape.Entities.Where(e => ids.Contains(e.Id)).Select(e => e.Tile).ToHashSet();
    }

    [Test]
    public void TheForestCanBeCrossedRoundEveryTreeAndOverEveryRidge([Range(0, 30)] int seed)
    {
        var shape = Build(seed);
        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(shape.WallIn, Is.False, "A forest stands on open ground.");
            Assert.That(TilesOf(shape, Ridge), Is.Not.Empty, "Ridges cross it.");
            Assert.That(TilesOf(shape, Cliff, End).Except(shape.Crossable), Is.Not.Empty, "The ridges have a cliff face.");
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1),
                "Every free tile can be reached from every other, through the passes and over the climbs.");
        });
    }

    [Test]
    public void ClearingsAreOpenAndWaitingForEncounters([Range(0, 20)] int seed)
    {
        var shape = Build(seed);
        var trees = TilesOf(shape, Tree);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Rooms, Has.Count.GreaterThanOrEqualTo(4), "Enough clearings for the encounters.");
            foreach (var room in shape.Rooms)
            {
                var centre = room.Centre;
                Assert.That(trees, Does.Not.Contain(centre), $"The clearing at {centre} is open.");
                Assert.That(TilesOf(shape, Fire).Any(room.Contains), $"The clearing at {centre} is furnished.");
            }
        });
    }

    [Test]
    public void SomeWaysAcrossAreCliffsToClimb()
    {
        var climbs = 0;
        for (var seed = 0; seed < 10; seed++)
        {
            var shape = Build(seed, climbChance: 1f);
            climbs += TilesOf(shape, Cliff).Count(shape.Crossable.Contains);
        }

        Assert.That(climbs, Is.GreaterThan(0));
    }

    [Test]
    public void TheSameSeedGivesTheSameForest()
    {
        var a = Build(9);
        var b = Build(9);
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Walkable.SetEquals(b.Walkable));
    }

    private static HashSet<Vector2i> TrailOf(CFSiteShape shape)
    {
        return shape.Tiles.Where(kv => kv.Value == Dirt).Select(kv => kv.Key).ToHashSet();
    }

    /// <summary>Steps from <paramref name="start"/> to every tile reached over <paramref name="tiles"/>, side to side.</summary>
    private static Dictionary<Vector2i, int> Walk(HashSet<Vector2i> tiles, Vector2i start)
    {
        var steps = new Dictionary<Vector2i, int> { [start] = 0 };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        while (open.TryDequeue(out var tile))
        {
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = tile + step;
                if (tiles.Contains(next) && steps.TryAdd(next, steps[tile] + 1))
                    open.Enqueue(next);
            }
        }

        return steps;
    }

    [Test]
    public void ATrailLeadsFromTheEdgeIntoTheGoalClearing([Range(0, 30)] int seed)
    {
        var shape = Build(seed);
        var trail = TrailOf(shape);

        Assert.That(shape.Entrance, Is.Not.Null, "The trail starts somewhere.");
        Assert.That(shape.Goal, Is.Not.Null, "The trail leads somewhere.");
        var entrance = shape.Entrance!.Value;
        var goal = shape.Goal!.Value;
        var room = shape.Rooms.FirstOrDefault(r => r.Contains(goal));

        // Over the trail, and the goal clearing's open floor once there.
        var way = new HashSet<Vector2i>(trail);
        if (room != null)
            way.UnionWith(shape.Walkable.Where(t => room.Contains(t) && !shape.Occupied.Contains(t)));
        var steps = Walk(way, entrance);

        Assert.Multiple(() =>
        {
            Assert.That(entrance.Y, Is.EqualTo(-40), "With nothing said, the party comes from the south: the trail starts on that edge.");
            Assert.That(trail, Does.Contain(entrance), "The entrance is on the trail.");
            Assert.That(room, Is.Not.Null, "The goal is a clearing.");
            Assert.That(goal.Y, Is.GreaterThan(entrance.Y + 20), "The goal clearing is deep in the forest.");
            Assert.That(trail.Where(shape.Occupied.Contains), Is.Empty, "Nothing solid stands on the trail: no tree, cliff or furniture.");
            Assert.That(trail.All(t => shape.Walkable.Contains(t)), "Every tile of the trail can be walked on.");
            Assert.That(shape.Entities.Where(e => trail.Contains(e.Tile)).Select(e => $"{e.Id} at {e.Tile}"), Is.Empty, "Nothing at all is put on the trail, not even a bush.");
            Assert.That(steps.ContainsKey(goal) || (room != null && steps.Keys.Any(room.Contains)), Is.True,
                "Following the trail reaches the goal clearing.");
        });
    }

    [Test]
    public void TheTrailWindsAndHasDeadEnds()
    {
        var winding = new List<double>();
        var deadEnds = 0;
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = Build(seed);
            var trail = TrailOf(shape);
            var entrance = shape.Entrance!.Value;
            var room = shape.Rooms.First(r => r.Contains(shape.Goal!.Value));

            var steps = Walk(trail, entrance);
            var arrived = steps.Where(kv => room.Contains(kv.Key)).ToList();
            Assert.That(arrived, Is.Not.Empty, $"Seed {seed}: the trail reaches the clearing.");
            var (end, length) = arrived.MinBy(kv => kv.Value);
            var straight = Math.Abs(end.X - entrance.X) + Math.Abs(end.Y - entrance.Y);
            winding.Add(length / (double) Math.Max(1, straight));

            // Trail tiles well off the shortest way: the side paths that lead nowhere.
            var back = Walk(trail, end);
            if (trail.Any(t => steps.TryGetValue(t, out var a) && back.TryGetValue(t, out var b) && a + b > length + 6))
                deadEnds++;
        }

        Assert.Multiple(() =>
        {
            Assert.That(winding.Average(), Is.GreaterThan(1.3), "On average the trail is well longer than the straight way.");
            Assert.That(winding.Count(w => w < 1.05), Is.LessThanOrEqualTo(3), "Hardly ever does it run straight at the goal.");
            Assert.That(winding.Max(), Is.LessThan(4), "It never wanders the whole forest.");
            Assert.That(deadEnds, Is.GreaterThanOrEqualTo(15), "Most trails have side paths that lead nowhere, as a maze does.");
        });
    }

    [Test]
    public void TheTrailStartsLinedUpWithThePartyOnTheNearSide()
    {
        var west = Build(3, facing: new Vector2i(1, 0), from: new Vector2i(-100, 12));
        var east = Build(3, facing: new Vector2i(-1, 0), from: new Vector2i(100, -60));

        Assert.Multiple(() =>
        {
            Assert.That(west.Entrance, Is.EqualTo(new Vector2i(-40, 12)), "From the west, the trail starts on the west edge, lined up.");
            Assert.That(east.Entrance!.Value.X, Is.EqualTo(39), "From the east, on the east edge.");
            Assert.That(east.Entrance!.Value.Y, Is.GreaterThan(-40), "Lined up as far as it can be, but not in the corner.");
            Assert.That(west.Goal!.Value.X, Is.GreaterThan(0), "The goal is on the far side from the party.");
            Assert.That(east.Goal!.Value.X, Is.LessThan(0), "The goal is on the far side from the party.");
        });
    }

    [Test]
    public void AStageTrailRunsThroughToTheFarEdge([Range(0, 10)] int seed)
    {
        var shape = Build(seed, facing: new Vector2i(1, 0), from: new Vector2i(-100, 0), throughWay: true);
        var trail = TrailOf(shape);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Goal, Is.Null, "A stage of a mega dungeon has no core.");
            Assert.That(shape.Entrance!.Value.X, Is.EqualTo(-40), "It starts on the near edge.");
            Assert.That(shape.Exit!.Value.X, Is.EqualTo(39), "It ends on the far edge, the way out.");
            Assert.That(Walk(trail, shape.Entrance!.Value), Does.ContainKey(shape.Exit!.Value), "The trail runs all the way through.");
        });
    }
}
