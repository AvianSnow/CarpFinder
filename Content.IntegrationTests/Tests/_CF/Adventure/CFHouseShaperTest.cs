// The room kinds here are built in code, because this test runs with no game and no prototype manager.
#pragma warning disable RA0039
using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The ruined hamlet on its own, with no game: it is pure, so any seed can be checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFHouseShaper))]
public sealed class CFHouseShaperTest
{
    private static readonly EntProtoId Wall = "TestWall";
    private static readonly EntProtoId Frame = "TestFrame";
    private static readonly EntProtoId Window = "TestWindow";
    private static readonly EntProtoId Door = "TestDoor";
    private static readonly EntProtoId Roof = "TestRoof";
    private static readonly EntProtoId Well = "TestWell";
    private static readonly EntProtoId Tree = "TestTree";
    private static readonly EntProtoId Bed = "TestBed";
    private static readonly EntProtoId Pew = "TestPew";

    private static CFHousesGenerator Generator()
    {
        return new CFHousesGenerator
        {
            Buildings = new List<CFBuildingType>
            {
                new()
                {
                    Name = "Hall", Min = 1, Max = 1, MinWidth = 11, MaxWidth = 13, MinDepth = 10, MaxDepth = 12,
                    Rooms = new List<ProtoId<CFSiteRoomPrototype>> { "Front", "Back", "Back" },
                },
                new()
                {
                    Name = "House", MinWidth = 7, MaxWidth = 9, MinDepth = 8, MaxDepth = 10,
                    Rooms = new List<ProtoId<CFSiteRoomPrototype>> { "Front", "Back" },
                },
            },
            Materials = new List<CFHouseMaterial>
            {
                new()
                {
                    Name = "Test", Wall = Wall, Frame = Frame, Window = Window, BrokenWindow = Window,
                    Doors = new List<EntProtoId> { Door },
                    Floors = new List<ProtoId<Content.Shared.Maps.ContentTileDefinition>> { "TestFloor" },
                    Roof = Roof,
                },
            },
            Well = Well,
            GapChance = 0.1f,
            Yard = new List<CFSiteScatter> { new() { Chance = 0.08f, Entities = new List<EntProtoId> { Tree } } },
        };
    }

    private static Dictionary<string, CFSiteRoomPrototype> Kinds()
    {
        var kind = new CFSiteRoomPrototype
        {
            Items = new List<CFRoomItem>
            {
                new() { Spot = CFRoomSpot.Wall, Min = 2, Max = 6, Entities = new List<EntProtoId> { Bed } },
                new()
                {
                    Spot = CFRoomSpot.Row, Inset = 1, Min = 3, Max = 9, Facing = CFRoomFacing.In,
                    Entities = new List<EntProtoId> { Pew },
                },
                new() { Spot = CFRoomSpot.Anywhere, Min = 1, Max = 3, Entities = new List<EntProtoId> { Bed } },
            },
        };
        return new Dictionary<string, CFSiteRoomPrototype> { { "Front", kind }, { "Back", kind } };
    }

    private static readonly Dictionary<string, IReadOnlyList<Vector2i>> NoPrefabs = new();

    private static CFSiteShape Build(int seed)
    {
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(Generator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, shape);
        return shape;
    }

    private static HashSet<Vector2i> TilesOf(CFSiteShape shape, params EntProtoId[] ids)
    {
        return shape.Entities.Where(e => ids.Contains(e.Id)).Select(e => e.Tile).ToHashSet();
    }

