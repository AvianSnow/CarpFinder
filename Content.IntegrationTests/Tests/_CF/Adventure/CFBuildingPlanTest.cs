// The plans and legend here are built in code, because these tests run with no game and no prototype manager.
#pragma warning disable RA0039
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>Hand-drawn building plans read into levels, and the plans that must be refused.</summary>
[TestFixture]
[TestOf(typeof(CFBuildingPlans))]
public sealed class CFBuildingPlanTest
{
    private static CFBuildingPlanLegendPrototype Legend()
    {
        return new CFBuildingPlanLegendPrototype
        {
            Furniture = new Dictionary<char, List<EntProtoId>>
            {
                ['B'] = new() { "TestBed" },
                ['T'] = new() { "TestTable" },
                ['S'] = new() { "TestShelf" },
            },
            Painting = new List<EntProtoId> { "TestPainting" },
        };
    }

    private static CFBuildingPlanPrototype Plan(List<string> ground, List<string> upper)
    {
        return new CFBuildingPlanPrototype
        {
            Floors = new Dictionary<int, List<string>> { [0] = ground, [1] = upper },
        };
    }

    // Nine wide and seven high. The stair stands at (3, 3) with more open floor to the east than to the north.
    private static List<string> Ground(string stairRow = "#..^....#")
    {
        return new List<string>
        {
            "#########",
            "#B......#",
            "#.......#",
            stairRow,
            "#.......#",
            "#......T#",
            "####+####",
        };
    }

    private static List<string> Upper(string holeRow = "#..v....#")
    {
        return new List<string>
        {
            "#########",
            "#.......#",
            "P.......#",
            holeRow,
            "#.......#",
            "#S......#",
            "####=####",
        };
    }

    [Test]
    public void ParsesALittlePlan()
    {
        var plan = Plan(Ground(), Upper());
        Assert.That(CFBuildingPlans.Validate(plan, Legend()), Is.Empty);

        var parsed = CFBuildingPlans.Parse(plan, Legend());
        Assert.That(parsed.Width, Is.EqualTo(9));
        Assert.That(parsed.Height, Is.EqualTo(7));
        Assert.That(parsed.Levels.Keys, Is.EquivalentTo(new[] { 0, 1 }));

        var ground = parsed.Levels[0];
        Assert.Multiple(() =>
        {
            // Row 0 from the bottom is the front, so the door is at y 0.
            Assert.That(ground.Doors, Is.EquivalentTo(new[] { new Vector2i(4, 0) }));
            Assert.That(ground.Walls, Does.Contain(new Vector2i(0, 0)));
            Assert.That(ground.Walls, Does.Contain(new Vector2i(8, 6)));
            Assert.That(ground.Walls, Does.Not.Contain(new Vector2i(4, 0)));
            Assert.That(ground.Walls.Count, Is.EqualTo(9 * 2 + 5 * 2 - 1));
            Assert.That(ground.Floor, Does.Contain(new Vector2i(1, 1)));
            Assert.That(ground.Floor, Does.Contain(new Vector2i(3, 3)), "A stair stands on floor.");

            // East has four tiles of open floor above and two below; north two and two.
            Assert.That(ground.Stairs, Is.EquivalentTo(new[] { new CFHouseStair(new Vector2i(3, 3), new Vector2i(1, 0), 0, Drawn: true) }));

            Assert.That(ground.Furniture.Select(f => (f.Tile, f.Mark)),
                Is.EquivalentTo(new[] { (new Vector2i(1, 5), 'B'), (new Vector2i(7, 1), 'T') }));
            Assert.That(ground.Furniture.First(f => f.Mark == 'B').Entities.Select(e => e.Id), Is.EqualTo(new[] { "TestBed" }));
        });

        var upper = parsed.Levels[1];
        Assert.Multiple(() =>
        {
            Assert.That(upper.Holes, Is.EquivalentTo(new[] { new Vector2i(3, 3) }));
            Assert.That(upper.Floor, Does.Not.Contain(new Vector2i(3, 3)), "A hole has no floor.");
            Assert.That(upper.Windows, Is.EquivalentTo(new[] { new Vector2i(4, 0) }));
            Assert.That(upper.Walls, Does.Contain(new Vector2i(0, 4)), "A painting hangs on a wall.");
            Assert.That(upper.Paintings, Is.EquivalentTo(new[] { new CFPlanPainting(new Vector2i(0, 4), new Vector2i(1, 0)) }));
            Assert.That(upper.Furniture.Select(f => (f.Tile, f.Mark)), Is.EquivalentTo(new[] { (new Vector2i(1, 1), 'S') }));
            Assert.That(upper.Stairs, Is.Empty);
        });
    }

