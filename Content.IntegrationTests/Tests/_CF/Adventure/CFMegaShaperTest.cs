// The room kind here is built in code, because this test runs with no game and no prototype manager.
#pragma warning disable RA0039
using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>A boss's lair and the ways between a mega dungeon's stages, on their own with no game: they are pure.</summary>
[TestFixture]
[TestOf(typeof(CFLairShaper))]
public sealed class CFMegaShaperTest
{
    private static readonly EntProtoId Boss = "TestBoss";
    private static readonly EntProtoId Bonfire = "TestBonfire";
    private static readonly EntProtoId Supplies = "TestSupplies";
    private static readonly EntProtoId Bed = "TestBed";
    private static readonly EntProtoId Door = "TestDoor";
    private static readonly EntProtoId Rock = "TestRock";
    private static readonly EntProtoId Shoring = "TestShoring";
    private static readonly EntProtoId Torch = "TestTorch";
    private static readonly EntProtoId Rubble = "TestRubble";

    private static readonly Vector2i[] Axes = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private static CFLairGenerator Lair()
    {
        return new CFLairGenerator
        {
            RestDoor = Door,
            Bosses = new List<EntProtoId> { Boss },
            Dressing = new List<CFSiteScatter> { new() { Chance = 0.05f, Entities = new List<EntProtoId> { Rock } } },
        };
    }

    private static CFSiteRoomPrototype Rest()
    {
        return new CFSiteRoomPrototype
        {
            Items = new List<CFRoomItem>
            {
                new() { Spot = CFRoomSpot.Centre, Solid = false, Entities = new List<EntProtoId> { Bonfire } },
                new() { Spot = CFRoomSpot.Corner, Entities = new List<EntProtoId> { Supplies } },
                new() { Spot = CFRoomSpot.Wall, Min = 1, Max = 2, Entities = new List<EntProtoId> { Bed } },
            },
        };
    }