    [Test]
    public void EverythingCanBeReachedRoundEverythingElse([Range(0, 30)] int seed)
    {
        var shape = Build(seed);
        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(shape.WallIn, Is.False, "A hamlet stands on open ground.");
            Assert.That(shape.Rooms, Has.Count.GreaterThanOrEqualTo(5), "A hamlet has a good few rooms.");
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1),
                "Every room and every bit of open ground can be reached from every other.");
            foreach (var room in shape.Rooms)
            {
                Assert.That(open.Any(room.Contains), $"Room at {room.Bounds} has free floor.");
            }
        });
    }

    [Test]
    public void HousesStandApartWithRoofsOverThemAndTheWellClear([Range(0, 20)] int seed)
    {
        var shape = Build(seed);
        var walls = TilesOf(shape, Wall, Frame, Window);
        var roofs = TilesOf(shape, Roof);
        var doors = TilesOf(shape, Door);

        Assert.Multiple(() =>
        {
            Assert.That(walls, Is.Not.Empty);
            Assert.That(roofs, Is.Not.Empty);
            Assert.That(roofs.Overlaps(shape.GroundTiles), Is.False, "No roof hangs over open ground.");
            Assert.That(walls.Overlaps(shape.GroundTiles), Is.False, "No wall stands on open ground.");
            Assert.That(shape.Occupied.Overlaps(doors), Is.False, "Nothing blocks a door.");
            Assert.That(TilesOf(shape, Well), Is.EquivalentTo(new[] { Vector2i.Zero }), "The well is in the middle.");
            Assert.That(walls.Any(w => Math.Abs(w.X) <= 4 && Math.Abs(w.Y) <= 4), Is.False, "No house in the well's clearing.");
            foreach (var tree in TilesOf(shape, Tree))
            {
                Assert.That(walls.Any(w => Math.Abs(w.X - tree.X) <= 2 && Math.Abs(w.Y - tree.Y) <= 2), Is.False,
                    $"The tree at {tree} keeps clear of the walls.");
            }
        });
    }

    /// <summary>The streets cross in the square three tiles wide, and run on past the buildings.</summary>
    [Test]
    public void StreetsAreThreeWideAndCrossAtTheWell([Range(0, 5)] int seed)
    {
        var shape = Build(seed);
        var street = new CFHousesGenerator().Street;
        Assert.Multiple(() =>
        {
            for (var k = 5; k <= 20; k++)
            {
                for (var w = -1; w <= 1; w++)
                {
                    foreach (var tile in new[] { new Vector2i(k, w), new Vector2i(-k, w), new Vector2i(w, k), new Vector2i(w, -k) })
                    {
                        Assert.That(shape.Tiles.GetValueOrDefault(tile), Is.EqualTo(street), $"Street at {tile}.");
                    }
                }
            }
        });
    }

    /// <summary>
    /// Rooms are walled off from each other: no floor of one room touches another's, every room has a way in
    /// (a door, a doorway, or a gap in the outer wall), and the building with three rooms has all three.
    /// </summary>
    [Test]
    public void RoomsAreWalledOffWithADoorBetween([Range(0, 20)] int seed)
    {
        var shape = Build(seed);
        var doors = TilesOf(shape, Door);

        Assert.Multiple(() =>
        {
            foreach (var room in shape.Rooms)
            {
                var ways = 0;
                for (var x = room.Bounds.Left; x < room.Bounds.Right; x++)
                {
                    for (var y = room.Bounds.Bottom; y < room.Bounds.Top; y++)
                    {
                        foreach (var side in CFSiteTiles.Cardinal)
                        {
                            var next = new Vector2i(x, y) + side;
                            if (room.Contains(next))
                                continue;

                            Assert.That(shape.Rooms.Any(r => r != room && r.Contains(next)), Is.False,
                                $"Room at {room.Bounds} touches another room at {next} with no wall between.");
                            if (doors.Contains(next) || shape.Walkable.Contains(next))
                                ways++;
                        }
                    }
                }

                Assert.That(ways, Is.GreaterThan(0), $"Room at {room.Bounds} has a way in.");
            }

            Assert.That(shape.Rooms.Count(r => r.Kind == "Back"), Is.GreaterThanOrEqualTo(2),
                "The hall has two rooms behind its front room.");
        });
    }

    /// <summary>
    /// A house's door is turned to sit in its wall: the walls stand on floor tiles, which once made every door look as
    /// if it had floor all round and left it unturned. Its two sides along the wall are wall, the two across are not.
    /// </summary>
    [Test]
    public void DoorsAreTurnedToSitInTheirWall([Range(0, 20)] int seed)
    {
        var shape = Build(seed);
        var walls = TilesOf(shape, Wall, Frame, Window);
        var doors = shape.Entities.Where(e => e.Id == Door).Select(e => e.Tile).ToList();
        Assert.That(doors, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (var door in doors)
            {
                var turned = shape.DoorRotation(door) == Angle.FromDegrees(90);
                var along = turned ? new Vector2i(0, 1) : new Vector2i(1, 0);
                var through = turned ? new Vector2i(1, 0) : new Vector2i(0, 1);
                string What(Vector2i t) => $"{t} wall {walls.Contains(t)}, walkable {shape.Walkable.Contains(t)}";
                var around = string.Join("; ", CFSiteTiles.Cardinal.Select(s => What(door + s)));
                Assert.That(walls, Does.Contain(door + along).And.Contain(door - along),
                    $"The door at {door} has wall on both sides along its wall. Around it: {around}");
                Assert.That(walls, Does.Not.Contain(door + through).And.Not.Contain(door - through),
                    $"The door at {door} opens both ways through its wall.");
            }
        });
    }

    /// <summary>Houses face the street every way, so some doors are in walls running north and south.</summary>
    [Test]
    public void SomeDoorsAreTurnedAQuarter()
    {
        var turned = 0;
        for (var seed = 0; seed <= 20; seed++)
        {
            var shape = Build(seed);
            turned += shape.Entities.Count(e => e.Id == Door && shape.DoorRotation(e.Tile) != Angle.Zero);
        }

        Assert.That(turned, Is.GreaterThan(0));
    }

    /// <summary>A row with <c>facing: In</c>, such as the nave's pews, faces the room's back wall.</summary>
    [Test]
    public void ARowFacesTheBackWall([Range(0, 10)] int seed)
    {
        var shape = Build(seed);
        var pews = shape.Entities.Where(e => e.Id == Pew).ToList();
        Assert.That(pews, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (var pew in pews)
            {
                var room = shape.Rooms.Single(r => r.Contains(pew.Tile));
                var vector = pew.Rotation.ToWorldVec();
                var facing = new Vector2i((int) System.MathF.Round(vector.X), (int) System.MathF.Round(vector.Y));
                Assert.That(facing, Is.EqualTo(room.Back), $"The pew at {pew.Tile} faces the back wall.");
            }
        });
    }

    /// <summary>
    /// A building type with a hand-mapped prefab, at chance 1, stamps it: the footprint is the prefab's size, its
    /// front (mapped facing south) is turned to the street, and nothing is generated inside it.
    /// </summary>
    [Test]
    public void AHandMappedBuildingIsTurnedToFaceTheStreet([Range(0, 10)] int seed)
    {
        var gen = Generator();
        gen.Buildings[0].PrefabTag = "TestHall";
        gen.Buildings[0].PrefabChance = 1f;
        var prefabs = new Dictionary<string, IReadOnlyList<Vector2i>> { { "TestHall", new List<Vector2i> { new(11, 9) } } };
        var shape = new CFSiteShape();
        var stamps = CFHouseShaper.Shape(gen, Kinds(), prefabs, seed, Vector2i.Zero, shape);
        var street = gen.Street;

        Assert.That(stamps, Has.Count.EqualTo(1), "The hall is the one hand-mapped building.");
        var stamp = stamps[0];
        var front = stamp.Rotation.RotateVec(new System.Numerics.Vector2(0, -1));
        var frontStep = new Vector2i((int) MathF.Round(front.X), (int) MathF.Round(front.Y));
        var box = stamp.Footprint;

        Assert.Multiple(() =>
        {
            Assert.That(stamp.Tag, Is.EqualTo("TestHall"));
            if (frontStep.Y != 0)
                Assert.That((box.Width, box.Height), Is.EqualTo((11, 9)), "Its width runs along the street.");
            else
                Assert.That((box.Width, box.Height), Is.EqualTo((9, 11)), "Turned a quarter, its width runs along the street.");

            // The row just outside its front is street.
            var outside = new List<Vector2i>();
            for (var x = box.Left; x < box.Right; x++)
            {
                for (var y = box.Bottom; y < box.Top; y++)
                {
                    var tile = new Vector2i(x, y) + frontStep;
                    if (!(tile.X >= box.Left && tile.X < box.Right && tile.Y >= box.Bottom && tile.Y < box.Top))
                        outside.Add(tile);
                }
            }

            Assert.That(outside.Count(t => shape.Tiles.GetValueOrDefault(t) == street), Is.GreaterThan(outside.Count / 2),
                "Its front opens onto the street.");
            Assert.That(shape.Entities.Any(e => e.Tile.X >= box.Left && e.Tile.X < box.Right && e.Tile.Y >= box.Bottom
                && e.Tile.Y < box.Top), Is.False, "Nothing is generated inside it.");
            Assert.That(shape.Rooms.Any(r => r.Kind == "prefab"), "Its inside is a room for an encounter.");
        });
    }

    [Test]
    public void TheSameSeedGivesTheSameHamlet()
    {
        var a = Build(17);
        var b = Build(17);
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Walkable.SetEquals(b.Walkable));
    }
}