    [Test]
    public void RejectsAPlanWhoseStairsDoNotLineUp()
    {
        var problems = CFBuildingPlans.Validate(Plan(Ground(), Upper("#...v...#")), Legend());
        Assert.That(problems, Is.Not.Empty);
        Assert.That(problems.Any(p => p.Contains("no hole")), Is.True, string.Join("\n", problems));
        Assert.That(problems.Any(p => p.Contains("no stair")), Is.True, string.Join("\n", problems));
    }

    [Test]
    public void RejectsAStairWithoutItsRing()
    {
        var problems = CFBuildingPlans.Validate(Plan(Ground("#^......#"), Upper("#v......#")), Legend());
        Assert.That(problems.Any(p => p.Contains("ring")), Is.True, string.Join("\n", problems));
    }

    // A ladder on an inner wall of the ground floor, up to an open loft over it.
    private static List<string> LadderGround(string ladderRow)
    {
        return new List<string>
        {
            "#########",
            "#...#...#",
            "#...#...#",
            ladderRow,
            "#...#...#",
            "#.......#",
            "####+####",
        };
    }

    private static List<string> Loft()
    {
        return new List<string>
        {
            "#########",
            "#.......#",
            "#.......#",
            "#..v....#",
            "#.......#",
            "#.......#",
            "#########",
        };
    }

    [Test]
    public void ParsesALadder()
    {
        var plan = Plan(LadderGround("#..L#...#"), Loft());
        Assert.That(CFBuildingPlans.Validate(plan, Legend()), Is.Empty);

        var parsed = CFBuildingPlans.Parse(plan, Legend());
        var ladder = new CFHouseLadder(new Vector2i(3, 3), new Vector2i(1, 0), 0);
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Levels[0].Ladders, Is.EquivalentTo(new[] { ladder }));
            Assert.That(parsed.Levels[0].Stairs, Is.Empty);
            Assert.That(parsed.Levels[0].Floor, Does.Contain(new Vector2i(3, 3)));
            Assert.That(parsed.Levels[1].Holes, Is.EquivalentTo(new[] { new Vector2i(3, 3) }));
            Assert.That(ladder.StepOff, Is.EqualTo(new Vector2i(4, 3)), "The climber steps off over the wall it climbed.");
        });
    }

    [Test]
    public void RejectsALadderWithNoWall()
    {
        var problems = CFBuildingPlans.Validate(Plan(LadderGround("#...#.L.#"), Loft2()), Legend());
        Assert.That(problems.Any(p => p.Contains("no wall")), Is.True, string.Join("\n", problems));

        static List<string> Loft2()
        {
            var loft = Loft();
            loft[3] = "#.....v.#";
            return loft;
        }
    }

    [Test]
    public void RejectsAStrayMark()
    {
        var ground = Ground();
        ground[1] = "#B.....Q#";
        var problems = CFBuildingPlans.Validate(Plan(ground, Upper()), Legend());
        Assert.That(problems.Any(p => p.Contains("'Q'")), Is.True, string.Join("\n", problems));
    }

    [Test]
    public void RejectsAFloorThatReachesNothing()
    {
        // A sealed closet in the ground floor's corner, with no door.
        var ground = Ground();
        ground[1] = "#B#.....#";
        ground[2] = "##......#";
        var problems = CFBuildingPlans.Validate(Plan(ground, Upper()), Legend());
        Assert.That(problems, Has.Count.EqualTo(1), string.Join("\n", problems));
        Assert.That(problems[0], Does.Contain("reach no"));
    }

    /// <summary>
    /// A door in an upper floor's outer wall opens onto thin air, so a room reached only through it is cut off: only the
    /// ground floor's doors lead out.
    /// </summary>
    [Test]
    public void AnUpperDoorToNothingIsNoWayOut()
    {
        var upper = new List<string>
        {
            "#########",
            "#....#..#",
            "P....#..#",
            "#..v.#..+",
            "#....#..#",
            "#S...#..#",
            "####=####",
        };
        var problems = CFBuildingPlans.Validate(Plan(Ground(), upper), Legend());
        Assert.That(problems, Has.Count.EqualTo(1), string.Join("\n", problems));
        Assert.That(problems[0], Does.Contain("on floor 1 reach no"));
    }
}

