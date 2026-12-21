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
    private static readonly EntProtoId Stairs = "TestStairs";
    private static readonly EntProtoId Table = "TestTable";
    private static readonly EntProtoId Chair = "TestChair";
    private static readonly EntProtoId Ramp = "TestRoofRamp";
    private static readonly EntProtoId RampCorner = "TestRoofRampCorner";
    private static readonly EntProtoId RampInner = "TestRoofRampInner";
    private const string RoofFloor = "TestRoofFloor";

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
                new()
                {
                    Spot = CFRoomSpot.Centre, Min = 1, Max = 2, Entities = new List<EntProtoId> { Table },
                    Beside = new List<EntProtoId> { Chair }, BesideMax = 4,
                },
            },
        };
        return new Dictionary<string, CFSiteRoomPrototype> { { "Front", kind }, { "Back", kind }, { "Upper", kind } };
    }

    private static readonly Dictionary<string, IReadOnlyList<Vector2i>> NoPrefabs = new();

    /// <summary>The same village, but its houses may have two or three storeys.</summary>
    private static CFHousesGenerator RaisedGenerator()
    {
        var gen = Generator();
        gen.Buildings[1].Storeys = new List<float> { 0, 1, 1 };
        gen.Materials[0].Stairs = Stairs;
        gen.Materials[0].RoofTile = RoofFloor;
        gen.Materials[0].RoofRamp = Ramp;
        gen.Materials[0].RoofRampCorner = RampCorner;
        gen.Materials[0].RoofRampInnerCorner = RampInner;
        gen.UpperRooms = new List<ProtoId<CFSiteRoomPrototype>> { "Upper" };
        return gen;
    }

    private static CFSiteShape BuildBudgeted(int seed, CFLevelBudget budget)
    {
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(RaisedGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true, budget: budget);
        return shape;
    }

    [Test]
    public void ABudgetOfOneAboveBuildsNoUpperStorey()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var shape = BuildBudgeted(seed, new CFLevelBudget(1, 1));
            Assert.That(shape.Levels.Keys.Where(d => d > 1), Is.Empty, $"Seed {seed}: nothing above the roofs on 1.");
        }
    }

    [Test]
    public void ABudgetOfThreeAboveRoofsOnThreeAtMost()
    {
        var reached = 0;
        for (var seed = 0; seed < 40; seed++)
        {
            var shape = BuildBudgeted(seed, new CFLevelBudget(3, 1));
            Assert.That(shape.Levels.Keys.Where(d => d > 3), Is.Empty, $"Seed {seed}: no level above 3.");
            reached = Math.Max(reached, shape.Levels.Keys.Where(d => d > 0).DefaultIfEmpty(0).Max());
        }

        Assert.That(reached, Is.EqualTo(3), "Some house has three storeys under a budget of three.");

        for (var seed = 0; seed < 40; seed++)
        {
            var shape = BuildBudgeted(seed, new CFLevelBudget(2, 1));
            Assert.That(shape.Levels.Keys.Where(d => d > 2), Is.Empty, $"Seed {seed}: a budget of two stops at depth 2.");
        }
    }

    /// <summary>The village as sites.yml has it: houses of one to four storeys, weights 0.55, 0.3, 0.15 and 0.1.</summary>
    private static CFSiteShape BuildFourWeights(int seed, CFLevelBudget budget)
    {
        var gen = RaisedGenerator();
        gen.Buildings[1].Storeys = new List<float> { 0.55f, 0.3f, 0.15f, 0.1f };
        gen.Buildings[0].Storeys = new List<float> { 0.55f, 0.3f, 0.15f, 0.1f };
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true, budget: budget);
        return shape;
    }

    [Test]
    public void ABudgetOfFourRaisesFourStoreys()
    {
        var reached = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var shape = BuildFourWeights(seed, new CFLevelBudget(4, 1));
            Assert.That(shape.Levels.Keys.Where(d => d > 4), Is.Empty, $"Seed {seed}: nothing on 5.");
            reached = Math.Max(reached, shape.Levels.Keys.Where(d => d > 0).DefaultIfEmpty(0).Max());

            // Every stair is walkable up to, and every storey's rooms are reached from where its way up arrives.
            foreach (var stair in shape.Stairs)
            {
                Assert.That(shape.Levels.ContainsKey(stair.Depth + 1), $"Seed {seed}: a level above the stair on {stair.Depth}.");
                var level = Level(shape, stair.Depth + 1);
                var arrival = stair.Tile + stair.Climb;
                var box = Footprint(level, arrival);
                var up = Reached(level, arrival);
                foreach (var room in level.Rooms.Where(r => Inside(box, r.Centre)))
                    Assert.That(up.Any(room.Contains), $"Seed {seed}: room at {room.Bounds} on depth {stair.Depth + 1} is reached.");
            }

            // A building whose storeys reach depth 3 has a stair from each storey to the next, all the way up.
            foreach (var stair in shape.Stairs.Where(s => s.Depth == 2))
            {
                var box = Footprint(Level(shape, 3), stair.Tile + stair.Climb);
                foreach (var depth in new[] { 0, 1 })
                    Assert.That(shape.Stairs.Any(s => s.Depth == depth && Inside(box, s.Tile)), $"Seed {seed}: a stair from depth {depth} in the four-storey building at {box}.");
            }
        }

        Assert.That(reached, Is.EqualTo(4), "Some building has four storeys, roofed on depth 4.");
    }

    [Test]
    public void ABudgetOfThreeNeverRollsTheFourthWeight()
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var shape = BuildFourWeights(seed, new CFLevelBudget(3, 1));
            Assert.That(shape.Levels.Keys.Where(d => d > 3), Is.Empty, $"Seed {seed}: no key above 3.");
        }
    }

    [Test]
    public void NoBudgetBelowDigsNoBasement()
    {
        var dug = false;
        for (var seed = 0; seed < 40; seed++)
        {
            var with = new CFSiteShape();
            CFHouseShaper.Shape(BasementGenerator(), BasementKinds(), NoPrefabs, seed, Vector2i.Zero, with, raise: true,
                plans: Plans(), budget: new CFLevelBudget(3, 1));
            dug |= with.Levels.Keys.Any(d => d < 0);

            var without = new CFSiteShape();
            CFHouseShaper.Shape(BasementGenerator(), BasementKinds(), NoPrefabs, seed, Vector2i.Zero, without, raise: true,
                plans: Plans(), budget: new CFLevelBudget(3, 0));
            Assert.That(without.Levels.Keys.Where(d => d < 0), Is.Empty, $"Seed {seed}: no level below the ground.");
        }

        Assert.That(dug, "With a basement budget the same generator does dig one.");
    }

    private static CFSiteShape BuildRaised(int seed)
    {
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(RaisedGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
        Hang(shape);
        return shape;
    }

    /// <summary>A balcony or a bridge hangs off a building and is not part of it: remember its tiles.</summary>
    private static void Hang(CFSiteShape shape)
    {
        foreach (var (depth, level) in shape.Levels)
        {
            var apart = new HashSet<Vector2i>();
            foreach (var (at, tiles) in shape.Balconies.Concat(shape.Bridges))
            {
                if (at == depth)
                    apart.UnionWith(tiles);
            }

            Apart.Add(level, apart);
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CFSiteShape, HashSet<Vector2i>> Apart = new();

    private static CFSiteShape Level(CFSiteShape ground, int depth)
    {
        return depth == 0 ? ground : ground.Levels[depth];
    }

    private static HashSet<Vector2i> Walls(CFSiteShape shape)
    {
        return TilesOf(shape, Wall, Frame, Window);
    }

    /// <summary>The tiles of the floor of the building on a level that holds <paramref name="tile"/>, walls included.</summary>
    private static Box2i Footprint(CFSiteShape level, Vector2i tile)
    {
        var seen = new HashSet<Vector2i> { tile };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(tile);
        Apart.TryGetValue(level, out var apart);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = at + step;
                if (level.Floor.Contains(next) && (apart == null || !apart.Contains(next)) && seen.Add(next))
                    queue.Enqueue(next);
            }
        }

        var left = seen.Min(t => t.X);
        var bottom = seen.Min(t => t.Y);
        var right = seen.Max(t => t.X);
        var top = seen.Max(t => t.Y);
        return new Box2i(left - 1, bottom - 1, right + 2, top + 2);
    }

    private static bool Inside(Box2i box, Vector2i tile)
    {
        return tile.X >= box.Left && tile.X < box.Right && tile.Y >= box.Bottom && tile.Y < box.Top;
    }

    [Test]
    public void FlatUnlessAsked([Range(0, 19)] int seed)
    {
        var plain = new CFSiteShape();
        CFHouseShaper.Shape(Generator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, plain);
        var flat = new CFSiteShape();
        CFHouseShaper.Shape(RaisedGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, flat, raise: false);

        Assert.Multiple(() =>
        {
            Assert.That(flat.Levels, Is.Empty);
            Assert.That(flat.Stairs, Is.Empty);
            Assert.That(flat.Tiles, Is.EquivalentTo(plain.Tiles));
            Assert.That(flat.Entities, Is.EqualTo(plain.Entities));
        });
    }

    /// <summary>
    /// Each main street, and each side street, ends in a gate on the village's edge, facing out of it, so the road from
    /// the landing pad can come in down a street.
    /// </summary>
    [Test]
    public void EveryMainStreetEndsInAGate([Range(0, 9)] int seed)
    {
        var gen = Generator();
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape);
        var area = shape.Extent!.Value;

        Assert.That(shape.Gates, Has.Count.GreaterThanOrEqualTo(4), $"Seed {seed}: a gate at the end of every main street.");
        Assert.Multiple(() =>
        {
            foreach (var (tile, way) in shape.Gates)
            {
                Assert.That(shape.Tiles.TryGetValue(tile, out var laid) && laid == gen.Street, Is.True,
                    $"Seed {seed}: the gate at {tile} is on a street.");
                Assert.That(area.Contains(tile, false), Is.True, $"Seed {seed}: the gate at {tile} is in the village.");
                Assert.That(area.Contains(tile + way, false), Is.False,
                    $"Seed {seed}: the gate at {tile} is on the edge, its way out ({way}) leading out of the village.");
            }

            foreach (var way in CFSiteTiles.Cardinal)
            {
                Assert.That(shape.Gates.Any(g => g.Out == way), Is.True, $"Seed {seed}: a main street ends going {way}.");
            }
        });
    }

    [Test]
    public void NoBuildingRisesAboveThreeStoreys()
    {
        var deepest = -1;
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = BuildRaised(seed);
            foreach (var stair in shape.Stairs)
            {
                Assert.That(stair.Depth, Is.InRange(0, 1), $"Seed {seed}: a stair on depth {stair.Depth}.");
                deepest = Math.Max(deepest, stair.Depth);
            }
        }

        Assert.That(deepest, Is.EqualTo(1), "Some house has three storeys.");
    }

    [Test]
    public void EveryStoreyHasAStairUpToIt([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            Assert.That(shape.Stairs, Is.Not.Empty, "Some house is raised.");
            foreach (var stair in shape.Stairs)
            {
                var lo = Level(shape, stair.Depth);
                Assert.That(shape.Levels.ContainsKey(stair.Depth + 1), $"A level above the stair at {stair.Tile}.");
                var hi = Level(shape, stair.Depth + 1);
                var arrival = stair.Tile + stair.Climb;
                Assert.That(hi.Floor.Contains(stair.Tile), Is.False, "The stair's tile is open above.");
                Assert.That(hi.Walkable.Contains(arrival), $"The arrival at {arrival} of the stair at {stair.Tile} depth {stair.Depth} climbing {stair.Climb} can be stood on.");
                Assert.That(lo.Entities.Any(e => e.Tile == stair.Tile && e.Id == Stairs
                    && Math.Abs(Angle.ShortestDistance(e.Rotation, CFHouseShaper.Turn(-stair.Climb)).Degrees) < 1),
                    $"The stair at {stair.Tile} is set facing up.");

                // Exactly one stair of this depth in the building above.
                var box = Footprint(hi, arrival);
                Assert.That(shape.Stairs.Count(s => s.Depth == stair.Depth && Inside(box, s.Tile)), Is.EqualTo(1),
                    $"One stair from depth {stair.Depth} in the building at {box}.");
            }

            foreach (var depth in shape.Levels.Keys)
            {
                // A level with only roofs on it is reached by walking up a roof, not by a stair.
                if (Roofs(shape.Levels[depth]).Count > 0 && shape.Levels[depth].Floor.All(t => shape.Levels[depth].Tiles.GetValueOrDefault(t).Id == RoofFloor))
                    continue;

                Assert.That(shape.Stairs.Any(s => s.Depth == depth - 1), $"Level {depth} is reached by a stair.");
            }
        });
    }

    /// <summary>
    /// Nothing stands in the ring round a stair on its own storey, nor round the hole and the arrival above it.
    /// </summary>
    [Test]
    public void NothingStandsBesideTheStairHole([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var arrival = stair.Tile + stair.Climb;
                for (var depth = stair.Depth; depth <= stair.Depth + 1; depth++)
                {
                    var level = Level(shape, depth);
                    var walls = Walls(level);
                    var centres = depth == stair.Depth ? new[] { stair.Tile } : stair.Opening.Append(arrival).ToArray();
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            foreach (var centre in centres)
                            {
                                var tile = centre + new Vector2i(dx, dy);
                                if (tile == stair.Tile && depth == stair.Depth)
                                    continue;

                                // The stair's own opening is open: nothing is on it, there being nothing to stand on.
                                Assert.That(level.Occupied.Contains(tile) && !walls.Contains(tile), Is.False,
                                    $"Nothing at {tile} on level {depth}, beside the stair at {stair.Tile}.");
                            }
                        }
                    }
                }
            }
        });
    }

    /// <summary>The tile and the eight about it.</summary>
    private static IEnumerable<Vector2i> Around(Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                yield return tile + new Vector2i(x, y);
            }
        }
    }

    /// <summary>Every tile a room of the level covers.</summary>
    private static HashSet<Vector2i> RoomTiles(CFSiteShape level)
    {
        var tiles = new HashSet<Vector2i>();
        foreach (var room in level.Rooms)
        {
            for (var x = room.Bounds.Left; x < room.Bounds.Right; x++)
            {
                for (var y = room.Bounds.Bottom; y < room.Bounds.Top; y++)
                {
                    tiles.Add(new Vector2i(x, y));
                }
            }
        }

        return tiles;
    }

    /// <summary>
    /// Every stair stands in a ring of plain empty floor on its own storey: room floor, walkable, with nothing on it, and
    /// no doorway, gap or door among the eight tiles round it.
    /// </summary>
    [Test]
    public void EveryStairHasARingOfFloor([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var level = Level(shape, stair.Depth);
                var rooms = RoomTiles(level);
                foreach (var near in Around(stair.Tile))
                {
                    if (near == stair.Tile)
                        continue;

                    var what = $"Seed {seed}: {near} beside the stair at {stair.Tile} on depth {stair.Depth}";
                    Assert.That(level.Floor.Contains(near) && level.Walkable.Contains(near), $"{what} is walkable floor.");
                    Assert.That(level.Occupied.Contains(near), Is.False, $"{what} is not occupied.");
                    Assert.That(rooms.Contains(near), $"{what} is in a room, not a doorway or gap.");
                    Assert.That(level.Entities.Where(e => e.Tile == near).Select(e => e.Id), Is.Empty, $"{what} has nothing on it.");
                }
            }
        });
    }

    [Test]
    public void TheLowEndOfEveryStairFacesOpenFloor([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var level = Level(shape, stair.Depth);
                var low = stair.Tile - stair.Climb;
                Assert.That(level.Floor.Contains(low) && level.Walkable.Contains(low) && !level.Occupied.Contains(low),
                    $"Seed {seed}: the low end {low} of the stair at {stair.Tile} on depth {stair.Depth} is open floor.");
            }
        });
    }

    /// <summary>
    /// The opening over every stair is two tiles, the stair's and the one before its foot, laid along the way it climbs,
    /// and the ten tiles round them are clear floor, the arrival among them:
    /// <code>
    /// ####
    /// #>>#
    /// ####
    /// </code>
    /// turned to the stair's way.
    /// </summary>
    [Test]
    public void TheOpeningAboveEveryStairIsTwoTilesRingedWithFloor([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                CheckOpening(Level(shape, stair.Depth + 1), stair, $"Seed {seed}");
            }
        });
    }

    /// <summary>Over enough seeds, stairs climb all four ways, and each way's opening is the two tiles behind its arrival.</summary>
    [Test]
    public void StairOpeningsFollowEveryWayAStairClimbs()
    {
        var ways = new HashSet<Vector2i>();
        for (var seed = 0; seed < 40 && ways.Count < 4; seed++)
        {
            var shape = BuildRaised(seed);
            foreach (var stair in shape.Stairs)
            {
                ways.Add(stair.Climb);
                CheckOpening(Level(shape, stair.Depth + 1), stair, $"Seed {seed}");
            }
        }

        Assert.That(ways, Is.EquivalentTo(CFSiteTiles.Cardinal), "Stairs climb north, south, east and west.");
    }

    /// <summary>
    /// Every stair the shaper places has a rail round its opening, on the level above, on the stair's tile and turned as
    /// the stair is, so its open end faces the arrival. A drawn stair's one-tile opening gets none.
    /// </summary>
    [Test]
    public void EveryPlacedStairHasARailTurnedWithIt([Range(0, 9)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var rails = Level(shape, stair.Depth + 1).Entities
                    .Where(e => e.Tile == stair.Tile && e.Id == new EntProtoId("CFStairOutline"))
                    .ToList();

                if (stair.Drawn)
                {
                    Assert.That(rails, Is.Empty, $"Seed {seed}: the drawn stair at {stair.Tile} has no rail.");
                    continue;
                }

                Assert.That(rails, Has.Count.EqualTo(1), $"Seed {seed}: the stair at {stair.Tile} has one rail above it.");
                if (rails.Count == 1)
                {
                    Assert.That(rails[0].Rotation, Is.EqualTo(CFHouseShaper.Turn(-stair.Climb)),
                        $"Seed {seed}: the rail at {stair.Tile} is turned as its stair, climbing {stair.Climb}.");
                }
            }
        });
    }

    [Test]
    public void TheOpeningLiesAlongTheClimb()
    {
        Assert.Multiple(() =>
        {
            var tile = new Vector2i(5, 5);
            foreach (var (climb, back) in new[]
                     {
                         (new Vector2i(0, 1), new Vector2i(5, 4)),
                         (new Vector2i(0, -1), new Vector2i(5, 6)),
                         (new Vector2i(1, 0), new Vector2i(4, 5)),
                         (new Vector2i(-1, 0), new Vector2i(6, 5)),
                     })
            {
                var stair = new CFHouseStair(tile, climb, 0);
                Assert.That(stair.Opening, Is.EquivalentTo(new[] { tile, back }), $"Climbing {climb}, the opening runs back from the arrival.");
                Assert.That(stair.Opening, Does.Not.Contain(tile + climb), $"Climbing {climb}, the arrival is never open.");
                Assert.That(new CFHouseStair(tile, climb, 0, Drawn: true).Opening, Is.EqualTo(new[] { tile }),
                    "A drawn stair's opening is what its plan drew.");
            }
        });
    }

    /// <summary>
    /// The stair's opening is open above, its arrival is floor, and the block round the opening is clear floor of the
    /// building: never a wall, a doorway or anything placed.
    /// </summary>
    private static void CheckOpening(CFSiteShape above, CFHouseStair stair, string what)
    {
        var opening = stair.Opening;
        Assert.That(opening, Has.Length.EqualTo(stair.Drawn ? 1 : 2),
            $"{what}: the stair at {stair.Tile} has a two-tile opening, or the one its plan drew.");
        foreach (var open in opening)
        {
            Assert.That(above.Floor.Contains(open) || above.Tiles.ContainsKey(open), Is.False,
                $"{what}: {open} over the stair at {stair.Tile} climbing {stair.Climb} is open.");
        }

        Assert.That(above.Walkable.Contains(stair.Tile + stair.Climb), $"{what}: the arrival of the stair at {stair.Tile} is floor.");
        foreach (var near in opening.SelectMany(Around).Distinct().Where(t => !opening.Contains(t)))
        {
            Assert.That(above.Floor.Contains(near) && !above.Occupied.Contains(near),
                $"{what}: {near} round the opening over the stair at {stair.Tile} climbing {stair.Climb} on depth {stair.Depth + 1} is clear floor.");
        }
    }

    [Test]
    public void NoChairWithoutATable([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        var levels = new List<CFSiteShape> { shape };
        levels.AddRange(shape.Levels.Values);
        var chairs = 0;
        Assert.Multiple(() =>
        {
            foreach (var level in levels)
            {
                var tables = TilesOf(level, Table);
                foreach (var chair in TilesOf(level, Chair))
                {
                    chairs++;
                    Assert.That(CFSiteTiles.Cardinal.Any(step => tables.Contains(chair + step)),
                        $"Seed {seed}: the chair at {chair} has its table beside it.");
                }
            }
        });
        Assert.That(chairs, Is.GreaterThan(0), "Some room has chairs.");
    }

    /// <summary>
    /// The tile just inside a doorway cut for a balcony or a bridge is left empty when the rooms are furnished, rather
    /// than cleared after; and nothing a room kind set out was taken away afterwards to make room for a stair or a
    /// doorway: on every level every chair still has the table it was set beside. The shaper before the three passes
    /// (e5d0538ad5) furnished first and then cleared round each stair, which left seed 13 a chair with no table.
    /// </summary>
    [Test]
    public void NothingWasDeletedToMakeRoom([Range(0, 59)] int seed)
    {
        var shape = BuildRaised(seed);
        var boxes = Buildings(shape);
        var levels = new List<CFSiteShape> { shape };
        levels.AddRange(shape.Levels.Values);
        Assert.Multiple(() =>
        {
            foreach (var level in levels)
            {
                var tables = TilesOf(level, Table);
                foreach (var chair in TilesOf(level, Chair))
                {
                    Assert.That(CFSiteTiles.Cardinal.Any(step => tables.Contains(chair + step)),
                        $"Seed {seed}: the chair at {chair} still has its table beside it.");
                }
            }

            foreach (var (depth, tiles) in shape.Balconies.Concat(shape.Bridges))
            {
                var level = shape.Levels[depth];
                var own = tiles.ToHashSet();
                foreach (var tile in tiles)
                {
                    foreach (var step in CFSiteTiles.Cardinal)
                    {
                        var doorway = tile + step;
                        if (own.Contains(doorway) || !IsDoorway(level, boxes, doorway))
                            continue;

                        var inside = doorway + step;
                        Assert.That(level.Walkable.Contains(inside),
                            $"Seed {seed}: {inside} inside the doorway at {doorway} ({level.Tiles.GetValueOrDefault(doorway).Id}) on depth {depth} is walkable.");
                        Assert.That(level.Entities.Where(e => e.Tile == inside).Select(e => e.Id), Is.Empty,
                            $"Seed {seed}: {inside} inside the doorway at {doorway} on depth {depth} is empty.");
                    }
                }
            }
        });
    }

    /// <summary>
    /// The footprint of every building on a level, with exclusive right and top, from the level's rooms. The rooms of one
    /// building lie a single inner wall apart, and the rooms of two buildings at least two walls apart, as each footprint
    /// has its own wall ring, so two touching buildings never merge. The footprint is the group's rooms grown by the ring.
    /// </summary>
    private static List<Box2i> RoomFootprints(CFSiteShape level)
    {
        var bounds = level.Rooms.Select(r => r.Bounds).ToList();
        var group = Enumerable.Range(0, bounds.Count).ToArray();
        int Find(int i) => group[i] == i ? i : group[i] = Find(group[i]);
        for (var i = 0; i < bounds.Count; i++)
        {
            for (var j = i + 1; j < bounds.Count; j++)
            {
                var a = bounds[i];
                var b = bounds[j];
                var dx = Math.Max(0, Math.Max(b.Left - a.Right, a.Left - b.Right));
                var dy = Math.Max(0, Math.Max(b.Bottom - a.Top, a.Bottom - b.Top));
                if (Math.Max(dx, dy) <= 1)
                    group[Find(i)] = Find(j);
            }
        }

        var boxes = new List<Box2i>();
        foreach (var members in Enumerable.Range(0, bounds.Count).GroupBy(Find))
        {
            boxes.Add(new Box2i(
                members.Min(i => bounds[i].Left) - 1,
                members.Min(i => bounds[i].Bottom) - 1,
                members.Max(i => bounds[i].Right) + 1,
                members.Max(i => bounds[i].Top) + 1));
        }

        return boxes;
    }

    /// <summary>Whether a tile is on the wall ring of a footprint with exclusive right and top.</summary>
    private static bool OnRing(Box2i box, Vector2i tile)
    {
        return Inside(box, tile)
            && (tile.X == box.Left || tile.X == box.Right - 1 || tile.Y == box.Bottom || tile.Y == box.Top - 1);
    }

    /// <summary>A building on the ground: its floor tiles, walls included, how many storeys it has, and its fallen walls.</summary>
    private sealed record GroundBuilding(HashSet<Vector2i> Tiles, int Storeys, HashSet<Vector2i> Gaps);

    /// <summary>
    /// Every building of the village, found from its ground rooms. The rooms of one building lie a single inner wall
    /// apart, and the rooms of two buildings at least two walls apart, as each footprint has its own wall ring, so
    /// rooms are grouped by that and two touching buildings never merge. The footprint is the group's rooms grown by
    /// its wall ring. Its storeys are the ground and each level above that has floor other than roof over it, and a gap
    /// is a tile of the footprint in no room and with no wall, window or door on it.
    /// </summary>
    private static List<GroundBuilding> GroundBuildings(CFSiteShape shape)
    {
        var rooms = RoomTiles(shape);
        var built = shape.Entities.Where(e => e.Id == Wall || e.Id == Frame || e.Id == Window || e.Id == Door)
            .Select(e => e.Tile).ToHashSet();

        var footprints = new List<HashSet<Vector2i>>();
        foreach (var box in RoomFootprints(shape))
        {
            var tiles = new HashSet<Vector2i>();
            for (var x = box.Left; x < box.Right; x++)
            {
                for (var y = box.Bottom; y < box.Top; y++)
                {
                    tiles.Add(new Vector2i(x, y));
                }
            }

            footprints.Add(tiles);
        }

        var result = new List<GroundBuilding>();
        foreach (var tiles in footprints)
        {
            var storeys = 1;
            foreach (var level in shape.Levels.Values)
            {
                if (level.Tiles.Any(t => tiles.Contains(t.Key) && t.Value != RoofFloor))
                    storeys++;
            }

            var gaps = tiles.Where(t => !rooms.Contains(t) && !built.Contains(t)).ToHashSet();
            result.Add(new GroundBuilding(tiles, storeys, gaps));
        }

        return result;
    }

    /// <summary>
    /// Every building, one storey or three, has the pitched roof on the level above its top storey, over at least half
    /// its footprint. A roof tile is lost at <c>RoofHoleChance</c> (0.12) away from a fallen wall and at 0.6 within a
    /// tile of one; with this village's <c>GapChance</c> of 0.1 a footprint keeps about four fifths of its roof, and
    /// even a house whose every straight wall tile fell would keep over a third, so half is never broken by chance
    /// over these seeds while a roof laid over only a corner, or none, fails.
    /// </summary>
    [Test]
    public void EveryBuildingHasAPitchedRoofAbove([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        var buildings = GroundBuildings(shape);
        Assert.Multiple(() =>
        {
            Assert.That(buildings.Any(b => b.Storeys == 1), "Some building has one storey.");
            foreach (var building in buildings)
            {
                var box = CFSiteTiles.Bounds(building.Tiles);
                var roofed = shape.Levels.TryGetValue(building.Storeys, out var roof)
                    ? building.Tiles.Count(t => roof.Tiles.GetValueOrDefault(t).Id == RoofFloor)
                    : 0;
                Assert.That(roofed * 2, Is.GreaterThanOrEqualTo(building.Tiles.Count),
                    $"The building at {box.Min}..{box.Max} of {building.Storeys} storeys has a pitched roof over half of it ({roofed}/{building.Tiles.Count}).");
            }
        });
    }

    /// <summary>Two buildings whose footprints touch are found as two, each with its own footprint.</summary>
    [Test]
    public void TouchingBuildingsAreFoundApart()
    {
        var shape = new CFSiteShape();
        // Two 5 by 5 footprints side by side, walls touching: rooms (1..4, 1..4) and (6..9, 1..4), exclusive.
        shape.Rooms.Add(new CFSiteRoom(new Box2i(1, 1, 4, 4)));
        shape.Rooms.Add(new CFSiteRoom(new Box2i(6, 1, 9, 4)));
        var found = GroundBuildings(shape);
        Assert.That(found, Has.Count.EqualTo(2));
        Assert.That(found.Select(b => b.Tiles.Count), Is.All.EqualTo(25));
        Assert.That(found[0].Tiles.Overlaps(found[1].Tiles), Is.False);
    }

    /// <summary>A building with a pitched roof has no flat roof on its ground tiles as well.</summary>
    [Test]
    public void NoFlatRoofUnderAPitchedOne([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        var flat = TilesOf(shape, Roof);
        Assert.Multiple(() =>
        {
            foreach (var building in GroundBuildings(shape))
            {
                var pitched = shape.Levels.Values.Any(level => building.Tiles.Any(t => level.Tiles.GetValueOrDefault(t).Id == RoofFloor));
                if (!pitched)
                    continue;

                var box = CFSiteTiles.Bounds(building.Tiles);
                Assert.That(building.Tiles.Overlaps(flat), Is.False, $"No flat roof under the pitched one at {box.Min}..{box.Max}.");
            }
        });
    }

    /// <summary>
    /// The pitched roof of a building of one storey has fallen in mostly where its wall is down, as the flat roof did,
    /// measured on each such building that has a fallen wall.
    /// </summary>
    [Test]
    public void AOneStoreyRoofFallsInByAFallenWall()
    {
        var gen = RaisedGenerator();
        gen.MissingDoorChance = 0f;
        gen.GapChance = 0.2f;

        var measured = 0;
        int nearTiles = 0, nearMissing = 0, farTiles = 0, farMissing = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = new CFSiteShape();
            CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
            foreach (var building in GroundBuildings(shape))
            {
                if (building.Storeys != 1 || building.Gaps.Count == 0)
                    continue;

                measured++;
                var roof = shape.Levels[1];
                foreach (var tile in building.Tiles)
                {
                    var missing = roof.Tiles.GetValueOrDefault(tile).Id != RoofFloor;
                    if (Around(tile).Any(building.Gaps.Contains))
                    {
                        nearTiles++;
                        if (missing)
                            nearMissing++;
                    }
                    else
                    {
                        farTiles++;
                        if (missing)
                            farMissing++;
                    }
                }
            }
        }

        Assert.That(measured, Is.GreaterThan(0), "Some building of one storey has a fallen wall.");
        Assert.That((double) nearMissing / nearTiles, Is.GreaterThan((double) farMissing / farTiles + 0.2),
            $"The roof is missing more by a fallen wall ({nearMissing}/{nearTiles}) than elsewhere ({farMissing}/{farTiles}).");
    }

    [Test]
    public void RaisedBuildingsLoseTheirGroundRoof([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        var roofs = TilesOf(shape, Roof);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs.Where(s => s.Depth == 0))
            {
                var box = Footprint(shape.Levels[1], stair.Tile + stair.Climb);
                Assert.That(roofs.Any(r => Inside(box, r)), Is.False, $"No roof on the raised building at {box}.");
            }
        });
    }

    [Test]
    public void UpperRoomsAreWalledWithDoors([Range(0, 19)] int seed)
    {
        var shape = BuildRaised(seed);
        Assert.Multiple(() =>
        {
            var boxes = new Dictionary<int, List<Box2i>>();
            foreach (var stair in shape.Stairs)
            {
                var depth = stair.Depth + 1;
                var level = shape.Levels[depth];
                var arrival = stair.Tile + stair.Climb;
                var box = Footprint(level, arrival);
                if (!boxes.TryGetValue(depth, out var list))
                    boxes[depth] = list = new List<Box2i>();
                list.Add(box);

                var open = new HashSet<Vector2i>(level.Walkable);
                open.UnionWith(level.Crossable);
                var reached = new HashSet<Vector2i> { arrival };
                var queue = new Queue<Vector2i>();
                queue.Enqueue(arrival);
                while (queue.Count > 0)
                {
                    var at = queue.Dequeue();
                    foreach (var step in CFSiteTiles.Cardinal)
                    {
                        if (open.Contains(at + step) && reached.Add(at + step))
                            queue.Enqueue(at + step);
                    }
                }

                foreach (var room in level.Rooms.Where(r => Inside(box, r.Centre)))
                {
                    Assert.That(reached.Any(room.Contains), $"The room at {room.Bounds} on level {depth} can be walked to.");
                }
            }

            foreach (var (depth, list) in boxes)
            {
                foreach (var room in shape.Levels[depth].Rooms)
                {
                    Assert.That(list.Any(b => Inside(b, room.Centre)), $"The room at {room.Bounds} is in a raised building.");
                }
            }
        });
    }

    private static CFSiteShape BuildRuined(int seed)
    {
        var gen = RaisedGenerator();
        gen.FloorHoleChance = 0.3f;
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
        Hang(shape);
        return shape;
    }

    private static HashSet<Vector2i> Reached(CFSiteShape level, Vector2i from)
    {
        var open = new HashSet<Vector2i>(level.Walkable);
        open.UnionWith(level.Crossable);
        var reached = new HashSet<Vector2i> { from };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                if (open.Contains(at + step) && reached.Add(at + step))
                    queue.Enqueue(at + step);
            }
        }

        return reached;
    }

    [Test]
    public void UpperFloorsHaveHoles()
    {
        var holes = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = BuildRuined(seed);
            foreach (var stair in shape.Stairs)
            {
                var level = Level(shape, stair.Depth + 1);
                var arrival = stair.Tile + stair.Climb;
                var box = Footprint(level, arrival);
                var walls = Walls(level);
                var stairHoles = shape.Stairs.Where(s => s.Depth == stair.Depth).SelectMany(s => s.Opening).ToHashSet();
                for (var x = box.Left; x < box.Right; x++)
                {
                    for (var y = box.Bottom; y < box.Top; y++)
                    {
                        var tile = new Vector2i(x, y);
                        if (!level.Floor.Contains(tile) && !walls.Contains(tile) && !stairHoles.Contains(tile))
                            holes++;
                    }
                }
            }
        }

        Assert.That(holes, Is.GreaterThan(0), "Some upper floor has a hole in it.");
    }

    [Test]
    public void HolesNeverCutARoomOff([Range(0, 19)] int seed)
    {
        var shape = BuildRuined(seed);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var depth = stair.Depth + 1;
                var level = shape.Levels[depth];
                var arrival = stair.Tile + stair.Climb;
                var box = Footprint(level, arrival);
                var reached = Reached(level, arrival);

                foreach (var room in level.Rooms.Where(r => Inside(box, r.Centre)))
                {
                    Assert.That(reached.Any(room.Contains), $"The room at {room.Bounds} on level {depth} can be walked to.");
                }

                foreach (var next in shape.Stairs.Where(s => s.Depth == depth && Inside(box, s.Tile)))
                {
                    Assert.That(CFSiteTiles.Cardinal.Any(step => reached.Contains(next.Tile + step)),
                        $"The stair at {next.Tile} on level {depth} can be walked up to.");
                }
            }
        });
    }

    [Test]
    public void NoHoleUnderFurnitureOrByTheStairs([Range(0, 19)] int seed)
    {
        var shape = BuildRuined(seed);
        Assert.Multiple(() =>
        {
            foreach (var (depth, level) in shape.Levels)
            {
                var walls = Walls(level);
                // A stair rail stands over the opening it rails, by design.
                foreach (var entity in level.Entities.Where(e => !walls.Contains(e.Tile) && e.Id != new EntProtoId("CFStairOutline")))
                {
                    Assert.That(level.Floor.Contains(entity.Tile), $"{entity.Id} at {entity.Tile} on level {depth} stands on floor.");
                }
            }

            foreach (var stair in shape.Stairs)
            {
                var arrival = stair.Tile + stair.Climb;
                for (var depth = Math.Max(1, stair.Depth); depth <= stair.Depth + 1; depth++)
                {
                    var level = Level(shape, depth);
                    var walls = Walls(level);
                    var box = Footprint(level, depth == stair.Depth + 1 ? arrival : stair.Tile);
                    var holes = shape.Stairs.Where(s => s.Depth == depth - 1).SelectMany(s => s.Opening).ToHashSet();
                    foreach (var centre in new[] { stair.Tile, arrival })
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            for (var dy = -1; dy <= 1; dy++)
                            {
                                var tile = centre + new Vector2i(dx, dy);
                                if (!Inside(box, tile) || walls.Contains(tile) || holes.Contains(tile))
                                    continue;

                                Assert.That(level.Floor.Contains(tile), $"No hole at {tile} on level {depth}, beside the stair at {stair.Tile}.");
                            }
                        }
                    }
                }
            }
        });
    }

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

    /// <summary>The roofs on a level, each as the box of its connected roof floor.</summary>
    private static List<Box2i> Roofs(CFSiteShape level)
    {
        var tiles = level.Tiles.Where(t => t.Value == RoofFloor).Select(t => t.Key).ToHashSet();
        var seen = new HashSet<Vector2i>();
        var boxes = new List<Box2i>();
        foreach (var start in tiles)
        {
            if (!seen.Add(start))
                continue;

            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            var left = start.X;
            var right = start.X;
            var bottom = start.Y;
            var top = start.Y;
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                left = Math.Min(left, at.X);
                right = Math.Max(right, at.X);
                bottom = Math.Min(bottom, at.Y);
                top = Math.Max(top, at.Y);
                foreach (var step in CFSiteTiles.Cardinal)
                {
                    if (tiles.Contains(at + step) && seen.Add(at + step))
                        queue.Enqueue(at + step);
                }
            }

            boxes.Add(new Box2i(left, bottom, right + 1, top + 1));
        }

        return boxes;
    }

    /// <summary>
    /// A raised village whose roofs fall in with this chance. With none, no wall falls either: a roof of one storey falls in
    /// by a fallen wall whatever the chance.
    /// </summary>
    private static CFSiteShape BuildRoofed(int seed, float chance)
    {
        var gen = RaisedGenerator();
        gen.RoofHoleChance = chance;
        if (chance == 0f)
            gen.GapChance = 0f;
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
        return shape;
    }

    private static bool Faces(CFSiteShape level, Vector2i tile, EntProtoId id, Vector2i climb)
    {
        return level.Entities.Any(e => e.Tile == tile && e.Id == id
            && Math.Abs(Angle.ShortestDistance(e.Rotation, CFHouseShaper.Turn(-climb)).Degrees) < 1);
    }

    [Test]
    public void RaisedBuildingsHaveAPitchedRoofAbove([Range(0, 19)] int seed)
    {
        var shape = BuildRoofed(seed, 0f);
        var roofs = 0;
        Assert.Multiple(() =>
        {
            foreach (var (depth, level) in shape.Levels)
            {
                foreach (var box in Roofs(level))
                {
                    roofs++;
                    var storey = depth == 1 ? shape : shape.Levels[depth - 1];
                    Assert.That(storey.Floor.Any(t => Inside(box, t)), $"Roof at {box} on depth {depth} has a storey under it.");
                    Assert.That(shape.Levels.TryGetValue(depth + 1, out var over) && over.Floor.Any(t => Inside(box, t)), Is.False,
                        $"Nothing above the roof at {box}.");

                    for (var x = box.Left; x < box.Right; x++)
                    {
                        for (var y = box.Bottom; y < box.Top; y++)
                        {
                            var tile = new Vector2i(x, y);
                            var edgeX = x == box.Left || x == box.Right - 1;
                            var edgeY = y == box.Bottom || y == box.Top - 1;
                            var ramp = level.Entities.Where(e => e.Tile == tile).Select(e => e.Id).ToList();
                            if (edgeX && edgeY)
                                Assert.That(ramp, Is.EqualTo(new List<EntProtoId> { RampCorner }), $"Corner {tile}.");
                            else if (edgeX || edgeY)
                                Assert.That(ramp, Is.EqualTo(new List<EntProtoId> { Ramp }), $"Edge {tile}.");
                            else
                                Assert.That(ramp, Is.Empty, $"Ridge {tile}.");

                            Assert.That(level.Walkable.Contains(tile), Is.EqualTo(!edgeX && !edgeY), $"Walkable {tile}.");
                            Assert.That(level.Occupied.Contains(tile), Is.EqualTo(edgeX || edgeY), $"Occupied {tile}.");
                        }
                    }
                }
            }
        });
        Assert.That(roofs, Is.GreaterThan(0), "Some house is roofed.");
    }

    [Test]
    public void RampsSlopeDownOutward([Range(0, 9)] int seed)
    {
        var shape = BuildRoofed(seed, 0f);
        var north = new Vector2i(0, 1);
        var south = new Vector2i(0, -1);
        var east = new Vector2i(1, 0);
        var west = new Vector2i(-1, 0);
        Assert.Multiple(() =>
        {
            foreach (var level in shape.Levels.Values)
            {
                foreach (var box in Roofs(level))
                {
                    var midX = (box.Left + box.Right) / 2;
                    var midY = (box.Bottom + box.Top) / 2;
                    Assert.That(Faces(level, new Vector2i(midX, box.Bottom), Ramp, north), $"South edge of {box} climbs north.");
                    Assert.That(Faces(level, new Vector2i(midX, box.Top - 1), Ramp, south), $"North edge of {box} climbs south.");
                    Assert.That(Faces(level, new Vector2i(box.Left, midY), Ramp, east), $"West edge of {box} climbs east.");
                    Assert.That(Faces(level, new Vector2i(box.Right - 1, midY), Ramp, west), $"East edge of {box} climbs west.");
                }
            }
        });
    }

    /// <summary>A corner stair's high point is its north-east at rotation 0, so each corner ramp must turn it to the ridge.</summary>
    [Test]
    public void CornerRampsHaveTheirHighPointOnTheRidge([Range(0, 9)] int seed)
    {
        var shape = BuildRoofed(seed, 0f);
        var checkedCorners = 0;
        Assert.Multiple(() =>
        {
            foreach (var level in shape.Levels.Values)
            {
                foreach (var box in Roofs(level))
                {
                    var corners = new[]
                    {
                        (new Vector2i(box.Left, box.Bottom), new Vector2i(1, 1)),
                        (new Vector2i(box.Right - 1, box.Bottom), new Vector2i(-1, 1)),
                        (new Vector2i(box.Left, box.Top - 1), new Vector2i(1, -1)),
                        (new Vector2i(box.Right - 1, box.Top - 1), new Vector2i(-1, -1)),
                    };
                    foreach (var (tile, inward) in corners)
                    {
                        var ramp = level.Entities.Single(e => e.Tile == tile);
                        var turns = (int) Math.Round(ramp.Rotation.Degrees / 90.0) % 4;
                        turns = (turns + 4) % 4;
                        Assert.That(CFCliffRim.Turn(new Vector2i(1, 1), turns), Is.EqualTo(inward), $"Corner {tile} high point.");
                        checkedCorners++;
                    }
                }
            }
        });
        Assert.That(checkedCorners, Is.GreaterThan(0));
    }

    [Test]
    public void MaxDepthIsFour([Range(0, 19)] int seed)
    {
        var shape = BuildRoofed(seed, 0.12f);
        Assert.That(shape.Levels.Keys, Is.All.InRange(1, 4));
    }

    [Test]
    public void NoRoofOverAMissingCeiling([Range(0, 19)] int seed)
    {
        var shape = BuildRoofed(seed, 0.5f);
        Assert.Multiple(() =>
        {
            foreach (var level in shape.Levels.Values)
            {
                foreach (var e in level.Entities.Where(e => e.Id == Ramp || e.Id == RampCorner))
                {
                    Assert.That(level.Tiles.GetValueOrDefault(e.Tile).Id, Is.EqualTo(RoofFloor), $"A ramp at {e.Tile} stands on roof floor.");
                }
            }
        });
    }

    /// <summary>The inclusive boxes of every building, from its connected walls on the ground and on each upper level.</summary>
    private static List<Box2i> Buildings(CFSiteShape ground)
    {
        var boxes = new List<Box2i>();
        var levels = new List<CFSiteShape> { ground };
        levels.AddRange(ground.Levels.Values);
        foreach (var level in levels)
        {
            var left = Walls(level);
            while (left.Count > 0)
            {
                var start = left.First();
                var seen = new HashSet<Vector2i> { start };
                var queue = new Queue<Vector2i>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var at = queue.Dequeue();
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            var next = at + new Vector2i(dx, dy);
                            if (left.Contains(next) && seen.Add(next))
                                queue.Enqueue(next);
                        }
                    }
                }

                left.ExceptWith(seen);
                boxes.Add(new Box2i(seen.Min(t => t.X), seen.Min(t => t.Y), seen.Max(t => t.X), seen.Max(t => t.Y)));
            }
        }

        return boxes;
    }

    private static bool InBox(Box2i box, Vector2i tile)
    {
        return tile.X >= box.Left && tile.X <= box.Right && tile.Y >= box.Bottom && tile.Y <= box.Top;
    }

    private static bool OnEdge(Box2i box, Vector2i tile)
    {
        return InBox(box, tile) && (tile.X == box.Left || tile.X == box.Right || tile.Y == box.Bottom || tile.Y == box.Top);
    }

    /// <summary>
    /// A doorway in the outer wall of a building on a level: floor on the box's edge with no wall on it. The boxes come
    /// from every level, so a pitched roof's tile over a lower building's edge is not one.
    /// </summary>
    private static bool IsDoorway(CFSiteShape level, List<Box2i> boxes, Vector2i tile)
    {
        return level.Floor.Contains(tile)
            && level.Tiles.GetValueOrDefault(tile).Id != RoofFloor
            && boxes.Any(b => OnEdge(b, tile))
            && !level.Entities.Any(e => e.Tile == tile && (e.Id == Wall || e.Id == Frame || e.Id == Window));
    }

    [Test]
    public void BalconiesHangOverTheStreet()
    {
        var any = false;
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = BuildRaised(seed);
            var boxes = Buildings(shape);
            foreach (var (depth, tiles) in shape.Balconies)
            {
                any = true;
                var level = shape.Levels[depth];
                var touches = false;
                foreach (var tile in tiles)
                {
                    Assert.That(boxes.Any(b => InBox(b, tile)), Is.False, $"Seed {seed}: balcony tile {tile} is in a building.");
                    Assert.That(shape.Floor.Contains(tile) || shape.GroundTiles.Contains(tile), Is.True,
                        $"Seed {seed}: balcony tile {tile} is not over ground.");
                    Assert.That(level.Floor.Contains(tile), Is.True, $"Seed {seed}: balcony tile {tile} has no floor.");
                    foreach (var step in CFSiteTiles.Cardinal)
                    {
                        if (!tiles.Contains(tile + step) && IsDoorway(level, boxes, tile + step))
                            touches = true;
                    }
                }

                Assert.That(touches, Is.True, $"Seed {seed}: a balcony on depth {depth} has no doorway.");
            }
        }

        Assert.That(any, Is.True, "Some village has a balcony.");
    }

    [Test]
    public void BridgesAreStraightAndJoinTwoStoreys()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = BuildRaised(seed);
            var boxes = Buildings(shape);
            foreach (var (depth, tiles) in shape.Bridges)
            {
                var level = shape.Levels[depth];
                var step = tiles[1] - tiles[0];
                Assert.That(Math.Abs(step.X) + Math.Abs(step.Y), Is.EqualTo(1), $"Seed {seed}: a bridge is not in a line.");
                for (var i = 1; i < tiles.Count; i++)
                {
                    Assert.That(tiles[i] - tiles[i - 1], Is.EqualTo(step), $"Seed {seed}: a bridge bends.");
                }

                var balconies = shape.Balconies.Where(b => b.Depth == depth).SelectMany(b => b.Tiles).ToHashSet();
                var before = tiles[0] - step;
                var after = tiles[^1] + step;
                var ends = new[] { before, after };
                var homes = new List<int>();
                foreach (var end in ends)
                {
                    Assert.That(IsDoorway(level, boxes, end) || balconies.Contains(end), Is.True,
                        $"Seed {seed}: a bridge end at {end} is not a doorway.");
                    var home = boxes.FindIndex(b => OnEdge(b, end) || OnEdge(b, end + step) || OnEdge(b, end - step));
                    homes.Add(home);
                }

                Assert.That(homes[0], Is.Not.EqualTo(homes[1]), $"Seed {seed}: a bridge joins a building to itself.");
            }
        }
    }

    [Test]
    public void SomeBridgeEndsOnABalcony()
    {
        var found = false;
        for (var seed = 0; seed < 60 && !found; seed++)
        {
            var shape = BuildRaised(seed);
            foreach (var (depth, tiles) in shape.Bridges)
            {
                var balconies = shape.Balconies.Where(b => b.Depth == depth).SelectMany(b => b.Tiles).ToHashSet();
                var step = tiles[1] - tiles[0];
                if (balconies.Contains(tiles[^1] + step) || balconies.Contains(tiles[0] - step))
                    found = true;
            }
        }

        Assert.That(found, Is.True, "Some bridge ends on a balcony.");
    }

    /// <summary>
    /// A bridge that ends on a balcony never ends on one of the building it starts from. The balcony's building is the one
    /// whose footprint holds the balcony's doorway, the wall tile beside it that is now open; the bridge's is the one
    /// whose footprint holds the doorway at its other end.
    /// </summary>
    [Test]
    public void ABridgeNeverEndsOnItsOwnBuildingsBalcony()
    {
        var checkedAny = false;
        for (var seed = 0; seed < 60; seed++)
        {
            var shape = BuildRaised(seed);
            foreach (var (depth, tiles) in shape.Bridges)
            {
                var level = shape.Levels[depth];
                var boxes = RoomFootprints(level);
                var walls = Walls(level);
                var step = tiles[1] - tiles[0];
                foreach (var (landing, start) in new[] { (tiles[^1] + step, tiles[0] - step), (tiles[0] - step, tiles[^1] + step) })
                {
                    var balcony = shape.Balconies.FirstOrDefault(b => b.Depth == depth && b.Tiles.Contains(landing)).Tiles;
                    if (balcony == null)
                        continue;

                    checkedAny = true;
                    var own = balcony.ToHashSet();
                    var balconyDoors = new HashSet<Vector2i>();
                    foreach (var tile in balcony)
                    {
                        foreach (var side in CFSiteTiles.Cardinal)
                        {
                            var door = tile + side;
                            if (!own.Contains(door) && level.Floor.Contains(door) && !walls.Contains(door)
                                && boxes.Any(b => OnRing(b, door)))
                            {
                                balconyDoors.Add(door);
                            }
                        }
                    }

                    var owners = boxes.Where(b => balconyDoors.Any(d => OnRing(b, d))).ToList();
                    var starts = boxes.Where(b => OnRing(b, start)).ToList();
                    Assert.That(owners, Has.Count.EqualTo(1), $"Seed {seed}: the balcony at {landing} on depth {depth} has one building.");
                    Assert.That(starts, Has.Count.EqualTo(1), $"Seed {seed}: the bridge from {start} on depth {depth} starts at one building.");
                    Assert.That(owners[0], Is.Not.EqualTo(starts[0]),
                        $"Seed {seed}: the bridge from {start} lands on a balcony at {landing} of its own building {starts[0]} on depth {depth}.");
                }
            }
        }

        Assert.That(checkedAny, "Some bridge ends on a balcony.");
    }

    [Test]
    public void EveryBridgeEndLandsSomewhere()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = BuildRaised(seed);
            var boxes = Buildings(shape);
            foreach (var (depth, tiles) in shape.Bridges)
            {
                var level = shape.Levels[depth];
                var balconies = shape.Balconies.Where(b => b.Depth == depth).SelectMany(b => b.Tiles).ToHashSet();
                var step = tiles[1] - tiles[0];
                foreach (var end in new[] { tiles[0] - step, tiles[^1] + step })
                {
                    var stand = balconies.Contains(end)
                        || (IsDoorway(level, boxes, end) && (level.Walkable.Contains(end) || level.Crossable.Contains(end)));
                    Assert.That(stand, Is.True, $"Seed {seed}: a bridge end at {end} on depth {depth} lands nowhere.");
                }
            }
        }
    }

    [Test]
    public void MostVillagesHaveABridge()
    {
        var with = 0;
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = BuildRaised(seed);
            if (shape.Bridges.Count > 0)
                with++;

            Assert.That(shape.Bridges, Has.Count.LessThanOrEqualTo(RaisedGenerator().MaxBridges), $"Seed {seed}: too many bridges.");
        }

        Assert.That(with, Is.GreaterThanOrEqualTo(21), "At least 70% of villages have a bridge.");
    }

    [Test]
    public void BridgesStayOffOtherBuildings()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = BuildRaised(seed);
            var boxes = Buildings(shape);
            foreach (var (depth, tiles) in shape.Bridges.Concat(shape.Balconies))
            {
                foreach (var tile in tiles)
                {
                    Assert.That(boxes.Any(b => InBox(b, tile)), Is.False, $"Seed {seed}: {tile} on depth {depth} is in a building.");
                }
            }
        }
    }
    private static readonly EntProtoId Ladder = "TestLadder";
    private static readonly EntProtoId Painting = "TestPainting";
    private static readonly EntProtoId Shelf = "TestShelf";
    private static readonly EntProtoId Altar = "TestAltar";

    /// <summary>
    /// Three plans after the catalog's: an inn with a stair and a cellar (which the shaper leaves out for now), a cottage
    /// with a ladder to its loft, and a shrine that is not a rectangle, with a ladder up its tower.
    /// </summary>
    private static Dictionary<string, CFBuildingPlanEntry> Plans()
    {
        var legend = new CFBuildingPlanLegendPrototype
        {
            Furniture = new Dictionary<char, List<EntProtoId>>
            {
                ['B'] = new() { Bed },
                ['T'] = new() { Table },
                ['C'] = new() { Chair },
                ['S'] = new() { Shelf },
                ['H'] = new() { Shelf },
                ['A'] = new() { Altar },
                ['*'] = new() { Altar },
            },
            Painting = new List<EntProtoId> { Painting },
        };

        CFBuildingPlanEntry Entry(Dictionary<int, List<string>> floors)
        {
            var plan = new CFBuildingPlanPrototype
            {
                Floors = floors,
                RoomKinds = new Dictionary<char, ProtoId<CFSiteRoomPrototype>> { ['1'] = "Front", ['2'] = "Upper", ['4'] = "Back" },
            };
            Assert.That(CFBuildingPlans.Validate(plan, legend), Is.Empty, "The test plan is sound.");
            return new CFBuildingPlanEntry(plan, legend);
        }

        return new Dictionary<string, CFBuildingPlanEntry>
        {
            ["TestInn"] = Entry(new Dictionary<int, List<string>>
            {
                [0] = new()
                {
                    "###=#P#=###",
                    "#H..T....S#",
                    "#1..T.....#",
                    "#...T..v..#",
                    "#.CC......=",
                    "+.TT......#",
                    "#.CC.^..CT#",
                    "#.TT....CT#",
                    "###=#+#=###",
                },
                [1] = new()
                {
                    "#P=#####=P#",
                    "#B2#...#2B#",
                    "#..+...+..#",
                    "#S.#...#.S#",
                    "####...####",
                    "#S.#...#.S#",
                    "#..+.v.+..#",
                    "#B2#...#2B#",
                    "###=###=###",
                },
                [-1] = new()
                {
                    "           ",
                    "    #######",
                    "    #S...S#",
                    "    #S4^.S#",
                    "    #S...S#",
                    "    #######",
                    "           ",
                    "           ",
                    "           ",
                },
            }),
            ["TestCottage"] = Entry(new Dictionary<int, List<string>>
            {
                [0] = new()
                {
                    "###=###",
                    "#H..T.#",
                    "#S..C.=",
                    "P1.##.#",
                    "#..L..#",
                    "#CC...#",
                    "###+###",
                },
                [1] = new()
                {
                    "###=###",
                    "#B...B#",
                    "P2....#",
                    "#.....#",
                    "#S.v.S#",
                    "#######",
                    "       ",
                },
            }),
            ["TestShrine"] = Entry(new Dictionary<int, List<string>>
            {
                [0] = new()
                {
                    "  ###=###  ",
                    "  #..A..#  ",
                    "###.*.*.###",
                    "#..CC.CC..#",
                    "=..CC.CC..=",
                    "P..CC.CC..P",
                    "#1........#",
                    "######+####",
                    "  #.L...#  ",
                    "  #.....#  ",
                    "  #.....#  ",
                    "  ###+###  ",
                },
                [1] = new()
                {
                    "           ",
                    "           ",
                    "           ",
                    "           ",
                    "           ",
                    "           ",
                    "  ###=###  ",
                    "  #...*.#  ",
                    "  =.v...=  ",
                    "  #.....#  ",
                    "  #.....#  ",
                    "  ###=###  ",
                },
            }),
        };
    }

    /// <summary>The raised village, its hall always and its houses half the time laid from a plan.</summary>
    private static CFHousesGenerator PlanGenerator()
    {
        var gen = RaisedGenerator();
        gen.Materials[0].Ladder = Ladder;
        gen.Buildings[0].Plans = new List<ProtoId<CFBuildingPlanPrototype>> { "TestInn", "TestShrine" };
        gen.Buildings[0].PlanChance = 1f;
        gen.Buildings[1].Plans = new List<ProtoId<CFBuildingPlanPrototype>> { "TestCottage", "TestInn" };
        gen.Buildings[1].PlanChance = 0.5f;
        return gen;
    }

    [Test]
    public void APlanTooTallForTheBudgetIsSkipped()
    {
        var laidTall = false;
        for (var seed = 0; seed < 40; seed++)
        {
            var tall = new CFSiteShape();
            CFHouseShaper.Shape(PlanGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, tall, raise: true, plans: Plans(),
                budget: new CFLevelBudget(3, 1));
            laidTall |= tall.Levels.Keys.Any(d => d >= 2);

            var short1 = new CFSiteShape();
            CFHouseShaper.Shape(PlanGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, short1, raise: true, plans: Plans(),
                budget: new CFLevelBudget(1, 1));
            Assert.That(short1.Levels.Keys.Where(d => d > 1), Is.Empty, $"Seed {seed}: no two-storey plan under a budget of one.");
        }

        Assert.That(laidTall, "Under a budget of three the same village does lay a two-storey plan.");
    }

    private static CFSiteShape BuildPlanned(int seed, CFHousesGenerator gen = null)
    {
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen ?? PlanGenerator(), Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true, plans: Plans());
        Hang(shape);
        return shape;
    }

    /// <summary>
    /// What a plan draws is turned by the room layouts' rule: a chair beside a table faces it, and a bed (whose sprite
    /// has one direction) is never turned, in plans laid facing every way.
    /// </summary>
    [Test]
    public void DrawnChairsFaceTheirTablesAndBedsStayUnturned([Range(0, 19)] int seed)
    {
        var shape = BuildPlanned(seed);
        var levels = new List<CFSiteShape> { shape };
        levels.AddRange(shape.Levels.Values);
        Assert.Multiple(() =>
        {
            foreach (var level in levels)
            {
                var tables = TilesOf(level, Table);
                foreach (var chair in level.Entities.Where(e => e.Id == Chair))
                {
                    var beside = CFSiteTiles.Cardinal.Where(side => tables.Contains(chair.Tile + side)).ToList();
                    if (beside.Count == 0)
                        continue;

                    Assert.That(beside.Any(side => chair.Rotation.EqualsApprox(CFSiteTiles.Facing(-side))),
                        $"Seed {seed}: the chair at {chair.Tile} faces a table beside it (turned {chair.Rotation}).");
                }

                foreach (var bed in level.Entities.Where(e => e.Id == Bed))
                {
                    Assert.That(bed.Rotation.EqualsApprox(Angle.Zero), $"Seed {seed}: the bed at {bed.Tile} is not turned ({bed.Rotation}).");
                }
            }
        });
    }

    private static Vector2i Step(Angle angle)
    {
        var vector = angle.ToWorldVec();
        return new Vector2i((int) MathF.Round(vector.X), (int) MathF.Round(vector.Y));
    }

    [Test]
    public void PlansAreTurnedToFaceTheStreet([Range(0, 19)] int seed)
    {
        var gen = PlanGenerator();
        var shape = BuildPlanned(seed, gen);
        Assert.That(shape.Plans, Is.Not.Empty, $"Seed {seed}: the hall is laid from a plan.");
        Assert.Multiple(() =>
        {
            foreach (var placed in shape.Plans)
            {
                var box = placed.Footprint;
                Assert.That(Inside(box, placed.Door), $"Seed {seed}: {placed.Id}'s door at {placed.Door} is in its footprint {box}.");
                Assert.That(Inside(box, placed.Door + placed.Front), Is.False,
                    $"Seed {seed}: {placed.Id}'s door at {placed.Door} is on the side facing {placed.Front}.");
                Assert.That(shape.Tiles.GetValueOrDefault(placed.Door + placed.Front), Is.EqualTo(gen.Street),
                    $"Seed {seed}: {placed.Id}'s front door at {placed.Door} opens on the street.");
                Assert.That(shape.Entities.Any(e => e.Tile == placed.Door && e.Id == Door) || shape.Walkable.Contains(placed.Door),
                    $"Seed {seed}: {placed.Id} has a door or a doorway at {placed.Door}.");

                // Every stair in it, its cellar's included, has its hole above and its rings.
                foreach (var stair in shape.Stairs.Where(s => Inside(box, s.Tile)))
                {
                    var lo = Level(shape, stair.Depth);
                    var hi = Level(shape, stair.Depth + 1);
                    Assert.That(hi.Walkable.Contains(stair.Tile + stair.Climb),
                        $"Seed {seed}: the stair at {stair.Tile} in {placed.Id} arrives on floor above.");
                    Assert.That(hi.Floor.Contains(stair.Tile), Is.False, $"Seed {seed}: the hole over {stair.Tile} is open.");
                    Assert.That(lo.Entities.Any(e => e.Tile == stair.Tile && e.Id == Stairs
                        && Math.Abs(Angle.ShortestDistance(e.Rotation, CFHouseShaper.Turn(-stair.Climb)).Degrees) < 1),
                        $"Seed {seed}: the stair at {stair.Tile} in {placed.Id} is set facing up.");
                    foreach (var near in Around(stair.Tile).Where(t => t != stair.Tile))
                    {
                        Assert.That(lo.Walkable.Contains(near) && !lo.Occupied.Contains(near) && !lo.Entities.Any(e => e.Tile == near),
                            $"Seed {seed}: {near} in the ring of the stair at {stair.Tile} in {placed.Id} is plain floor.");
                        Assert.That(hi.Floor.Contains(near) && !hi.Occupied.Contains(near),
                            $"Seed {seed}: {near} round the hole over the stair at {stair.Tile} in {placed.Id} is clear floor.");
                    }
                }
            }
        });
    }

    /// <summary>Some plans stand on streets running north and south, so their drawing is turned a quarter.</summary>
    [Test]
    public void SomePlansAreTurnedAQuarter()
    {
        var fronts = new HashSet<Vector2i>();
        for (var seed = 0; seed < 20; seed++)
        {
            foreach (var placed in BuildPlanned(seed).Plans)
                fronts.Add(placed.Front);
        }

        Assert.That(fronts, Is.EquivalentTo(CFSiteTiles.Cardinal), "Plans face the street every way.");
    }

    /// <summary>
    /// Plan buildings go through the same passes as the rest: stair rings and the hole's ring kept clear, crates kept off
    /// them, a pitched roof over every plan building and no flat one, and every room reached on foot.
    /// </summary>
    [Test]
    public void PlanBuildingsPassTheSharedChecks([Range(0, 19)] int seed)
    {
        var shape = BuildPlanned(seed);
        var flat = TilesOf(shape, Roof);
        Assert.Multiple(() =>
        {
            foreach (var stair in shape.Stairs)
            {
                var lo = Level(shape, stair.Depth);
                var hi = Level(shape, stair.Depth + 1);
                foreach (var near in Around(stair.Tile))
                {
                    Assert.That(lo.KeepClear.Contains(near), $"Seed {seed}: {near} by the stair at {stair.Tile} is kept clear.");
                    Assert.That(hi.KeepClear.Contains(near), $"Seed {seed}: {near} round the hole over {stair.Tile} is kept clear.");
                }

                foreach (var near in Around(stair.Tile + stair.Climb))
                    Assert.That(hi.KeepClear.Contains(near), $"Seed {seed}: {near} by the arrival of {stair.Tile} is kept clear.");
            }

            foreach (var placed in shape.Plans)
            {
                var box = placed.Footprint;
                var name = $"Seed {seed}: {placed.Id} at {box}";
                Assert.That(flat.Any(t => Inside(box, t)), Is.False, $"{name} has no flat roof.");

                // Its top tier, the highest storey with anything built on it, is roofed on the level above over at least
                // half of what that storey covers, apart from a few tiles lost.
                bool BuiltOn(CFSiteShape on, Vector2i t) => on.Tiles.TryGetValue(t, out var tileId) && tileId.Id != RoofFloor;
                var tiles = new List<Vector2i>();
                for (var x = box.Left; x < box.Right; x++)
                {
                    for (var y = box.Bottom; y < box.Top; y++)
                        tiles.Add(new Vector2i(x, y));
                }

                var topDepth = 0;
                foreach (var (depth, level) in shape.Levels)
                {
                    if (depth > topDepth && tiles.Any(t => BuiltOn(level, t)))
                        topDepth = depth;
                }

                var top = Level(shape, topDepth);
                var tier = tiles.Where(t => BuiltOn(top, t)).ToList();
                var roof = shape.Levels.GetValueOrDefault(topDepth + 1);
                var roofed = roof == null ? 0 : tier.Count(t => roof.Tiles.GetValueOrDefault(t).Id == RoofFloor);
                Assert.That(tier, Is.Not.Empty, $"{name} has a top tier.");
                Assert.That(roofed * 2, Is.GreaterThanOrEqualTo(tier.Count),
                    $"{name}'s top tier on depth {topDepth} is roofed over ({roofed}/{tier.Count}).");

                // Every room on the ground is reached from the street through the front door.
                var reached = Reached(shape, placed.Door + placed.Front);
                foreach (var room in shape.Rooms.Where(r => Inside(box, r.Centre)))
                    Assert.That(reached.Any(room.Contains), $"{name}: the room at {room.Bounds} is reached from the street.");

                // Every room above is reached from where the way up arrives.
                foreach (var (depth, level) in shape.Levels)
                {
                    var arrivals = shape.Stairs.Where(s => s.Depth == depth - 1 && Inside(box, s.Tile)).Select(s => s.Tile + s.Climb)
                        .Concat(shape.Ladders.Where(l => l.Depth == depth - 1 && Inside(box, l.Tile)).Select(l => l.StepOff))
                        .ToList();
                    if (arrivals.Count == 0)
                        continue;

                    var up = new HashSet<Vector2i>();
                    foreach (var arrival in arrivals)
                        up.UnionWith(Reached(level, arrival));

                    foreach (var room in level.Rooms.Where(r => Inside(box, r.Centre)))
                        Assert.That(up.Any(room.Contains), $"{name}: the room at {room.Bounds} on depth {depth} is reached.");
                }
            }
        });
    }

    /// <summary>
    /// A building too small to ring a stair rises by a ladder instead: on a wall, with floor before it, and the floor
    /// it steps off onto above the wall.
    /// </summary>
    [Test]
    public void ALadderOnlyMaterialRisesByLadder()
    {
        // A village whose material has a ladder and no stair, so no stair spot is ever found: every building that rises
        // falls back to a ladder on an inner wall, or loses the storey.
        var gen = RaisedGenerator();
        gen.Materials[0].Stairs = null;
        gen.Materials[0].Ladder = Ladder;
        gen.Buildings[1].MinDepth = 10;
        gen.Buildings[1].MaxDepth = 12;
        var ladders = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
                foreach (var ladder in shape.Ladders)
                {
                    ladders++;
                    CheckLadder(shape, ladder, $"Seed {seed}");
                }
            }
        });

        Assert.That(ladders, Is.GreaterThan(0), "Some building rises by a ladder.");
    }

    /// <summary>
    /// Small houses, with a stair and a ladder to their material: most storeys that no stair spot reaches rise by a
    /// ladder, on an inner wall or a pillar raised for it, never on a wall that fell or a frame, never in a stair's ring.
    /// </summary>
    [Test]
    public void SmallHousesRiseByLadder()
    {
        var gen = RaisedGenerator();
        gen.Materials[0].Ladder = Ladder;
        gen.Buildings[1].MinWidth = 7;
        gen.Buildings[1].MaxWidth = 8;
        gen.Buildings[1].MinDepth = 8;
        gen.Buildings[1].MaxDepth = 9;
        var noStair = 0;
        var byLadder = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 40; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, Kinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
                foreach (var rise in shape.Rises.Where(r => !r.StairSpot))
                {
                    noStair++;
                    if (rise.Climb == CFHouseClimb.Ladder)
                        byLadder++;
                }

                foreach (var ladder in shape.Ladders)
                {
                    var what = $"Seed {seed}";
                    CheckLadder(shape, ladder, what);
                    var lo = Level(shape, ladder.Depth);
                    var wall = ladder.Tile + ladder.Facing;
                    Assert.That(lo.Walkable.Contains(wall) || lo.Bare.Contains(wall), Is.False,
                        $"{what}: the wall of the ladder at {ladder.Tile} has not fallen and is no frame.");
                    // The rings kept on the ladder's level: round a stair on it, and round the hole and the arrival of a
                    // stair from the level below. Neither the ladder nor its wall stands in one.
                    var rings = shape.Stairs.Where(st => st.Depth == ladder.Depth).Select(st => st.Tile)
                        .Concat(shape.Stairs.Where(st => st.Depth == ladder.Depth - 1).SelectMany(st => st.Opening.Append(st.Tile + st.Climb)));
                    foreach (var middle in rings)
                    {
                        foreach (var tile in new[] { ladder.Tile, wall })
                        {
                            Assert.That(System.Math.Abs(middle.X - tile.X) <= 1 && System.Math.Abs(middle.Y - tile.Y) <= 1, Is.False,
                                $"{what}: {tile} of the ladder at {ladder.Tile} on depth {ladder.Depth} is not in the ring round {middle}.");
                        }
                    }
                }
            }
        });

        Assert.That(noStair, Is.GreaterThan(0), "Some storey has no stair spot.");
        Assert.That(byLadder * 4, Is.GreaterThanOrEqualTo(noStair * 3),
            $"{byLadder} of {noStair} storeys with no stair spot rise by a ladder.");
    }

    /// <summary>
    /// A pillar raised for a ladder holds its wall and nothing else: no furniture, wall mount or rubble is set on it, on
    /// the ground or a storey, and it is neither walkable nor free, so no encounter, crate or core lands there. The
    /// rooms here hang paintings too, which a pillar by an outer wall once took.
    /// </summary>
    [Test]
    public void NothingElseStandsOnALadderPillar([Values(true, false)] bool stairs)
    {
        // With stairs most ground storeys climb by one, so the pillars are upstairs; with ladders alone, on the ground.
        var gen = RaisedGenerator();
        if (!stairs)
            gen.Materials[0].Stairs = null;

        gen.Materials[0].Ladder = Ladder;
        gen.Buildings[1].MinWidth = 6;
        gen.Buildings[1].MaxWidth = 7;
        gen.Buildings[1].MinDepth = 7;
        gen.Buildings[1].MaxDepth = 8;
        gen.Rubble = new List<EntProtoId> { Shelf };
        gen.RubbleChance = 0.3f;
        var kinds = Kinds();
        foreach (var kind in kinds.Values.Distinct())
        {
            kind.Items.Add(new CFRoomItem { Spot = CFRoomSpot.WallMount, Min = 4, Max = 8, Entities = new List<EntProtoId> { Painting } });
        }

        var ground = 0;
        var upper = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 40; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, kinds, NoPrefabs, seed, Vector2i.Zero, shape, raise: true);
                foreach (var ladder in shape.Ladders.Where(l => l.Depth >= 0))
                {
                    var lo = Level(shape, ladder.Depth);
                    var pillar = ladder.Tile + ladder.Facing;
                    if (!lo.Rooms.Any(r => r.Contains(pillar)))
                        continue;

                    if (ladder.Depth == 0)
                        ground++;
                    else
                        upper++;

                    var on = lo.Entities.Where(e => e.Tile == pillar).Select(e => e.Id.Id).ToList();
                    Assert.That(on, Is.EqualTo(new[] { Wall.Id }),
                        $"Seed {seed}: the pillar at {pillar} on depth {ladder.Depth} holds only its wall, not {string.Join(", ", on)}.");
                    Assert.That(lo.Occupied.Contains(pillar) && !lo.Walkable.Contains(pillar),
                        $"Seed {seed}: the pillar at {pillar} on depth {ladder.Depth} is taken and not walkable.");
                }
            }
        });

        Assert.That(stairs ? upper : ground, Is.GreaterThan(0), stairs ? "Some upper storey has a pillar." : "Some ground storey has a pillar.");
    }

    private static void CheckLadder(CFSiteShape shape, CFHouseLadder ladder, string what)
    {
        var lo = Level(shape, ladder.Depth);
        var hi = Level(shape, ladder.Depth + 1);
        var side = new Vector2i(ladder.Facing.Y, -ladder.Facing.X);
        var name = $"{what}: the ladder at {ladder.Tile} on depth {ladder.Depth} facing {ladder.Facing}";
        Assert.That(lo.Entities.Any(e => e.Tile == ladder.Tile + ladder.Facing && e.Id == Wall), $"{name} hangs on a wall.");
        Assert.That(lo.Entities.Any(e => e.Tile == ladder.Tile && e.Id == Ladder && Step(e.Rotation) == -ladder.Facing),
            $"{name} is set facing its wall.");
        foreach (var tile in new[] { ladder.Approach, ladder.Tile + side, ladder.Tile - side })
        {
            Assert.That(lo.Walkable.Contains(tile) && !lo.Occupied.Contains(tile), $"{name} has clear floor at {tile} beside it.");
            Assert.That(lo.KeepClear.Contains(tile), $"{name} keeps {tile} clear.");
        }

        Assert.That(hi.Floor.Contains(ladder.Tile), Is.False, $"{name} has its hole above.");
        foreach (var tile in new[] { ladder.StepOff, ladder.StepOff + side, ladder.StepOff - side })
        {
            Assert.That(hi.Walkable.Contains(tile) && !hi.Occupied.Contains(tile), $"{name} steps off onto clear floor at {tile}.");
            Assert.That(hi.KeepClear.Contains(tile), $"{name} keeps {tile} clear above.");
        }
    }

    /// <summary>
    /// A hole drawn in a plan's top floor may show through the roof as a gap, as a procedural one does: with every hole
    /// sure to gap, the roof is missing over each drawn hole a stair or ladder comes up through; with none, it is there.
    /// </summary>
    [Test]
    public void ARoofGapsOverADrawnHole([Values(0f, 1f)] float chance)
    {
        var checkedHoles = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var gen = PlanGenerator();
                gen.RoofHoleChance = chance;
                var shape = BuildPlanned(seed, gen);
                var climbs = shape.Stairs.Select(st => (st.Tile, st.Depth)).Concat(shape.Ladders.Select(l => (l.Tile, l.Depth)));
                foreach (var (tile, depth) in climbs)
                {
                    if (!shape.Plans.Any(p => Inside(p.Footprint, tile)))
                        continue;

                    // Only a hole in the top floor: the level above it has no roof yet, or only roof.
                    var roof = shape.Levels.GetValueOrDefault(depth + 2);
                    if (roof == null || !roof.Tiles.Values.Any(t => t.Id == RoofFloor))
                        continue;

                    if (roof.Tiles.TryGetValue(tile, out var over) && over.Id != RoofFloor)
                        continue;

                    if (shape.Levels.Keys.Any(d => d > depth + 2 && shape.Levels[d].Tiles.ContainsKey(tile)))
                        continue;

                    checkedHoles++;
                    var roofed = roof.Tiles.GetValueOrDefault(tile).Id == RoofFloor;
                    Assert.That(roofed, Is.EqualTo(chance == 0f),
                        $"Seed {seed}: the roof over the hole at {tile} on depth {depth + 1} is {(roofed ? "there" : "missing")}.");
                }
            }
        });

        Assert.That(checkedHoles, Is.GreaterThan(0), "Some drawn hole lies under a roof.");
    }

    [Test]
    public void PlanLaddersFaceTheirWall()
    {
        var ladders = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var shape = BuildPlanned(seed);
                foreach (var ladder in shape.Ladders)
                {
                    if (!shape.Plans.Any(p => Inside(p.Footprint, ladder.Tile)))
                        continue;

                    ladders++;
                    CheckLadder(shape, ladder, $"Seed {seed}");
                }
            }
        });

        Assert.That(ladders, Is.GreaterThan(0), "Some plan has a ladder.");
    }

    /// <summary>Plans are drawn with paintings, and each hangs on its wall from the floor in front of it.</summary>
    [Test]
    public void PlanPaintingsHangOnTheirWalls([Range(0, 9)] int seed)
    {
        var shape = BuildPlanned(seed);
        var levels = new List<CFSiteShape> { shape };
        levels.AddRange(shape.Levels.Values);
        var paintings = 0;
        Assert.Multiple(() =>
        {
            foreach (var level in levels)
            {
                foreach (var painting in level.Entities.Where(e => e.Id == Painting))
                {
                    paintings++;
                    var wall = painting.Tile - Step(painting.Rotation);
                    Assert.That(level.Floor.Contains(painting.Tile), $"Seed {seed}: the painting at {painting.Tile} is in a room.");
                    Assert.That(level.Entities.Any(e => e.Tile == wall && e.Id == Wall), $"Seed {seed}: the painting at {painting.Tile} hangs on the wall at {wall}.");
                }
            }
        });

        Assert.That(paintings, Is.GreaterThan(0), $"Seed {seed}: a plan has paintings.");
    }

    private static readonly EntProtoId CellarWall = "TestCellarWall";

    /// <summary>
    /// A raised village with a tavern that always has a cellar (half the time laid from the inn's plan, which draws
    /// one), a temple that always has a crypt, and houses that have a root cellar three times in ten.
    /// </summary>
    private static CFHousesGenerator BasementGenerator()
    {
        var gen = RaisedGenerator();
        gen.Materials[0].Ladder = Ladder;
        gen.Buildings = new List<CFBuildingType>
        {
            new()
            {
                Name = "Tavern", Min = 1, Max = 1, MinWidth = 11, MaxWidth = 13, MinDepth = 10, MaxDepth = 12,
                Rooms = new List<ProtoId<CFSiteRoomPrototype>> { "Tavern", "Back" },
                Plans = new List<ProtoId<CFBuildingPlanPrototype>> { "TestInn" }, PlanChance = 0.5f,
                BasementChance = 1f, Basement = "Cellar",
            },
            new()
            {
                Name = "Temple", Min = 1, Max = 1, MinWidth = 9, MaxWidth = 11, MinDepth = 12, MaxDepth = 14,
                Rooms = new List<ProtoId<CFSiteRoomPrototype>> { "Temple" },
                BasementChance = 1f, Basement = "Crypt",
            },
            new()
            {
                Name = "House", MinWidth = 7, MaxWidth = 9, MinDepth = 8, MaxDepth = 10,
                Rooms = new List<ProtoId<CFSiteRoomPrototype>> { "Front", "Back" },
                Storeys = new List<float> { 1, 1, 1 },
                BasementChance = 0.3f, Basement = "RootCellar",
            },
        };
        gen.BasementMaterial = new CFHouseMaterial
        {
            Name = "Cellar", Wall = CellarWall, Stairs = Stairs, Ladder = Ladder,
            Floors = new List<ProtoId<Content.Shared.Maps.ContentTileDefinition>> { "TestCellarFloor" },
        };
        return gen;
    }

    private static Dictionary<string, CFSiteRoomPrototype> BasementKinds()
    {
        var kinds = Kinds();
        foreach (var id in new[] { "Tavern", "Temple", "Cellar", "Crypt", "RootCellar" })
            kinds[id] = kinds["Front"];

        return kinds;
    }

    private static CFSiteShape BuildWithBasements(int seed, bool raise = true)
    {
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(BasementGenerator(), BasementKinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: raise, plans: Plans());
        Hang(shape);
        return shape;
    }

    /// <summary>The ground footprints of the buildings whose rooms include one of <paramref name="kinds"/>, or laid from <paramref name="plan"/>.</summary>
    private static List<Box2i> BuildingsOf(CFSiteShape shape, string plan, params string[] kinds)
    {
        var boxes = shape.Plans.Where(p => p.Id == plan).Select(p => p.Footprint).ToList();
        foreach (var box in RoomFootprints(shape))
        {
            if (shape.Plans.Any(p => p.Footprint.Left < box.Right && box.Left < p.Footprint.Right
                    && p.Footprint.Bottom < box.Top && box.Bottom < p.Footprint.Top))
                continue;

            if (shape.Rooms.Any(r => r.Kind != null && kinds.Contains(r.Kind) && Inside(box, r.Centre)))
                boxes.Add(box);
        }

        return boxes;
    }

    /// <summary>
    /// Every tavern has a cellar and every temple a crypt: a level below the ground with a room of its kind under the
    /// building, and a stair up from it whose hole is in the ground floor, ringed with plain floor on both levels.
    /// </summary>
    [Test]
    public void TavernsAndTemplesHaveBasements([Range(0, 19)] int seed)
    {
        var shape = BuildWithBasements(seed);
        Assert.That(shape.Levels.ContainsKey(-1), $"Seed {seed}: the village has a level below the ground.");
        var under = shape.Levels[-1];
        var buildings = BuildingsOf(shape, "TestInn", "Tavern").Select(b => (Box: b, Kind: "Cellar"))
            .Concat(BuildingsOf(shape, "-", "Temple").Select(b => (Box: b, Kind: "Crypt")))
            .ToList();
        Assert.That(buildings, Has.Count.EqualTo(2), $"Seed {seed}: a tavern and a temple.");

        Assert.Multiple(() =>
        {
            foreach (var (box, kind) in buildings)
            {
                var name = $"Seed {seed}: the building at {box}";
                Assert.That(under.Rooms.Any(r => r.Kind == kind && Inside(box, r.Centre)), $"{name} has a {kind} below it.");
                var stairs = shape.Stairs.Where(s => s.Depth == -1 && Inside(box, s.Tile)).ToList();
                Assert.That(stairs, Has.Count.EqualTo(1), $"{name} has one stair up from its {kind}.");
                foreach (var stair in stairs)
                {
                    CheckOpening(shape, stair, name);
                    Assert.That(shape.Walkable.Contains(stair.Tile + stair.Climb), $"{name}: the stair arrives on the ground's floor.");
                    Assert.That(under.Entities.Any(e => e.Tile == stair.Tile && e.Id == Stairs
                        && Math.Abs(Angle.ShortestDistance(e.Rotation, CFHouseShaper.Turn(-stair.Climb)).Degrees) < 1),
                        $"{name}: the stair at {stair.Tile} is set facing up.");
                    foreach (var near in Around(stair.Tile).Where(t => t != stair.Tile))
                    {
                        Assert.That(under.Walkable.Contains(near) && !under.Occupied.Contains(near) && !under.Entities.Any(e => e.Tile == near),
                            $"{name}: {near} in the ring of the stair at {stair.Tile} below is plain floor.");
                        if (!stair.Opening.Contains(near))
                        {
                            Assert.That(shape.Floor.Contains(near) && !shape.Occupied.Contains(near) && !shape.Entities.Any(e => e.Tile == near),
                                $"{name}: {near} round the hole at {stair.Tile} on the ground is clear floor.");
                        }
                        Assert.That(under.KeepClear.Contains(near) && shape.KeepClear.Contains(near),
                            $"{name}: {near} by the stair at {stair.Tile} is kept clear on both levels.");
                    }
                }
            }
        });
    }

    /// <summary>A procedural house has a root cellar now and then, at its type's chance of three in ten.</summary>
    [Test]
    public void HousesSometimesHaveACellar()
    {
        var houses = 0;
        var cellars = 0;
        for (var seed = 0; seed < 40; seed++)
        {
            var shape = BuildWithBasements(seed);
            var under = shape.Levels.GetValueOrDefault(-1);
            foreach (var box in BuildingsOf(shape, "-", "Front"))
            {
                houses++;
                if (under != null && under.Rooms.Any(r => r.Kind == "RootCellar" && Inside(box, r.Centre)))
                    cellars++;
            }
        }

        Assert.That(houses, Is.GreaterThan(40), "The villages have procedural houses.");
        Assert.That(cellars, Is.InRange(houses / 10, houses * 6 / 10), $"{cellars} of {houses} houses have a root cellar.");
    }

    /// <summary>A village that is not raised, as a sky ruin is, stays flat: nothing below the ground either.</summary>
    [Test]
    public void NoBasementsOnSkyRuins([Range(0, 9)] int seed)
    {
        var shape = BuildWithBasements(seed, raise: false);
        Assert.That(shape.Levels.Keys.Where(d => d < 0), Is.Empty, $"Seed {seed}: no level below the ground.");
        Assert.That(shape.Stairs.Where(s => s.Depth < 0), Is.Empty, $"Seed {seed}: no stair up from below.");
    }

    private const string TunnelFloor = "CFFloorDirt";

    /// <summary>The basement village, with up to two pairs of basements joined by tunnels.</summary>
    private static CFSiteShape BuildWithTunnels(int seed)
    {
        var gen = BasementGenerator();
        gen.BasementTunnels = 2;
        var shape = new CFSiteShape();
        CFHouseShaper.Shape(gen, BasementKinds(), NoPrefabs, seed, Vector2i.Zero, shape, raise: true, plans: Plans());
        Hang(shape);
        return shape;
    }

    /// <summary>The tiles on a level a creature can walk through: floor with nothing solid on it, a door's tile included.</summary>
    private static HashSet<Vector2i> Passable(CFSiteShape level)
    {
        var open = new HashSet<Vector2i>(level.Walkable);
        open.UnionWith(level.Crossable);
        open.ExceptWith(level.Occupied);
        return open;
    }

    private static HashSet<Vector2i> FloodFrom(HashSet<Vector2i> open, Vector2i from)
    {
        var reached = new HashSet<Vector2i> { from };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                if (open.Contains(at + step) && reached.Add(at + step))
                    queue.Enqueue(at + step);
            }
        }

        return reached;
    }

    /// <summary>
    /// Over 20 villages with two or more basements (every one has a tavern and a temple), most join a pair by a tunnel.
    /// Every tunnel is 3 wide, dirt floor, and opens at each end through a doorway in a cellar's wall into that cellar's
    /// floor: the two cellars are apart without it and joined with it.
    /// </summary>
    [Test]
    public void BasementsAreJoinedByTunnels()
    {
        var withTunnel = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = BuildWithTunnels(seed);
            var under = shape.Levels[-1];
            Assert.That(under.Rooms.Count(r => r.Kind is "Cellar" or "Crypt"), Is.GreaterThanOrEqualTo(2),
                $"Seed {seed}: a tavern's cellar and a temple's crypt.");
            if (shape.Tunnels.Count > 0)
                withTunnel++;

            Assert.That(shape.Tunnels, Has.Count.LessThanOrEqualTo(2), $"Seed {seed}: at most two tunnels.");
            var open = Passable(under);
            foreach (var tunnel in shape.Tunnels)
            {
                var name = $"Seed {seed}: the tunnel from {tunnel.From} to {tunnel.To}";
                var tiles = tunnel.Tiles.ToHashSet();
                Assert.That(tunnel.Depth, Is.EqualTo(-1), $"{name} is on the basement level.");
                Assert.That(tiles, Is.Not.Empty, $"{name} has tiles.");

                foreach (var tile in tiles)
                {
                    Assert.That(under.Tiles.GetValueOrDefault(tile).Id, Is.EqualTo(TunnelFloor), $"{name}: {tile} is dirt floor.");
                    Assert.That(under.Walkable.Contains(tile) && !under.Entities.Any(e => e.Tile == tile),
                        $"{name}: {tile} is bare floor.");

                    // 3 wide: in a run of exactly three across, or in a 3 by 3 block (a bend), and never wider.
                    var across = new[] { new Vector2i(1, 0), new Vector2i(0, 1) }.Any(axis => Run(tiles, tile, axis) == 3);
                    var block = Around(tile).Any(c => Around(c).All(tiles.Contains));
                    Assert.That(across || block, $"{name}: {tile} is in a part three tiles wide.");
                    Assert.That(Enumerable.Range(0, 4).All(dx => Enumerable.Range(0, 4).All(dy => tiles.Contains(tile + new Vector2i(dx, dy)))),
                        Is.False, $"{name}: nothing at {tile} is four tiles wide.");
                }

                var ends = new List<HashSet<Vector2i>>();
                foreach (var door in new[] { tunnel.From, tunnel.To })
                {
                    Assert.That(open.Contains(door) && !tiles.Contains(door), $"{name}: the doorway at {door} is open.");
                    Assert.That(CFSiteTiles.Cardinal.Count(s => tiles.Contains(door + s)), Is.EqualTo(1),
                        $"{name}: the doorway at {door} opens onto the tunnel.");
                    var inside = CFSiteTiles.Cardinal.Select(s => door + s)
                        .Where(t => !tiles.Contains(t) && open.Contains(t) && under.Rooms.Any(r => r.Contains(t)))
                        .ToList();
                    Assert.That(inside, Has.Count.EqualTo(1), $"{name}: the doorway at {door} opens into a cellar's floor.");

                    // The cellar, without the tunnel and its doorways.
                    var apart = new HashSet<Vector2i>(open);
                    apart.ExceptWith(tiles);
                    apart.Remove(tunnel.From);
                    apart.Remove(tunnel.To);
                    ends.Add(inside.Count == 1 ? FloodFrom(apart, inside[0]) : new HashSet<Vector2i>());
                }

                Assert.That(ends[0].Overlaps(ends[1]), Is.False, $"{name} joins two cellars that were apart.");
                var joined = FloodFrom(open, tiles.First());
                Assert.That(ends.All(e => e.Count > 0 && e.IsSubsetOf(joined)), $"{name} reaches both cellars' floors.");
            }
        }

        Assert.That(withTunnel, Is.GreaterThan(10), $"{withTunnel} of 20 villages have a tunnel.");
    }

    /// <summary>How many tiles of <paramref name="tiles"/> in a row pass through <paramref name="tile"/> along <paramref name="axis"/>.</summary>
    private static int Run(HashSet<Vector2i> tiles, Vector2i tile, Vector2i axis)
    {
        var count = 1;
        for (var at = tile + axis; tiles.Contains(at); at += axis)
        {
            count++;
        }

        for (var at = tile - axis; tiles.Contains(at); at -= axis)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// No tunnel tile lies on a stair's ring or a ladder's clearance below, on a hole, or on any cellar: no room's floor
    /// and nothing placed there, so it never cuts through a third basement.
    /// </summary>
    [Test]
    public void ATunnelCutsNoRingOrOtherCellar([Range(0, 19)] int seed)
    {
        var shape = BuildWithTunnels(seed);
        var under = shape.Levels[-1];
        var forbidden = new HashSet<Vector2i>(shape.Holes);
        foreach (var stair in shape.Stairs.Where(s => s.Depth == -1))
        {
            forbidden.UnionWith(Around(stair.Tile));
        }

        foreach (var ladder in shape.Ladders.Where(l => l.Depth == -1))
        {
            var side = new Vector2i(ladder.Facing.Y, -ladder.Facing.X);
            forbidden.UnionWith(new[] { ladder.Tile, ladder.Approach, ladder.Tile + side, ladder.Tile - side, ladder.StepOff });
        }

        Assert.Multiple(() =>
        {
            foreach (var tunnel in shape.Tunnels)
            {
                foreach (var tile in tunnel.Tiles)
                {
                    var name = $"Seed {seed}: {tile} of the tunnel from {tunnel.From} to {tunnel.To}";
                    Assert.That(forbidden.Contains(tile), Is.False, $"{name} is on no stair ring, ladder clearance or hole.");
                    Assert.That(under.Rooms.Any(r => r.Contains(tile)), Is.False, $"{name} is in no cellar.");
                    Assert.That(under.Entities.Any(e => e.Tile == tile), Is.False, $"{name} has nothing on it, no cellar wall.");
                }

                foreach (var other in shape.Tunnels.Where(t => t != tunnel))
                {
                    Assert.That(tunnel.Tiles.Intersect(other.Tiles), Is.Empty, $"Seed {seed}: two tunnels do not cross.");
                    Assert.That(new[] { other.From, other.To }.Intersect(new[] { tunnel.From, tunnel.To }), Is.Empty,
                        $"Seed {seed}: no cellar has two tunnels.");
                }
            }
        });
    }

    /// <summary>The house's rooms in the Houses site: the front room, then the rooms behind it.</summary>
    private static readonly string[] HouseRooms =
        { "LivingRoom", "Kitchen", "Bedroom", "Pantry", "Parlor", "Washroom", "CrampedBedroom" };

    /// <summary>A village of houses only, sized and split as the Houses site's are.</summary>
    private static CFHousesGenerator HouseGenerator()
    {
        var gen = Generator();
        gen.Buildings = new List<CFBuildingType>
        {
            new()
            {
                Name = "House", MinWidth = 7, MaxWidth = 10, MinDepth = 9, MaxDepth = 11, SmallestRoom = 2,
                Rooms = HouseRooms.Select(id => new ProtoId<CFSiteRoomPrototype>(id)).ToList(),
            },
        };
        return gen;
    }

    /// <summary>
    /// A house is split into more, smaller rooms: over 20 villages, the procedural houses have at least three rooms on
    /// the ground on average, and some room is only two tiles across.
    /// </summary>
    [Test]
    public void HousesHaveMoreSmallerRooms()
    {
        var kinds = Kinds();
        foreach (var id in HouseRooms)
        {
            kinds[id] = kinds["Front"];
        }

        var houses = 0;
        var rooms = 0;
        var narrowest = int.MaxValue;
        for (var seed = 0; seed < 20; seed++)
        {
            var shape = new CFSiteShape();
            CFHouseShaper.Shape(HouseGenerator(), kinds, NoPrefabs, seed, Vector2i.Zero, shape);
            foreach (var room in shape.Rooms.Where(r => r.Kind != null && HouseRooms.Contains(r.Kind)))
            {
                rooms++;
                if (room.Kind == HouseRooms[0])
                    houses++;

                narrowest = Math.Min(narrowest, Math.Min(room.Bounds.Width, room.Bounds.Height));
            }
        }

        Assert.That(houses, Is.GreaterThan(20), "The villages have houses.");
        Assert.That(rooms / (double) houses, Is.GreaterThanOrEqualTo(3), $"{rooms} rooms in {houses} houses.");
        Assert.That(narrowest, Is.EqualTo(2), "Some room is two tiles across.");
    }

    private static readonly EntProtoId LayoutBed = "TestLayoutBed";

    /// <summary>A legend for room layouts: a bed, a shelf, a table and a chair.</summary>
    private static CFBuildingPlanLegendPrototype LayoutLegend()
    {
        return new CFBuildingPlanLegendPrototype
        {
            Furniture = new Dictionary<char, List<EntProtoId>>
            {
                ['B'] = new() { LayoutBed },
                ['S'] = new() { Shelf },
                ['T'] = new() { Table },
                ['C'] = new() { Chair },
            },
        };
    }

    /// <summary>A kind with a five-by-three layout, a bed against the wall as its items, and a painting.</summary>
    private static CFSiteRoomPrototype LayoutKind()
    {
        return new CFSiteRoomPrototype
        {
            Layouts = new List<List<string>> { new() { ".B.S.", ".....", "..TC." } },
            Items = new List<CFRoomItem>
            {
                new() { Spot = CFRoomSpot.Wall, Min = 2, Max = 2, Entities = new List<EntProtoId> { Bed } },
                new() { Spot = CFRoomSpot.WallMount, Min = 1, Max = 1, Solid = false, Entities = new List<EntProtoId> { Painting } },
            },
        };
    }

    /// <summary>A walled room of <paramref name="bounds"/> on its own, its back wall at <paramref name="back"/>.</summary>
    private static (CFSiteShape Shape, CFSiteRoom Room) LoneRoom(Box2i bounds, Vector2i back)
    {
        var shape = new CFSiteShape();
        for (var x = bounds.Left; x < bounds.Right; x++)
        {
            for (var y = bounds.Bottom; y < bounds.Top; y++)
            {
                var tile = new Vector2i(x, y);
                shape.Floor.Add(tile);
                shape.Walkable.Add(tile);
            }
        }

        return (shape, new CFSiteRoom(bounds) { Back = back });
    }

    /// <summary>
    /// A room whose inside is exactly its kind's layout, turned, is laid from the layout: each piece on its tile with
    /// the drawing's top row against the back wall, a chair facing its table and the rest with their backs to the
    /// wall, and none of the kind's items but the painting. A room of another size takes the items, and so does one
    /// where a piece would stand on a tile that must be kept clear.
    /// </summary>
    [Test]
    public void ALayoutIsUsedWhereItFits()
    {
        var east = new Vector2i(1, 0);

        // Three across and five deep, its back wall to the east: the drawing's top row runs down the east side.
        var (shape, room) = LoneRoom(new Box2i(0, 0, 3, 5), east);
        CFRoomDresser.Dress(shape, room, LayoutKind(), new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            legend: LayoutLegend());

        Assert.Multiple(() =>
        {
            Assert.That(shape.Entities.Where(e => e.Id == LayoutBed).Select(e => (e.Tile, e.Rotation)),
                Is.EquivalentTo(new[] { (new Vector2i(2, 3), Angle.Zero) }), "The bed is on the back wall, unturned (one direction).");
            Assert.That(shape.Entities.Where(e => e.Id == Shelf).Select(e => (e.Tile, e.Rotation)),
                Is.EquivalentTo(new[] { (new Vector2i(2, 1), CFRoomDresser.Turn(CFRoomFacing.Out, east)) }), "The shelf is on the back wall.");
            Assert.That(shape.Entities.Where(e => e.Id == Table).Select(e => (e.Tile, e.Rotation)),
                Is.EquivalentTo(new[] { (new Vector2i(0, 2), Angle.Zero) }), "The table is by the front, unturned.");
            Assert.That(shape.Entities.Where(e => e.Id == Chair).Select(e => (e.Tile, e.Rotation)),
                Is.EquivalentTo(new[] { (new Vector2i(0, 1), CFSiteTiles.Facing(new Vector2i(0, -1))) }),
                "The chair faces its table, north of it: a thing turned Facing(d) faces -d, as a beside chair is.");
            Assert.That(shape.Entities.Where(e => e.Id == Bed), Is.Empty, "The kind's items are not set out.");
            Assert.That(shape.Entities.Count(e => e.Id == Painting), Is.EqualTo(1), "The painting still hangs.");
        });

        // The same kind in a room too small for the drawing either way round takes its items.
        var (other, otherRoom) = LoneRoom(new Box2i(0, 0, 3, 4), east);
        CFRoomDresser.Dress(other, otherRoom, LayoutKind(), new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            legend: LayoutLegend());
        Assert.That(other.Entities.Count(e => e.Id == Bed), Is.EqualTo(2), "A room too small for the drawing takes the items.");
        Assert.That(other.Entities.Where(e => e.Id == Shelf || e.Id == LayoutBed), Is.Empty, "A room too small is not laid out.");

        // And so does one where too many pieces would stand on tiles kept clear, such as a stair's ring: two of four.
        var (kept, keptRoom) = LoneRoom(new Box2i(0, 0, 3, 5), east);
        CFRoomDresser.Dress(kept, keptRoom, LayoutKind(), new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            new HashSet<Vector2i> { new(2, 1), new(2, 3) }, LayoutLegend());
        Assert.That(kept.Entities.Where(e => e.Id == Shelf || e.Id == LayoutBed), Is.Empty, "Pieces on kept-clear tiles drop the layout.");
        Assert.That(kept.Entities.Count(e => e.Id == Bed), Is.EqualTo(2), "That room takes its items instead.");

        // The other way round, its back wall to the north: the top row runs along the north side, west to east.
        var (north, northRoom) = LoneRoom(new Box2i(0, 0, 5, 3), new Vector2i(0, 1));
        CFRoomDresser.Dress(north, northRoom, LayoutKind(), new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            legend: LayoutLegend());
        Assert.That(north.Entities.Where(e => e.Id == LayoutBed).Select(e => e.Tile), Is.EquivalentTo(new[] { new Vector2i(1, 2) }));
        Assert.That(north.Entities.Where(e => e.Id == Table).Select(e => e.Tile), Is.EquivalentTo(new[] { new Vector2i(2, 0) }));
    }

    /// <summary>A kind with one three-by-three drawing (a bed and a shelf on the back wall, a table and its chair) and a bed as its item.</summary>
    private static CFSiteRoomPrototype SmallBlockKind()
    {
        return new CFSiteRoomPrototype
        {
            Layouts = new List<List<string>> { new() { "B.S", "...", ".TC" } },
            Items = new List<CFRoomItem>
            {
                new() { Spot = CFRoomSpot.Wall, Min = 1, Max = 1, Entities = new List<EntProtoId> { Bed } },
            },
        };
    }

    /// <summary>
    /// A three-by-three block in a room five across and four deep lands every piece, against the back wall and centred
    /// along it, and the rest of the room is plain floor.
    /// </summary>
    [Test]
    public void ABlockFitsALargerRoom()
    {
        var north = new Vector2i(0, 1);
        var (shape, room) = LoneRoom(new Box2i(0, 0, 5, 4), north);
        CFRoomDresser.Dress(shape, room, SmallBlockKind(), new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            legend: LayoutLegend());

        Assert.Multiple(() =>
        {
            Assert.That(room.LaidOut, "The room is laid out from the block.");
            Assert.That(room.Layout, Is.EqualTo(0), "From its first drawing.");
            Assert.That(shape.Entities.Select(e => (e.Tile, e.Id)), Is.EquivalentTo(new[]
            {
                (new Vector2i(1, 3), LayoutBed),
                (new Vector2i(3, 3), Shelf),
                (new Vector2i(2, 1), Table),
                (new Vector2i(3, 1), Chair),
            }), "Every piece lands, the top row on the back wall and the block centred; nothing else is set out.");
            Assert.That(shape.Entities.Single(e => e.Id == Chair).Rotation, Is.EqualTo(CFSiteTiles.Facing(new Vector2i(1, 0))),
                "The chair faces its table to its west.");
        });
    }

    /// <summary>
    /// A block that would lose half its pieces to tiles kept clear (a stair's ring) is not laid half: the room takes its
    /// items. Losing one of four, three quarters still land, and the block is used.
    /// </summary>
    [Test]
    public void ASparseBlockFallsBackToItems()
    {
        var kind = new CFSiteRoomPrototype
        {
            Layouts = new List<List<string>> { new() { "B.B", "...", "B.B" } },
            Items = new List<CFRoomItem>
            {
                new() { Spot = CFRoomSpot.Wall, Min = 1, Max = 1, Entities = new List<EntProtoId> { Bed } },
            },
        };

        var north = new Vector2i(0, 1);
        var ring = new HashSet<Vector2i>();
        for (var y = 0; y < 3; y++)
        {
            ring.Add(new Vector2i(0, y));
            ring.Add(new Vector2i(1, y));
        }

        var (sparse, sparseRoom) = LoneRoom(new Box2i(0, 0, 3, 3), north);
        CFRoomDresser.Dress(sparse, sparseRoom, kind, new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            ring, LayoutLegend());
        Assert.Multiple(() =>
        {
            Assert.That(sparseRoom.LaidOut, Is.False, "Half the block cannot land, so it is not used.");
            Assert.That(sparse.Entities.Where(e => e.Id == LayoutBed), Is.Empty, "No half-laid block.");
            Assert.That(sparse.Entities.Count(e => e.Id == Bed), Is.EqualTo(1), "The room takes its items instead.");
        });

        var (most, mostRoom) = LoneRoom(new Box2i(0, 0, 3, 3), north);
        CFRoomDresser.Dress(most, mostRoom, kind, new HashSet<Vector2i>(), new HashSet<Vector2i>(), new System.Random(1),
            new HashSet<Vector2i> { new(0, 0) }, LayoutLegend());
        Assert.Multiple(() =>
        {
            Assert.That(mostRoom.LaidOut, "Three of four pieces land, which is enough.");
            Assert.That(most.Entities.Where(e => e.Id == LayoutBed).Select(e => e.Tile),
                Is.EquivalentTo(new[] { new Vector2i(0, 2), new Vector2i(2, 2), new Vector2i(2, 0) }));
            Assert.That(most.Entities.Where(e => e.Id == Bed), Is.Empty, "Its items are not set out.");
        });
    }

    /// <summary>
    /// Homes hang paintings: over 20 villages whose rooms have a painting among their wall-mounted things, some painting
    /// is set out, and each hangs from a room's floor on a wall or a window, never on a frame, a door or open air.
    /// </summary>
    [Test]
    public void PaintingsHangInHomes()
    {
        var kinds = Kinds();
        var painted = new CFSiteRoomPrototype
        {
            Items = new List<CFRoomItem>(kinds["Front"].Items)
            {
                new() { Spot = CFRoomSpot.WallMount, Min = 0, Max = 1, Solid = false, Entities = new List<EntProtoId> { Painting } },
            },
        };
        kinds["Front"] = painted;
        kinds["Back"] = painted;

        var paintings = 0;
        Assert.Multiple(() =>
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(Generator(), kinds, NoPrefabs, seed, Vector2i.Zero, shape);
                foreach (var painting in shape.Entities.Where(e => e.Id == Painting))
                {
                    paintings++;
                    var wall = painting.Tile - Step(painting.Rotation);
                    Assert.That(shape.Floor.Contains(painting.Tile), $"Seed {seed}: the painting at {painting.Tile} is in a room.");
                    Assert.That(shape.Entities.Any(e => e.Tile == wall && (e.Id == Wall || e.Id == Window)),
                        $"Seed {seed}: the painting at {painting.Tile} hangs on a wall at {wall}.");
                }
            }
        });

        Assert.That(paintings, Is.GreaterThan(0), "Some home has a painting.");
    }
}
