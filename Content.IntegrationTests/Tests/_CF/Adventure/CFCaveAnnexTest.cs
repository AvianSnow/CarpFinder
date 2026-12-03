using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>What is dug off a cave (mineshafts, outposts, tombs), on its own with no game: it is pure.</summary>
[TestFixture]
[TestOf(typeof(CFCaveAnnexShaper))]
public sealed class CFCaveAnnexTest
{
    private static readonly EntProtoId Shoring = "TestShoring";
    private static readonly EntProtoId Sign = "TestSign";
    private static readonly EntProtoId Ore = "TestOre";
    private static readonly EntProtoId Junk = "TestJunk";
    private static readonly EntProtoId Crate = "TestCrate";
    private static readonly EntProtoId OutpostWall = "TestOutpostWall";
    private static readonly EntProtoId TombWall = "TestTombWall";
    private static readonly EntProtoId Door = "TestDoor";
    private static readonly EntProtoId Rock = "TestRock";

    /// <summary>A ragged disk, as the cave tests use.</summary>
    private static HashSet<Vector2i> Blob(int seed, int radius = 24)
    {
        var random = new System.Random(seed);
        var blob = new HashSet<Vector2i>();
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (x * x + y * y <= radius * radius && random.NextDouble() > 0.3)
                    blob.Add(new Vector2i(x, y));
            }
        }

        return blob;
    }

    private static CFMineshaftAnnex Shaft()
    {
        return new CFMineshaftAnnex
        {
            Support = Shoring,
            SupportEvery = 3,
            Signs = new List<EntProtoId> { Sign },
            Ore = new List<EntProtoId> { Ore },
            Props = new List<CFSiteScatter> { new() { Chance = 0.2f, Solid = false, Entities = new List<EntProtoId> { Junk } } },
            End = new List<CFSiteScatter> { new() { Chance = 1f, Solid = true, Entities = new List<EntProtoId> { Crate } } },
        };
    }

    private static CFCaveBuildingAnnex Outpost()
    {
        return new CFCaveBuildingAnnex
        {
            Wall = OutpostWall,
            Doors = new List<EntProtoId> { Door },
            InnerDoors = new List<EntProtoId> { Door },
            MinRooms = 2,
            MaxRooms = 3,
            Hall = 2,
        };
    }

    private static CFCaveBuildingAnnex Tomb()
    {
        return new CFCaveBuildingAnnex
        {
            Wall = TombWall,
            Doors = new List<EntProtoId> { Door },
            MinRoomWidth = 3,
            MaxRoomWidth = 3,
            MinDepth = 3,
            MaxDepth = 3,
        };
    }

    /// <summary>A cave with solid rock dressing, so the annexes must find their way round it.</summary>
    private static CFCaveGenerator Cave(params CFCaveAnnex[] annexes)
    {
        return new CFCaveGenerator
        {
            Water = "TestWater",
            Chasm = "TestChasm",
            Bridge = "TestBridge",
            Dressing = new List<CFCaveDressing>
            {
                new() { Near = CFCaveSpot.Wall, Chance = 0.3f, Solid = true, Entities = new List<EntProtoId> { Rock } },
            },
            Annexes = annexes.ToList(),
        };
    }

    /// <summary>The cave shaped without its annexes, then the annexes dug into it, as the shaper does.</summary>
    private static (CFSiteShape Shape, int Dug, HashSet<Vector2i> CaveFloor) Dug(int seed, CFCaveGenerator cave)
    {
        var shape = new CFSiteShape();
        var plain = Cave();
        CFCaveShaper.Shape(plain, Blob(seed), seed, shape);
        var caveFloor = new HashSet<Vector2i>(shape.Floor);
        var dug = CFCaveAnnexShaper.Dig(cave, shape, new Dictionary<string, CFSiteRoomPrototype>(), new System.Random(seed));
        return (shape, dug, caveFloor);
    }

    /// <summary>
    /// The three are dug, each as one piece a wall away from the others, and each meets the cave at one opening only.
    /// The whole site stays one place to walk round, doors included.
    /// </summary>
    [Test]
    public void EachIsDugAndOpensIntoTheCaveOnce([Range(0, 30)] int seed)
    {
        var (shape, dug, caveFloor) = Dug(seed, Cave(Shaft(), Outpost(), Tomb()));
        var parts = CFSiteTiles.Parts(shape.Annexed);

        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(dug, Is.EqualTo(3), "The rock round a cave has room for all three.");
            Assert.That(parts, Has.Count.EqualTo(3), "Each is one piece, apart from the others.");
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1), "Everything can be walked to from the cave.");
            Assert.That(shape.Annexed.Overlaps(caveFloor), Is.False, "Nothing is dug where the cave already was.");
            Assert.That(shape.Annexed.Overlaps(shape.Rock), Is.False);
            Assert.That(shape.Annexed.IsSubsetOf(shape.Floor));
            Assert.That(shape.Annexed.All(shape.Tiles.ContainsKey), "Every dug tile has a floor laid.");
            Assert.That(shape.WallOverrides.Keys.Any(shape.Floor.Contains), Is.False, "No wall stands on floor.");

            foreach (var part in parts)
            {
                var touching = new HashSet<Vector2i>();
                foreach (var tile in part)
                {
                    foreach (var offset in CFSiteTiles.Ring)
                    {
                        if (caveFloor.Contains(tile + offset))
                            touching.Add(tile + offset);
                    }
                }

                Assert.That(touching, Is.Not.Empty, "It opens into the cave.");
                var (min, max) = CFSiteTiles.Bounds(touching);
                Assert.That(max.X - min.X <= 3 && max.Y - min.Y <= 3, $"It opens into the cave at one place, not along {min} to {max}.");
            }
        });
    }

    /// <summary>A mineshaft is long enough, shored, rich in ore, signed at its mouth, and left with a crate at its end.</summary>
    [Test]
    public void AMineshaftIsShoredSignedAndRichInOre([Range(0, 20)] int seed)
    {
        var shaft = Shaft();
        var (shape, dug, _) = Dug(seed, Cave(shaft));
        var tunnel = shape.Annexed;

        Assert.Multiple(() =>
        {
            Assert.That(dug, Is.EqualTo(1));
            Assert.That(tunnel.Count, Is.GreaterThanOrEqualTo(shaft.MinLength * 2), "Two tiles wide, and at least as long as it must be.");
            Assert.That(shape.Entities.Count(e => e.Id == Sign), Is.EqualTo(1));
            Assert.That(shape.Entities.Count(e => e.Id == Crate), Is.EqualTo(1));
            Assert.That(shape.WallOverrides.Values.Count(id => id == Ore), Is.GreaterThan(3));
            Assert.That(shape.Entities.Where(e => e.Id == Sign || e.Id == Crate || e.Id == Junk).All(e => tunnel.Contains(e.Tile)));

            // No tile of the tunnel has tunnel on more than... a 2-wide tunnel: every tile has a tunnel tile beside it
            // across its width, so no part of it is one tile thin.
            Assert.That(tunnel.All(t => CFSiteTiles.Cardinal.Count(c => tunnel.Contains(t + c)) >= 2), "Two tiles wide throughout.");
        });

        var shored = shape.WallOverrides.Where(kv => kv.Value == Shoring).Select(kv => kv.Key).ToList();
        foreach (var wall in shored)
        {
            Assert.That(CFSiteTiles.Cardinal.Any(c => tunnel.Contains(wall + c)), $"Shoring at {wall} is in the tunnel's wall.");
        }
    }

    /// <summary>An outpost has its own walls inside the rock, a door in front, a door into each room, and no encounter.</summary>
    [Test]
    public void AnOutpostHasItsOwnWallsDoorsAndRooms([Range(0, 20)] int seed)
    {
        var (shape, dug, caveFloor) = Dug(seed, Cave(Outpost()));
        var doors = shape.Entities.Where(e => e.Id == Door).Select(e => e.Tile).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(dug, Is.EqualTo(1));
            Assert.That(shape.Rooms, Has.Count.InRange(3, 4), "The hall and two or three rooms.");
            Assert.That(shape.Rooms.All(r => !r.Encounter), "Nobody waits in it.");
            Assert.That(doors, Has.Count.EqualTo(shape.Rooms.Count), "One door in front, and one from the hall into each room.");
            Assert.That(doors.All(shape.Crossable.Contains));
            Assert.That(shape.WallOverrides.Values.Count(id => id == OutpostWall), Is.GreaterThan(20));

            // Its own walls stand inside stone: none of them touches the cave.
            foreach (var (tile, id) in shape.WallOverrides)
            {
                if (id != OutpostWall)
                    continue;

                Assert.That(CFSiteTiles.Ring.Any(o => caveFloor.Contains(tile + o)), Is.False, $"The wall at {tile} is behind stone.");
            }

            foreach (var room in shape.Rooms)
            {
                for (var x = room.Bounds.Left; x < room.Bounds.Right; x++)
                {
                    for (var y = room.Bounds.Bottom; y < room.Bounds.Top; y++)
                    {
                        Assert.That(shape.Annexed.Contains(new Vector2i(x, y)), $"Room tile {x},{y} is floor.");
                    }
                }
            }
        });
    }

    /// <summary>A tomb is one room of three by three behind its door.</summary>
    [Test]
    public void ATombIsOneSmallRoomBehindADoor([Range(0, 10)] int seed)
    {
        var (shape, dug, _) = Dug(seed, Cave(Tomb()));

        Assert.Multiple(() =>
        {
            Assert.That(dug, Is.EqualTo(1));
            Assert.That(shape.Rooms, Has.Count.EqualTo(1));
            Assert.That(shape.Rooms[0].Bounds.Width, Is.EqualTo(3));
            Assert.That(shape.Rooms[0].Bounds.Height, Is.EqualTo(3));
            Assert.That(shape.Entities.Count(e => e.Id == Door), Is.EqualTo(1));
            Assert.That(shape.WallOverrides.Values.Count(id => id == TombWall), Is.EqualTo(5 * 5 - 9 - 1), "Its wall all round, but the door.");
        });
    }

    [Test]
    public void NothingIsDugAtNoChance()
    {
        var shaft = Shaft();
        shaft.Chance = 0f;
        var (shape, dug, _) = Dug(5, Cave(shaft));
        Assert.That(dug, Is.EqualTo(0));
        Assert.That(shape.Annexed, Is.Empty);
    }

    [Test]
    public void TheSameSeedDigsTheSame()
    {
        var a = Dug(9, Cave(Shaft(), Outpost(), Tomb())).Shape;
        var b = Dug(9, Cave(Shaft(), Outpost(), Tomb())).Shape;
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Annexed.SetEquals(b.Annexed));
    }
}