/// <summary>The building plans in the game's prototypes.</summary>
[TestFixture]
[TestOf(typeof(CFBuildingPlanPrototype))]
public sealed class CFBuildingPlanPrototypeTest : GameTest
{
    [Test]
    public async Task EveryBuildingPlanIsValid()
    {
        await Server.WaitAssertion(() =>
        {
            var problems = new List<string>();
            foreach (var plan in SProtoMan.EnumeratePrototypes<CFBuildingPlanPrototype>())
            {
                var legend = SProtoMan.Index(plan.Legend);
                problems.AddRange(CFBuildingPlans.Validate(plan, legend).Select(p => $"{plan.ID}: {p}"));
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        });
    }

    /// <summary>Default never filters a real plan: none draws a level above 2 or deeper than -1.</summary>
    [Test]
    public async Task EveryBuildingPlanFitsTheDefaultBudget()
    {
        await Server.WaitAssertion(() =>
        {
            var budget = CFLevelBudget.Default;
            foreach (var plan in SProtoMan.EnumeratePrototypes<CFBuildingPlanPrototype>())
            {
                var parsed = CFBuildingPlans.Parse(plan, SProtoMan.Index(plan.Legend));
                Assert.That(parsed.Levels.Keys.Max(), Is.LessThanOrEqualTo(budget.Above - 1), $"{plan.ID} is too tall for the default.");
                Assert.That(parsed.Levels.Keys.Min(), Is.GreaterThanOrEqualTo(budget.Below > 0 ? -1 : 0), $"{plan.ID} is too deep.");
            }
        });
    }

    /// <summary>
    /// The real village, every building of a type with plans laid from one: each plan's front door opens on the street,
    /// every stair has its ring and its arrival above, every ladder its wall, and taverns, houses and churches all
    /// come from the catalog over the seeds.
    /// </summary>
    [Test]
    public async Task TheCatalogBuildsInAVillage()
    {
        await Server.WaitAssertion(() =>
        {
            var site = SProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Houses"));
            var gen = IoCManager.Resolve<ISerializationManager>().CreateCopy((CFHousesGenerator) site.Generator, notNullableOverride: true);
            foreach (var type in gen.Buildings)
            {
                type.PlanChance = 1f;
            }

            var plans = new Dictionary<string, CFBuildingPlanEntry>();
            var kinds = new Dictionary<string, CFSiteRoomPrototype>();
            foreach (var id in gen.Buildings.SelectMany(b => b.Rooms).Concat(gen.UpperRooms))
                kinds[id.Id] = SProtoMan.Index(id);

            foreach (var id in gen.Buildings.SelectMany(b => b.Plans))
            {
                var plan = SProtoMan.Index(id);
                plans[id.Id] = new CFBuildingPlanEntry(plan, SProtoMan.Index(plan.Legend));
                foreach (var kind in plan.RoomKinds.Values)
                    kinds[kind.Id] = SProtoMan.Index(kind);
            }

            Assert.That(plans, Is.Not.Empty, "The village's building types list plans.");
            var laid = new HashSet<string>();
            var fronts = new HashSet<Vector2i>();
            for (var seed = 0; seed < 12; seed++)
            {
                var shape = new CFSiteShape();
                CFHouseShaper.Shape(gen, kinds, new Dictionary<string, IReadOnlyList<Vector2i>>(), seed, Vector2i.Zero, shape,
                    raise: true, plans: plans);

                Assert.Multiple(() =>
                {
                    foreach (var placed in shape.Plans)
                    {
                        laid.Add(placed.Id);
                        fronts.Add(placed.Front);
                        Assert.That(shape.Tiles.GetValueOrDefault(placed.Door + placed.Front), Is.EqualTo(gen.Street),
                            $"Seed {seed}: {placed.Id}'s front door at {placed.Door} opens on the street.");
                    }

                    foreach (var stair in shape.Stairs)
                    {
                        // A basement's stair or ladder is at depth -1, and climbs to the ground.
                        var lo = stair.Depth == 0 ? shape : shape.Levels[stair.Depth];
                        var hi = stair.Depth + 1 == 0 ? shape : shape.Levels[stair.Depth + 1];
                        Assert.That(hi.Walkable.Contains(stair.Tile + stair.Climb),
                            $"Seed {seed}: the stair at {stair.Tile} on depth {stair.Depth} arrives on floor.");
                        Assert.That(hi.Floor.Contains(stair.Tile), Is.False, $"Seed {seed}: the hole over {stair.Tile} is open.");
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            for (var dy = -1; dy <= 1; dy++)
                            {
                                var near = stair.Tile + new Vector2i(dx, dy);
                                if (near == stair.Tile)
                                    continue;

                                Assert.That(lo.Walkable.Contains(near) && !lo.Occupied.Contains(near),
                                    $"Seed {seed}: {near} by the stair at {stair.Tile} on depth {stair.Depth} is clear floor.");
                            }
                        }
                    }

                    foreach (var ladder in shape.Ladders)
                    {
                        // A basement's stair or ladder is at depth -1, and climbs to the ground.
                        var lo = ladder.Depth == 0 ? shape : shape.Levels[ladder.Depth];
                        var hi = ladder.Depth + 1 == 0 ? shape : shape.Levels[ladder.Depth + 1];
                        Assert.That(lo.Occupied.Contains(ladder.Tile + ladder.Facing),
                            $"Seed {seed}: the ladder at {ladder.Tile} has its wall.");
                        Assert.That(hi.Walkable.Contains(ladder.StepOff),
                            $"Seed {seed}: the ladder at {ladder.Tile} is stepped off onto floor.");
                    }
                });
            }

            Assert.That(fronts, Is.EquivalentTo(CFSiteTiles.Cardinal), "The catalog is turned to face streets every way.");
            Assert.That(laid.Any(id => id.StartsWith("Tavern")), $"A tavern is laid from a plan: {string.Join(", ", laid)}");
            Assert.That(laid.Any(id => id.StartsWith("House")), $"A house is laid from a plan: {string.Join(", ", laid)}");
            Assert.That(laid.Any(id => id.StartsWith("Chapel") || id.StartsWith("Church")),
                $"A church is laid from a plan: {string.Join(", ", laid)}");
        });
    }

    [Test]
    public async Task EveryLegendNamesRealThings()
    {
        await Server.WaitAssertion(() =>
        {
            var legend = SProtoMan.Index(new ProtoId<CFBuildingPlanLegendPrototype>("Default"));
            Assert.That(legend.Furniture.Keys, Is.EquivalentTo("BTKCSHA~*".ToCharArray()));

            // Every legend, the church's included, names only real entities.
            foreach (var each in SProtoMan.EnumeratePrototypes<CFBuildingPlanLegendPrototype>())
            {
                Assert.That(each.Painting, Is.Not.Empty, $"{each.ID} has paintings.");
                foreach (var id in each.Furniture.Values.SelectMany(l => l).Concat(each.Painting))
                    Assert.That(SProtoMan.HasIndex<EntityPrototype>(id), Is.True, $"{each.ID}: {id} is an entity.");
            }
        });
    }
}
