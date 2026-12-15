using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Planet;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// Where the stairs of a crypt three floors under the planet go, and the building over the way down. Plain arithmetic,
/// no game.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetDescent))]
public sealed class CFPlanetDescentTest
{
    private static readonly Vector2i[] Ways = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    private static HashSet<Vector2i> Box(int left, int bottom, int right, int top)
    {
        var tiles = new HashSet<Vector2i>();
        for (var x = left; x < right; x++)
        {
            for (var y = bottom; y < top; y++)
            {
                tiles.Add(new Vector2i(x, y));
            }
        }

        return tiles;
    }

    [Test]
    public void AStairHasRoomOnBothFloorsAndIsFarFromTheWayIn()
    {
        var upper = Box(0, 0, 10, 3);
        var lower = Box(0, 0, 3, 10);
        var stair = CFPlanetDescent.FindStair(upper, lower, new Vector2i(0, 0));

        Assert.That(stair, Is.Not.Null, "The floors share a corner with room for a stair.");
        Assert.That(CFPlanetDescent.Fits(stair!.Value, upper, lower));
        Assert.That(upper, Does.Contain(stair.Value.Arrival), "It arrives on floor above.");

        var nearest = CFPlanetDescent.FindStair(upper, lower, new Vector2i(2, 2))!.Value;
        Assert.That((stair.Value.Tile - new Vector2i(0, 0)).Length, Is.GreaterThanOrEqualTo(1.4f),
            "It is put away from the way in.");
        Assert.That(CFPlanetDescent.Fits(nearest, upper, lower));
    }

    [Test]
    public void FloorsThatDoNotOverlapHaveNoStair()
    {
        Assert.That(CFPlanetDescent.FindStair(Box(0, 0, 5, 5), Box(10, 10, 15, 15), Vector2i.Zero), Is.Null);

        // Overlapping by a single tile is not room enough.
        Assert.That(CFPlanetDescent.FindStair(Box(0, 0, 5, 5), Box(4, 4, 9, 9), Vector2i.Zero), Is.Null);
    }

    [Test]
    public void TheWayUpIsNearestTheMiddle()
    {
        var floor = Box(-20, -20, 20, 20);
        var entry = CFPlanetDescent.FindEntry(floor, new Vector2i(7, -3));
        Assert.That(entry, Is.Not.Null);
        Assert.That(entry!.Value.Tile, Is.EqualTo(new Vector2i(7, -3)));
        Assert.That(floor, Does.Contain(entry.Value.Approach));

        Assert.That(CFPlanetDescent.FindEntry(new HashSet<Vector2i> { new(0, 0) }, Vector2i.Zero), Is.Null,
            "One tile is no room for a stair.");
    }

    [Test]
    public void TheDoorFacesTheWayInWhereTheFloorAllows()
    {
        var floor = Box(-20, -20, 20, 20);
        foreach (var (from, way) in new[]
                 {
                     (new Vector2i(0, 100), new Vector2i(0, 1)), (new Vector2i(100, 0), new Vector2i(1, 0)),
                     (new Vector2i(0, -100), new Vector2i(0, -1)), (new Vector2i(-100, 3), new Vector2i(-1, 0)),
                 })
        {
            var entry = CFPlanetDescent.FindEntry(floor, Vector2i.Zero, from);
            Assert.That(entry!.Value.Climb, Is.EqualTo(way), $"From {from} the stair climbs toward it, so the door faces it.");
        }

        // A corridor running east and west cannot face north: it takes what it has.
        var corridor = Box(-5, 0, 5, 1);
        Assert.That(CFPlanetDescent.FindEntry(corridor, Vector2i.Zero, new Vector2i(0, 100)), Is.Not.Null);
    }

    [Test]
    public void TheBuildingWallsTheWayDownInWithTheDoorPastTheArrival()
    {
        foreach (var kind in new[] { CFDescentHall.Mausoleum, CFDescentHall.Chapel, CFDescentHall.Temple, CFDescentHall.CaveMouth })
        {
            foreach (var way in Ways)
            {
                var stair = new CFDescentStair(new Vector2i(5, 5), way);
                var hall = CFPlanetDescent.Hall(stair, kind);
                var inside = new HashSet<Vector2i>(hall.Floor) { hall.Door };

                Assert.Multiple(() =>
                {
                    foreach (var open in stair.Opening)
                    {
                        Assert.That(hall.Floor, Does.Contain(open), $"{kind} {way}: the opening is inside.");
                    }

                    Assert.That(hall.Floor, Does.Contain(stair.Arrival), $"{kind} {way}: so is the arrival.");
                    Assert.That(hall.Walls, Does.Not.Contain(hall.Door));
                    Assert.That(Ways.Any(w => hall.Floor.Contains(hall.Door + w)), $"{kind} {way}: the door opens inside.");
                    Assert.That((hall.Door - stair.Tile).Length, Is.GreaterThan((stair.Arrival - stair.Tile).Length),
                        $"{kind} {way}: the door is past the arrival, away from the opening.");

                    // Walled all round: from inside, every step leads inside, into a wall, or out of the door.
                    foreach (var tile in hall.Floor)
                    {
                        foreach (var w in Ways)
                        {
                            var next = tile + w;
                            Assert.That(inside.Contains(next) || hall.Walls.Contains(next), $"{kind} {way}: {next} is walled.");
                        }
                    }

                    foreach (var tile in inside.Concat(hall.Walls))
                    {
                        Assert.That(tile.X >= hall.Bounds.Left && tile.X < hall.Bounds.Right &&
                                    tile.Y >= hall.Bounds.Bottom && tile.Y < hall.Bounds.Top, $"{kind} {way}: {tile} is in the bounds.");
                    }
                });
            }
        }

        var widths = new[] { CFDescentHall.Mausoleum, CFDescentHall.Chapel, CFDescentHall.Temple, CFDescentHall.CaveMouth }
            .Select(kind => CFPlanetDescent.Hall(new CFDescentStair(Vector2i.Zero, new Vector2i(0, 1)), kind).Bounds.Width)
            .ToArray();
        Assert.That(widths, Is.EqualTo(new[] { 5, 7, 9, 5 }), "3, 5, 7 and 3 tiles inside, and the walls.");
    }

    [Test]
    public void DeeperFloorsAreHarderUpToFive()
    {
        Assert.That(CFPlanetDescent.FloorLevel(2, 0), Is.EqualTo(2));
        Assert.That(CFPlanetDescent.FloorLevel(2, 2), Is.EqualTo(4));
        Assert.That(CFPlanetDescent.FloorLevel(0, 0), Is.EqualTo(1), "A level 0 region's crypt is built for level 1.");
        Assert.That(CFPlanetDescent.FloorLevel(5, 2), Is.EqualTo(5));
    }
}
