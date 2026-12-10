// The room kinds here are built in code, because this test runs with no game and no prototype manager.
#pragma warning disable RA0039
using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The rooms and corridors layout on its own, with no game: it is pure, so any seed can be checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFRoomsShaper))]
public sealed class CFRoomsShaperTest
{
    private static readonly EntProtoId Door = "TestDoor";
    private static readonly EntProtoId Torch = "TestTorch";
    private static readonly EntProtoId Crate = "TestCrate";
    private static readonly EntProtoId Table = "TestTable";
    private static readonly EntProtoId Chair = "TestChair";
    private static readonly EntProtoId Banner = "TestBanner";
    private static readonly EntProtoId Pillar = "TestPillar";
    private static readonly EntProtoId Shelf = "TestShelf";

    private static CFRoomsGenerator Generator(float prefabChance = 0f)
    {
        return new CFRoomsGenerator
        {
            Doors = new List<EntProtoId> { Door },
            Torch = Torch,
            TorchChance = 0.2f,
            PrefabChance = prefabChance,
            Pillars = new CFPillars { Wall = Pillar, Chance = 1f, Torch = Torch, TorchChance = 1f },
        };
    }

    /// <summary>A crowded room, so the checks on solid things have work to do.</summary>
    private static List<CFSiteRoomPrototype> Kinds()
    {
        return new List<CFSiteRoomPrototype>
        {
            new()
            {
                Items = new List<CFRoomItem>
                {
                    new() { Spot = CFRoomSpot.Wall, Min = 4, Max = 12, Entities = new List<EntProtoId> { Crate } },
                    new()
                    {
                        Spot = CFRoomSpot.Wall, Min = 1, Max = 3, Facing = CFRoomFacing.Out,
                        Entities = new List<EntProtoId> { Shelf },
                    },
                    new()
                    {
                        Spot = CFRoomSpot.Centre, Min = 1, Max = 4, Entities = new List<EntProtoId> { Table },
                        Beside = new List<EntProtoId> { Chair }, BesideMax = 4,
                    },
                    new() { Spot = CFRoomSpot.Anywhere, Min = 2, Max = 6, Entities = new List<EntProtoId> { Crate } },
                    new() { Spot = CFRoomSpot.WallMount, Min = 1, Max = 3, Solid = false, Entities = new List<EntProtoId> { Banner } },
                },
            },
        };
    }

    private static CFSiteShape Build(int seed, out List<CFRoomsShaper.Prefab> prefabs, IReadOnlyList<Vector2i> prefabSizes = null, float prefabChance = 0f)
    {
        var shape = new CFSiteShape();
        prefabs = CFRoomsShaper.Shape(Generator(prefabChance), Kinds(), prefabSizes ?? new List<Vector2i>(), seed, Vector2i.Zero, shape);
        return shape;
    }