    /// <summary>
    /// The lair, whichever way it faces: the rest room at the front with its bonfire and supplies, a door at its back,
    /// the boss in the cavern beyond and out of waking reach of every tile of the room, its hoard behind it, and all of
    /// it one place to walk round.
    /// </summary>
    [Test]
    public void TheLairHasARestRoomBeforeABossFarEnoughAway([Range(0, 15)] int seed)
    {
        var axis = Axes[seed % 4];
        var lair = Lair();
        var shape = new CFSiteShape();
        var built = CFLairShaper.Shape(lair, Rest(), seed, new Vector2i(7, -3), axis, shape);
        var rest = built.Rest;

        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        var restTiles = new List<Vector2i>();
        for (var x = rest.Bounds.Left; x < rest.Bounds.Right; x++)
        {
            for (var y = rest.Bounds.Bottom; y < rest.Bounds.Top; y++)
            {
                restTiles.Add(new Vector2i(x, y));
            }
        }

        int Along(Vector2i tile) => tile.X * axis.X + tile.Y * axis.Y;

        Assert.Multiple(() =>
        {
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1), "The lair is all one place.");
            Assert.That(shape.Entities.Count(e => e.Id == Bonfire && rest.Contains(e.Tile)), Is.EqualTo(1), "A bonfire in the rest room.");
            Assert.That(shape.Entities.Count(e => e.Id == Supplies && rest.Contains(e.Tile)), Is.EqualTo(1), "Supplies in the rest room.");
            Assert.That(shape.Entities.Count(e => e.Id == Boss), Is.EqualTo(1));
            Assert.That(shape.Entities.Single(e => e.Id == Door).Tile, Is.EqualTo(built.BackDoor));
            Assert.That(restTiles.All(t => (t - built.Boss).Length > lair.SafeDistance), "The boss waits out of reach of the room.");
            Assert.That(shape.Hoard, Is.EqualTo(built.Hoard));
            Assert.That(shape.Floor.Contains(built.Hoard));
            Assert.That(Along(built.Hoard), Is.GreaterThan(Along(built.Boss)), "The hoard is behind the boss.");
            Assert.That(restTiles.Max(Along), Is.LessThan(Along(built.Boss)), "The room is in front.");
            Assert.That(rest.Encounter, Is.False);
            Assert.That(shape.WallOverrides.Keys.Any(shape.Floor.Contains), Is.False, "No wall stands on floor.");

            // The span is centred on the position, so a mega dungeon's reach for it holds.
            var floor = shape.Floor.Select(Along).ToList();
            var middle = Along(new Vector2i(7, -3));
            Assert.That(middle - floor.Min(), Is.LessThanOrEqualTo(22));
            Assert.That(floor.Max() - middle, Is.LessThanOrEqualTo(22));
        });
    }

    /// <summary>
    /// A party that comes down a stair into the lair lands in a small chamber before the rest room's front wall: it
    /// opens into the rest room and nowhere else, so the room is met before the cavern, and the boss is far from it too.
    /// </summary>
    [Test]
    public void TheLairIsComeIntoThroughALandingBeforeTheRestRoom([Range(0, 15)] int seed)
    {
        var axis = Axes[seed % 4];
        var lair = Lair();
        var shape = new CFSiteShape();
        var position = new Vector2i(7, -3);
        var built = CFLairShaper.Shape(lair, Rest(), seed, position, axis, shape);
        var rest = built.Rest;
        var restTiles = new HashSet<Vector2i>();
        for (var x = rest.Bounds.Left; x < rest.Bounds.Right; x++)
        {
            for (var y = rest.Bounds.Bottom; y < rest.Bounds.Top; y++)
            {
                restTiles.Add(new Vector2i(x, y));
            }
        }

        int Along(Vector2i tile) => tile.X * axis.X + tile.Y * axis.Y;

        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        var centre = CFLairShaper.LandingCentre(lair, position, axis);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Arrivals, Is.Not.Empty, "The lair has a landing.");
            Assert.That(shape.Arrivals.All(shape.Walkable.Contains), "The landing is open floor.");
            Assert.That(shape.Arrivals, Does.Contain(centre), "The landing's centre is where the shaper says.");
            foreach (var step in Axes)
            {
                Assert.That(shape.Arrivals, Does.Contain(centre + step), "A stair can climb any way from the centre.");
                Assert.That(shape.Arrivals, Does.Contain(centre - step));
            }

            Assert.That(shape.Arrivals.All(t => (t - built.Boss).Length > lair.SafeDistance), "The boss is out of reach of the landing.");
            Assert.That(shape.Arrivals.Max(Along), Is.LessThan(restTiles.Min(Along)), "The landing is in front of the rest room.");
            Assert.That(shape.Arrivals.Any(restTiles.Contains), Is.False);

            // Without the rest room the landing leads nowhere: every way on goes through it.
            var withoutRoom = new HashSet<Vector2i>(open);
            withoutRoom.ExceptWith(restTiles);
            var parts = CFSiteTiles.Parts(withoutRoom);
            var landingPart = parts.Single(p => p.Contains(centre));
            Assert.That(landingPart.Contains(built.Boss), Is.False, "The cavern is reached only through the rest room.");
            Assert.That(landingPart.All(t => shape.Arrivals.Contains(t) || Along(t) < restTiles.Min(Along)),
                "The landing opens into nothing but the rest room.");
        });
    }

    /// <summary>
    /// The landing is the lair's entrance and a closed room: every step off it meets a wall, but for a doorway three
    /// tiles wide straight on into the rest room.
    /// </summary>
    [Test]
    public void TheLandingIsWalledAllRoundButForItsDoorway([Range(0, 15)] int seed)
    {
        var axis = Axes[seed % 4];
        var lair = Lair();
        var shape = new CFSiteShape();
        var position = new Vector2i(-4, 9);
        CFLairShaper.Shape(lair, Rest(), seed, position, axis, shape);

        int Along(Vector2i tile) => tile.X * axis.X + tile.Y * axis.Y;
        int Across(Vector2i tile) => tile.X * axis.Y - tile.Y * axis.X;

        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        var doorway = new HashSet<Vector2i>();
        Assert.Multiple(() =>
        {
            Assert.That(shape.Arrivals, Is.Not.Empty, "The lair has a landing.");
            foreach (var tile in shape.Arrivals)
            {
                foreach (var step in Axes)
                {
                    var next = tile + step;
                    if (shape.Arrivals.Contains(next))
                        continue;

                    if (open.Contains(next))
                    {
                        doorway.Add(next);
                        continue;
                    }

                    Assert.That(shape.WallOverrides.ContainsKey(next), $"Off the landing at {tile}, {next} is walled.");
                }
            }

            Assert.That(doorway, Has.Count.EqualTo(3), "The landing opens by one doorway, three tiles wide.");
            Assert.That(doorway.Select(Along).Distinct().Single(), Is.EqualTo(shape.Arrivals.Max(Along) + 1),
                "The doorway is straight on, in the landing's far wall.");
            var across = doorway.Select(Across).OrderBy(a => a).ToArray();
            Assert.That(across[2] - across[0], Is.EqualTo(2), "The doorway's tiles are side by side.");
        });
    }

    private static CFMegaGenerator Mega()
    {
        return new CFMegaGenerator
        {
            ShaftWall = Rock,
            Shoring = Shoring,
            BrokenShoring = Shoring,
            ShaftSign = "TestSign",
            CorridorTorch = Torch,
            Rubble = new List<EntProtoId> { Rubble },
            RubbleChance = 1f,
        };
    }

    /// <summary>Two stages' worth of claimed ground along the axis, a gap between, and their exit and entrance.</summary>
    private static (HashSet<Vector2i> Claimed, HashSet<Vector2i> Floor, Vector2i Exit, Vector2i Entrance) Stages(Vector2i axis, int gap, int shift)
    {
        var side = new Vector2i(-axis.Y, axis.X);
        var claimed = new HashSet<Vector2i>();
        var floor = new HashSet<Vector2i>();
        for (var v = -10; v <= 0; v++)
        {
            for (var u = -6; u <= 6; u++)
            {
                var first = side * u + axis * v;
                var second = side * (u + shift) + axis * (gap + 10 - v);
                claimed.Add(first);
                claimed.Add(second);
                if (v < 0 && Math.Abs(u) < 6)
                {
                    floor.Add(first);
                    floor.Add(second);
                }
            }
        }

        return (claimed, floor, axis * -1, side * shift + axis * (gap + 11));
    }

    /// <summary>
    /// Every kind of link joins the exit to the entrance, two stages apart and not lined up, builds nothing on either
    /// stage but the way through, and has its own walls when it is not a road.
    /// </summary>
    [Test]
    public void ALinkJoinsTheExitToTheEntrance(
        [Values(CFMegaLink.Road, CFMegaLink.Mineshaft, CFMegaLink.Breach, CFMegaLink.Corridor)] CFMegaLink kind,
        [Values(0, 1, 2, 3)] int way)
    {
        var axis = Axes[way];
        var (claimed, floor, exit, entrance) = Stages(axis, 14, 3);
        var link = CFMegaLinkShaper.Carve(Mega(), kind, 3, exit, entrance, axis, claimed, floor, new System.Random(way));

        var open = new HashSet<Vector2i>(link.Path);
        foreach (var placed in link.Shape.Entities)
        {
            if (placed.Id == Rubble)
                open.Remove(placed.Tile);
        }

        var parts = CFSiteTiles.Parts(open);
        Assert.Multiple(() =>
        {
            Assert.That(parts.Any(p => p.Contains(exit) && p.Contains(entrance)), "The way runs from the exit to the entrance.");
            Assert.That(link.Walls.Overlaps(claimed), Is.False, "No wall of the link stands on a stage.");
            Assert.That(link.Walls.Overlaps(link.Path), Is.False);
            Assert.That(link.Shape.Tiles.Keys.Any(floor.Contains), Is.False, "Nothing is laid on a stage's floor.");
            Assert.That(link.Walled, Is.EqualTo(kind != CFMegaLink.Road));
            Assert.That(link.Walls, kind == CFMegaLink.Road ? Is.Empty : Is.Not.Empty);

            // A walled way is shut in: every open tile of it off the stages has wall or way all round.
            if (link.Walled)
            {
                foreach (var tile in link.Path.Where(t => !claimed.Contains(t)))
                {
                    foreach (var offset in CFSiteTiles.Ring)
                    {
                        var next = tile + offset;
                        Assert.That(link.Path.Contains(next) || link.Walls.Contains(next) || claimed.Contains(next),
                            $"The {kind} is open to the outside at {next}.");
                    }
                }
            }

            switch (kind)
            {
                case CFMegaLink.Mineshaft:
                    Assert.That(link.Shape.WallOverrides.Values.Count(id => id == Shoring), Is.GreaterThan(1), "It is shored.");
                    Assert.That(link.Shape.Entities.Count(e => e.Id == "TestSign"), Is.EqualTo(1), "It is signed at its mouth.");
                    break;
                case CFMegaLink.Corridor:
                    Assert.That(link.Shape.Entities.Count(e => e.Id == Torch), Is.GreaterThan(0), "It is lit.");
                    break;
                case CFMegaLink.Breach:
                    Assert.That(link.Shape.Entities.Count(e => e.Id == Rubble), Is.GreaterThan(0), "It is strewn with rubble.");
                    break;
            }
        });
    }

    /// <summary>
    /// A lair with several ways in has a side passage for each way past the first, out from the cavern across the way in,
    /// each ending in a chamber a stair can come down into (<see cref="CFSiteShape.MoreArrivals"/>): joined to the cavern,
    /// apart from the landing, where <see cref="CFLairShaper.SideChambers"/> says, and the boss no nearer the rest room.
    /// </summary>
    [Test]
    public void SidePassagesJoinTheCavern([Range(0, 7)] int seed, [Values(1, 2, 3)] int ways)
    {
        var axis = Axes[seed % Axes.Length];
        var lair = Lair();
        lair.Ways = ways;
        var position = new Vector2i(7, -3);
        var shape = new CFSiteShape();
        var built = CFLairShaper.Shape(lair, Rest(), seed, position, axis, shape);

        Assert.That(shape.MoreArrivals, Has.Count.EqualTo(ways - 1), "A side chamber for each way in past the landing.");
        var planned = CFLairShaper.SideChambers(lair, position, axis);
        Assert.That(planned, Has.Count.EqualTo(ways - 1));

        // Walked from the boss: the cavern, and whatever joins it.
        var reached = new HashSet<Vector2i> { built.Boss };
        var open = new Queue<Vector2i>();
        open.Enqueue(built.Boss);
        while (open.TryDequeue(out var tile))
        {
            foreach (var step in Axes)
            {
                var next = tile + step;
                if (shape.Walkable.Contains(next) && reached.Add(next))
                    open.Enqueue(next);
            }
        }

        for (var i = 0; i < shape.MoreArrivals.Count; i++)
        {
            var chamber = shape.MoreArrivals[i];
            Assert.That(chamber.SetEquals(planned[i]), $"Chamber {i} lies where it is said to.");
            Assert.That(chamber, Has.Count.GreaterThanOrEqualTo(9), "Room for a stair.");
            Assert.That(chamber.All(reached.Contains), $"Chamber {i} is joined to the cavern.");
            Assert.That(chamber.Overlaps(shape.Arrivals), Is.False, "It is not the landing.");
            Assert.That(chamber.All(t => shape.Arrivals.All(a => (a - t).Length >= 12)), "It is far from the landing.");
        }

        for (var x = built.Rest.Bounds.Left; x < built.Rest.Bounds.Right; x++)
        {
            for (var y = built.Rest.Bounds.Bottom; y < built.Rest.Bounds.Top; y++)
            {
                Assert.That((new Vector2i(x, y) - built.Boss).Length, Is.GreaterThan(lair.SafeDistance),
                    "The boss stays out of reach of the rest room.");
            }
        }
    }
}
