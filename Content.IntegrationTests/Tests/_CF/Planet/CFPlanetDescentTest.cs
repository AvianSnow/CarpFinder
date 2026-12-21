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

    /// <summary>
    /// With tiles to keep off (what a stage put on the ground, its trail), the way up is the nearest one whose building
    /// covers none of them, and there is none when every building would.
    /// </summary>
    [Test]
    public void TheWayUpKeepsItsBuildingOffWhatItMustNotClear()
    {
        var floor = Box(-20, -20, 20, 20);
        var avoid = Box(-8, -8, 9, 9);
        var entry = CFPlanetDescent.FindEntry(floor, Vector2i.Zero, null, CFDescentHall.CaveMouth, avoid);
        Assert.That(entry, Is.Not.Null, "There is room past what must be kept clear.");
        var hall = CFPlanetDescent.Hall(entry!.Value, CFDescentHall.CaveMouth);
        var box = hall.Bounds;
        Assert.That(avoid.Where(t => t.X >= box.Left && t.X < box.Right && t.Y >= box.Bottom && t.Y < box.Top), Is.Empty,
            "No tile of its building's box is one to keep clear.");

        var plain = CFPlanetDescent.FindEntry(floor, Vector2i.Zero)!.Value;
        Assert.That((entry.Value.Tile - Vector2i.Zero).Length, Is.GreaterThan((plain.Tile - Vector2i.Zero).Length),
            "It went further out than it would with nothing to keep off.");

        Assert.That(CFPlanetDescent.FindEntry(floor, Vector2i.Zero, null, CFDescentHall.CaveMouth, Box(-30, -30, 30, 30)), Is.Null,
            "With nowhere clear there is no way up.");
    }

    /// <summary>
    /// Where a floor below with a landing (a lair) is set: a tile of the floor above with room for a stair through it
    /// some way, three free tiles in a line, nearest where it was wanted.
    /// </summary>
    [Test]
    public void ALandingGoesUnderRoomForAStair()
    {
        var upper = Box(0, 0, 10, 1);
        upper.UnionWith(Box(4, 0, 5, 10));
        var landing = CFPlanetDescent.FindLanding(upper, new Vector2i(20, 20));
        Assert.That(landing, Is.Not.Null);
        var tile = landing!.Value;
        Assert.That(Ways.Any(w => upper.Contains(tile) && upper.Contains(tile + w) && upper.Contains(tile - w)),
            "Three free tiles in a line go through it.");
        Assert.That(tile, Is.EqualTo(new Vector2i(4, 8)), "It is the nearest such tile to where it was wanted.");

        Assert.That(CFPlanetDescent.FindLanding(Box(0, 0, 2, 2), Vector2i.Zero), Is.Null, "Two by two is too small.");
    }

    /// <summary>
    /// A cave's mouth over the way down stands on the ground it is given, with the ground outside its door, and its
    /// walls never cut that ground off from where the party comes from: in a corridor it faces back down it.
    /// </summary>
    [Test]
    public void AMouthStandsOnTheGroundAndLeavesTheWayToItOpen()
    {
        var floor = Box(-10, -10, 70, 10);
        var corridor = Box(0, -1, 60, 2);
        var from = new Vector2i(0, 0);
        var mouth = CFPlanetDescent.FindMouth(floor, corridor, from, CFDescentHall.CaveMouth, new Vector2i(30, 0));
        Assert.That(mouth, Is.Not.Null, "The corridor has room for a mouth.");
        var stair = mouth!.Value;
        var hall = CFPlanetDescent.Hall(stair, CFDescentHall.CaveMouth);
        var outside = hall.Door + stair.Climb;

        Assert.Multiple(() =>
        {
            Assert.That(corridor, Does.Contain(stair.Tile), "It stands on the ground.");
            Assert.That(floor, Does.Contain(stair.Approach));
            Assert.That(corridor, Does.Contain(outside), "Its door opens onto the ground.");
            Assert.That((stair.Tile - new Vector2i(30, 0)).Length, Is.LessThan(12), "It is near where it was wanted.");

            // Walk the corridor round the walls and the opening: the door is reached from where the party comes.
            var blocked = new HashSet<Vector2i>(hall.Walls);
            blocked.UnionWith(stair.Opening);
            var seen = new HashSet<Vector2i> { from };
            var open = new Queue<Vector2i>();
            open.Enqueue(from);
            while (open.TryDequeue(out var tile))
            {
                foreach (var w in Ways)
                {
                    var next = tile + w;
                    if (corridor.Contains(next) && !blocked.Contains(next) && seen.Add(next))
                        open.Enqueue(next);
                }
            }

            Assert.That(seen, Does.Contain(outside), "The walls leave the way to the door open.");
        });

        Assert.That(CFPlanetDescent.FindMouth(floor, Box(100, 100, 101, 101), new Vector2i(100, 100), CFDescentHall.CaveMouth,
            Vector2i.Zero), Is.Null, "No mouth off the ground.");

        // What stands on the ground near where it is wanted is kept out of the mouth's box.
        var avoid = Box(24, -1, 37, 2);
        var kept = CFPlanetDescent.FindMouth(floor, corridor, from, CFDescentHall.CaveMouth, new Vector2i(30, 0), avoid);
        Assert.That(kept, Is.Not.Null, "There is room further off.");
        var box = CFPlanetDescent.Hall(kept!.Value, CFDescentHall.CaveMouth).Bounds;
        Assert.That(avoid.Any(t => t.X >= box.Left && t.X < box.Right && t.Y >= box.Bottom && t.Y < box.Top), Is.False,
            "Nothing to keep is under the mouth.");
    }

    /// <summary>
    /// Round a bend the walls are what matter: a mouth set across the bend would wall the way on into it, and one facing
    /// into a dead end would wall its own door off, so neither is taken however near it stands, and the one taken opens
    /// where the party can walk.
    /// </summary>
    [Test]
    public void AMouthNeverWallsOffTheWayToItsOwnDoor()
    {
        var floor = Box(-10, -10, 50, 40);
        // A corridor east, a bend north at its end, and a dead end on past the bend.
        var ground = Box(0, -1, 40, 2);
        ground.UnionWith(Box(27, 2, 30, 30));
        var from = new Vector2i(0, 0);
        var target = new Vector2i(28, 6);

        var acrossTheBend = new CFDescentStair(new Vector2i(28, 0), new Vector2i(0, 1));
        var intoThePocket = new CFDescentStair(new Vector2i(33, 0), new Vector2i(1, 0));
        Assert.Multiple(() =>
        {
            Assert.That(CFPlanetDescent.Reachable(ground, from, acrossTheBend, CFDescentHall.CaveMouth), Is.False,
                "A mouth across the bend walls the way north off.");
            Assert.That(CFPlanetDescent.Reachable(ground, from, intoThePocket, CFDescentHall.CaveMouth), Is.False,
                "A mouth facing into the dead end walls its own door off.");
        });

        var mouth = CFPlanetDescent.FindMouth(floor, ground, from, CFDescentHall.CaveMouth, target);
        Assert.That(mouth, Is.Not.Null, "There is room round the bend.");
        var stair = mouth!.Value;
        var hall = CFPlanetDescent.Hall(stair, CFDescentHall.CaveMouth);
        var outside = hall.Door + stair.Climb;

        Assert.Multiple(() =>
        {
            Assert.That(stair, Is.Not.EqualTo(acrossTheBend), "Not the mouth across the bend.");
            Assert.That(stair, Is.Not.EqualTo(intoThePocket), "Not the mouth facing into the dead end.");
            Assert.That(ground, Does.Contain(outside), "Its door opens onto the ground.");

            var blocked = new HashSet<Vector2i>(hall.Walls);
            blocked.UnionWith(hall.Floor);
            var seen = new HashSet<Vector2i> { from };
            var open = new Queue<Vector2i>();
            open.Enqueue(from);
            while (open.TryDequeue(out var tile))
            {
                foreach (var w in Ways)
                {
                    var next = tile + w;
                    if (ground.Contains(next) && !blocked.Contains(next) && seen.Add(next))
                        open.Enqueue(next);
                }
            }

            Assert.That(seen, Does.Contain(outside), "The way to its door is open round its walls.");
        });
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

    [Test]
    public void SeveralStairsAreSpreadApart()
    {
        var upper = Box(0, 0, 40, 40);
        var lower = Box(0, 0, 40, 40);
        var stairs = CFPlanetDescent.FindStairs(upper, lower, new Vector2i(0, 0), 3);

        Assert.That(stairs, Has.Count.EqualTo(3), "Two wide floors have room for three ways down.");
        foreach (var stair in stairs)
        {
            Assert.That(CFPlanetDescent.Fits(stair, upper, lower), $"The stair at {stair.Tile} has room on both floors.");
        }

        for (var a = 0; a < stairs.Count; a++)
        {
            for (var b = a + 1; b < stairs.Count; b++)
            {
                Assert.That((stairs[a].Tile - stairs[b].Tile).Length, Is.GreaterThanOrEqualTo(CFPlanetDescent.StairSpread),
                    $"The stairs at {stairs[a].Tile} and {stairs[b].Tile} are far apart.");
            }
        }

        Assert.That(stairs[0], Is.EqualTo(CFPlanetDescent.FindStair(upper, lower, new Vector2i(0, 0))),
            "The first is the one a single way down would be.");
    }

    [Test]
    public void FewerStairsWhereOnlyFewerFit()
    {
        var upper = Box(0, 0, 8, 8);
        var lower = Box(0, 0, 8, 8);
        var stairs = CFPlanetDescent.FindStairs(upper, lower, new Vector2i(0, 0), 3);
        Assert.That(stairs, Has.Count.EqualTo(1), "A small floor has room for one way down only.");
        Assert.That(CFPlanetDescent.FindStairs(Box(0, 0, 2, 1), Box(5, 5, 6, 6), Vector2i.Zero, 3), Is.Empty, "None where none fits.");
    }

    [Test]
    public void ALandingIsMovedToWhereItsSideChambersHaveRoomAbove()
    {
        // The floor above: room over the landing at the target and 6 further on, but over the side chamber only 6 on.
        var upper = Box(0, 0, 3, 1);
        upper.UnionWith(Box(6, 0, 9, 1));
        upper.UnionWith(Box(6, 10, 9, 11));
        var side = new HashSet<Vector2i> { new(-1, 10), new(0, 10), new(1, 10) };
        var sides = new List<IReadOnlySet<Vector2i>> { side };

        Assert.That(CFPlanetDescent.FindLanding(upper, new Vector2i(1, 0)), Is.EqualTo(new Vector2i(1, 0)), "Alone, the nearest.");
        Assert.That(CFPlanetDescent.FindLanding(upper, new Vector2i(1, 0), sides, 12), Is.EqualTo(new Vector2i(7, 0)),
            "With a side chamber, where a stair into that has room above as well.");
        Assert.That(CFPlanetDescent.FindLanding(upper, new Vector2i(1, 0), sides, 3), Is.EqualTo(new Vector2i(1, 0)),
            "Never further than it may look.");
    }

    [Test]
    public void AWayIsCutToAMouthAmongTheTrees()
    {
        // Open ground on the left, trees everywhere else. The mouth stands in the trees, its door facing away.
        var walkable = Box(-20, -20, -10, 20);
        var open = Box(-20, -20, 20, 20);
        var stair = new CFDescentStair(new Vector2i(5, 0), new Vector2i(1, 0));
        var hall = CFPlanetDescent.Hall(stair, CFDescentHall.CaveMouth);
        var from = new Vector2i(-15, 0);

        var cut = CFPlanetDescent.CutPath(walkable, open, from, stair, CFDescentHall.CaveMouth);
        Assert.That(cut, Is.Not.Null.And.Not.Empty, "A way is found through the trees.");
        Assert.That(cut!.Any(walkable.Contains), Is.False, "Only trees are cut.");
        Assert.That(cut.Any(t => hall.Floor.Contains(t) || hall.Walls.Contains(t) || t == hall.Door), Is.False, "Never through the building.");

        // With those cut, the tile outside the door is walked to from the open ground.
        var ground = new HashSet<Vector2i>(walkable);
        ground.UnionWith(cut);
        Assert.That(CFPlanetDescent.Reachable(ground, from, stair, CFDescentHall.CaveMouth), "The mouth is reached over what was cut.");

        Assert.That(CFPlanetDescent.CutPath(walkable, walkable, from, stair, CFDescentHall.CaveMouth), Is.Null, "None where nothing may be cut.");
    }
}