    [Test]
    public void EveryRoomIsReachableRoundEverythingInIt([Range(0, 40)] int seed)
    {
        var shape = Build(seed, out _);
        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Rooms, Has.Count.GreaterThanOrEqualTo(4), "A layout has a good few rooms.");
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1),
                "Every free tile, doorways included, can be reached from every other.");
            foreach (var room in shape.Rooms)
            {
                Assert.That(open.Any(room.Contains), $"Room at {room.Bounds} has free floor.");
            }
        });
    }

    [Test]
    public void DoorsStandInDoorwaysAndNothingBlocksThem([Range(0, 20)] int seed)
    {
        var shape = Build(seed, out _);
        var doors = shape.Entities.Where(e => e.Id == Door).Select(e => e.Tile).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(doors, Is.Not.Empty);
            Assert.That(doors, Is.Unique);
            foreach (var door in doors)
            {
                Assert.That(shape.Crossable, Does.Contain(door), "A door can be walked through.");
                Assert.That(shape.Occupied, Does.Not.Contain(door));
                Assert.That(shape.Rooms.Any(r => r.Contains(door)), Is.False, "A door is in the wall, not the room.");
                Assert.That(CFSiteTiles.Cardinal.Count(s => shape.Floor.Contains(door + s)), Is.EqualTo(2),
                    "A door has floor on two sides and wall on the others.");
            }
        });
    }

    /// <summary>
    /// Torches and banners hang on a real wall: <c>CFWallmountSystem</c> looks for the wall opposite the rotation's
    /// world vector, and deletes a wall mount with none there.
    /// </summary>
    /// <summary>
    /// Every door has floor on two opposite sides and wall on the other two, so it can be turned to sit in its wall:
    /// face on in a wall running east and west, a quarter turned in one running north and south.
    /// </summary>
    [Test]
    public void DoorsAreTurnedToSitInTheirWall([Range(0, 20)] int seed)
    {
        var shape = Build(seed, out _);
        var doors = shape.Entities.Where(e => e.Id == Door).ToList();
        Assert.That(doors, Is.Not.Empty);
        Assert.That(doors.Any(d => shape.DoorRotation(d.Tile) != Angle.Zero), "Some door stands in a wall running north and south.");
        foreach (var door in doors)
        {
            var eastWest = shape.Floor.Contains(door.Tile + new Vector2i(1, 0)) && shape.Floor.Contains(door.Tile + new Vector2i(-1, 0));
            var northSouth = shape.Floor.Contains(door.Tile + new Vector2i(0, 1)) && shape.Floor.Contains(door.Tile + new Vector2i(0, -1));
            Assert.That(eastWest != northSouth, $"The door at {door.Tile} has floor on two opposite sides only.");
            Assert.That(shape.DoorRotation(door.Tile), Is.EqualTo(eastWest ? Angle.FromDegrees(90) : Angle.Zero),
                $"The door at {door.Tile} is turned to its wall.");
        }
    }

    /// <summary>
    /// Chairs round a table face it, as &gt;o&lt;, and a shelf set out with <c>facing: Out</c> has its back to a wall.
    /// A rotation's world vector is the way the thing faces: south at no turn.
    /// </summary>
    [Test]
    public void ChairsFaceTheirTableAndShelvesHaveTheirBackToTheWall([Range(0, 20)] int seed)
    {
        var shape = Build(seed, out _);
        var tables = shape.Entities.Where(e => e.Id == Table).Select(e => e.Tile).ToHashSet();
        var chairs = shape.Entities.Where(e => e.Id == Chair).ToList();
        var shelves = shape.Entities.Where(e => e.Id == Shelf).ToList();
        var crates = shape.Entities.Where(e => e.Id == Crate).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(chairs, Is.Not.Empty);
            Assert.That(shelves, Is.Not.Empty);
            foreach (var chair in chairs)
            {
                Assert.That(tables, Does.Contain(chair.Tile + Step(chair.Rotation)),
                    $"The chair at {chair.Tile} faces its table.");
            }

            foreach (var shelf in shelves)
            {
                var behind = shelf.Tile - Step(shelf.Rotation);
                Assert.That(shape.Floor, Does.Not.Contain(behind), $"The shelf at {shelf.Tile} has its back to a wall.");
                Assert.That(shape.Floor, Does.Contain(shelf.Tile + Step(shelf.Rotation)),
                    $"The shelf at {shelf.Tile} faces into the room.");
            }

            Assert.That(crates.All(c => c.Rotation == Angle.Zero), "A crate with no facing is not turned.");
        });
    }

    /// <summary>The tile one step the way a rotation faces.</summary>
    private static Vector2i Step(Angle rotation)
    {
        var vector = rotation.ToWorldVec();
        return new Vector2i((int) MathF.Round(vector.X), (int) MathF.Round(vector.Y));
    }

    [Test]
    public void WallMountsFaceAWall([Range(0, 10)] int seed)
    {
        var shape = Build(seed, out _);
        var mounts = shape.Entities.Where(e => e.Id == Torch || e.Id == Banner).ToList();
        var pillars = shape.Entities.Where(e => e.Id == Pillar).Select(e => e.Tile).ToHashSet();

        Assert.That(mounts, Is.Not.Empty);
        Assert.That(pillars, Is.Not.Empty, "Big rooms get pillars.");
        foreach (var mount in mounts)
        {
            var vector = mount.Rotation.ToWorldVec();
            var wall = mount.Tile - new Vector2i((int) MathF.Round(vector.X), (int) MathF.Round(vector.Y));
            Assert.That(!shape.Floor.Contains(wall) || pillars.Contains(wall),
                $"Behind the mount at {mount.Tile} is a wall or a pillar.");
            Assert.That(shape.Walkable, Does.Contain(mount.Tile));
        }
    }

    [Test]
    public void PillarsStandOnlyInBigRoomsAndAreNotFloor([Range(0, 10)] int seed)
    {
        var shape = Build(seed, out _);
        foreach (var pillar in shape.Entities.Where(e => e.Id == Pillar).Select(e => e.Tile))
        {
            var room = shape.Rooms.Single(r => r.Contains(pillar));
            Assert.That(Math.Max(room.Bounds.Width, room.Bounds.Height), Is.GreaterThanOrEqualTo(8));
            Assert.That(shape.Walkable, Does.Not.Contain(pillar), "A pillar is not floor to stand on.");
            Assert.That(shape.Occupied, Does.Contain(pillar));
        }
    }

    [Test]
    public void AHandMappedRoomGetsARoomBigEnough()
    {
        var sizes = new List<Vector2i> { new(7, 5) };
        var shape = Build(3, out var prefabs, sizes, prefabChance: 1f);

        Assert.That(prefabs, Has.Count.EqualTo(1));
        var prefab = prefabs[0];
        var footprint = new Box2i(prefab.Origin, prefab.Origin + sizes[0]);
        var room = shape.Rooms.Single(r => r.Kind == "prefab");
        Assert.Multiple(() =>
        {
            Assert.That(room.Contains(footprint.BottomLeft) && room.Contains(footprint.TopRight - Vector2i.One),
                "The hand-mapped room fits inside the room laid for it.");
            Assert.That(shape.Entities.Any(e => room.Contains(e.Tile) && e.Id != Door), Is.False,
                "Nothing is set out in a room the map will fill.");
        });
    }

    [Test]
    public void TheSameSeedGivesTheSameLayout()
    {
        var a = Build(21, out _);
        var b = Build(21, out _);
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Walkable.SetEquals(b.Walkable));
    }

    [Test]
    public void TilesForAndCellsForAgree()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFRoomsShaper.TilesFor(3, 2), Is.EqualTo(5));
            Assert.That(CFRoomsShaper.TilesFor(5, 2), Is.EqualTo(8));
            Assert.That(CFRoomsShaper.TilesFor(7, 2), Is.EqualTo(11));
            Assert.That(CFRoomsShaper.CellsFor(5, 2), Is.EqualTo(3));
            Assert.That(CFRoomsShaper.CellsFor(6, 2), Is.EqualTo(5));
            Assert.That(CFRoomsShaper.TilesFor(3, 1), Is.EqualTo(3), "With corridors one wide it is the classic grid.");
        });
    }
}
