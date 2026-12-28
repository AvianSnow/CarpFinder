using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>A cave of chambers and winding tunnels. Pure, so many seeds are checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFCaveTunnels))]
public sealed class CFCaveTunnelsTest
{
    private static readonly EntProtoId Boulder = "TestBoulder";

    private static CFSiteShape Shape(int seed, bool chasm = true)
    {
        var cave = new CFCaveGenerator
        {
            Tunnels = new CFCaveTunnels { Boulder = Boulder },
            Water = "TestWater",
            Chasm = chasm ? "TestChasm" : null,
            Bridge = "TestBridge",
        };
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, new HashSet<Vector2i>(), seed, shape);
        return shape;
    }

    private static HashSet<Vector2i> Open(CFSiteShape shape)
    {
        return shape.Walkable.Concat(shape.Crossable).Where(t => !shape.Occupied.Contains(t)).ToHashSet();
    }

    private static Dictionary<Vector2i, int> Walk(HashSet<Vector2i> open, Vector2i from)
    {
        var distance = new Dictionary<Vector2i, int> { [from] = 0 };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(from);
        while (queue.TryDequeue(out var tile))
        {
            foreach (var side in CFSiteTiles.Cardinal)
            {
                if (open.Contains(tile + side) && distance.TryAdd(tile + side, distance[tile] + 1))
                    queue.Enqueue(tile + side);
            }
        }

        return distance;
    }

    [Test]
    public void SevenFightChambersInOnePieceRoundTheWayIn([Range(0, 40)] int seed)
    {
        var shape = Shape(seed);
        var rooms = shape.Rooms.Where(r => r.Encounter).ToList();
        Assert.That(rooms, Has.Count.EqualTo(7));
        Assert.That(shape.Entrance, Is.Not.Null);
        var open = Open(shape);
        Assert.That(open, Does.Contain(shape.Entrance!.Value));
        var walk = Walk(open, shape.Entrance.Value);

        Assert.Multiple(() =>
        {
            Assert.That(walk, Has.Count.EqualTo(open.Count), "Every free tile is reached, round every boulder.");
            Assert.That(shape.Arrivals, Is.Not.Empty);
            Assert.That(shape.Arrivals.IsSubsetOf(shape.Walkable));
            Assert.That(shape.Spread);
            foreach (var room in rooms)
            {
                Assert.That(open.Any(room.Contains), $"Chamber at {room.Centre} has floor.");
                Assert.That(shape.Arrivals.Any(room.Contains), Is.False, "No fight where the party comes down.");
                Assert.That(open.Where(room.Contains).Min(t => walk[t]), Is.GreaterThan(15), "A walk to any fight.");
            }
        });
    }

    /// <summary>The last chamber is the longest walk, so the core goes there, far from the way in.</summary>
    [Test]
    public void TheLastChamberIsTheDeepest([Range(0, 40)] int seed)
    {
        var shape = Shape(seed, chasm: false);
        var open = Open(shape);
        var walk = Walk(open, shape.Entrance!.Value);
        var deep = shape.Rooms.Where(r => r.Encounter)
            .Select(r => open.Where(r.Contains).Min(t => walk[t]))
            .ToList();

        Assert.That(deep[^1], Is.EqualTo(deep.Max()));
        Assert.That(deep[^1], Is.GreaterThan(120), "The core is a long way in.");
    }

    /// <summary>The way in must stay open floor, or the site picks a random tile and the fights are ordered from there.</summary>
    [Test]
    public void NothingIsStrewnOnTheWayIn([Range(0, 10)] int seed)
    {
        var cave = new CFCaveGenerator { Tunnels = new CFCaveTunnels { Boulder = null } };
        cave.Dressing.Add(new CFCaveDressing { Near = CFCaveSpot.Open, Chance = 1f, Solid = true, Entities = { "TestStalagmite" } });
        cave.Dressing.Add(new CFCaveDressing { Near = CFCaveSpot.Wall, Chance = 1f, Entities = { "TestMoss" } });
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, new HashSet<Vector2i>(), seed, shape);

        var entrance = shape.Entrance!.Value;
        Assert.That(shape.Entities, Is.Not.Empty);
        Assert.That(shape.Entities.Where(e => (e.Tile - entrance).Length <= 2f), Is.Empty);
    }

    [Test]
    public void TunnelsTwistAndHaveBoulders([Range(0, 20)] int seed)
    {
        var shape = Shape(seed);
        var boulders = shape.Entities.Where(e => e.Id == Boulder).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(boulders, Has.Count.GreaterThan(5));
            Assert.That(boulders.All(b => !shape.Rooms.Any(r => r.Contains(b.Tile))), "Only in the tunnels.");
            var width = shape.Floor.Max(t => t.X) - shape.Floor.Min(t => t.X);
            Assert.That(width, Is.InRange(65, 96));
            Assert.That(shape.Floor.Count, Is.LessThan(width * width / 2), "Tunnels, not an open cave.");
        });
    }
}
