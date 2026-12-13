using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Planet;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// The planet below's hills, caves, slopes and trees, worked out with no game, over many seeds: every tier is ringed by
/// a bank of dirt-cliff slope, as the user's maps show it, with a flat way into each cave.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetTerrain))]
public sealed class CFPlanetTerrainTest
{
    private static readonly Box2i Region = new(0, 0, 128, 128);
    private static readonly Box2i Landing = new(-15, -15, 15, 15);

    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private static readonly Vector2i[] Diagonals = { new(1, 1), new(1, -1), new(-1, -1), new(-1, 1) };

    private static IEnumerable<int> Seeds => Enumerable.Range(1, 30);

    private static CFPlanetTerrain Terrain(int seed) =>
        new(seed, new CFPlanetTerrainSettings(), new List<Box2i> { Landing });

    [Test]
    public void SomeSeedsRaiseHillsTiersCavesAndTrees()
    {
        var hills = 0;
        var high = 0;
        var highest = 0;
        var trees = 0;
        var caves = 0;
        var pits = 0;
        foreach (var seed in Seeds)
        {
            var plan = Terrain(seed).Plan(Region);
            hills += plan.Heights.Count;
            high += plan.Heights.Values.Count(h => h == 2);
            highest += plan.Heights.Values.Count(h => h == 3);
            trees += plan.Trees.Count;
            caves += plan.Caves.Count > 0 ? 1 : 0;
            pits += plan.Pits.Count;
        }

        Assert.Multiple(() =>
        {
            Assert.That(hills, Is.GreaterThan(30 * 128 * 128 / 50), "Hills cover a fair share of the ground.");
            Assert.That(hills, Is.LessThan(30 * 128 * 128 / 2), "But not most of it.");
            Assert.That(high, Is.GreaterThan(0), "Some hills rise a second tier.");
            Assert.That(highest, Is.GreaterThan(0), "And some a third.");
            Assert.That(trees, Is.GreaterThan(30 * 50), "Trees grow.");
            Assert.That(caves, Is.GreaterThan(5), "Some hills have caves.");
            Assert.That(pits, Is.GreaterThan(0), "Some caves have a pit over them.");
        });
    }

    [Test]
    public void TheSameSeedPlansTheSameGround()
    {
        var first = Terrain(7).Plan(Region);
        var second = Terrain(7).Plan(Region);
        Assert.That(second.Heights, Is.EquivalentTo(first.Heights));
        Assert.That(second.Caves, Is.EquivalentTo(first.Caves));
        Assert.That(second.Slopes, Is.EquivalentTo(first.Slopes));
        Assert.That(second.Trees, Is.EquivalentTo(first.Trees));
    }

    [Test]
    public void NoTierIsASingleTileWideAndAHigherOneStandsInsideTheLower()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            foreach (var (tile, height) in terrain.Plan(Region).Heights)
            {
                for (var tier = 1; tier <= height; tier++)
                {
                    var inBlock = false;
                    for (var dx = -1; dx <= 0 && !inBlock; dx++)
                    {
                        for (var dy = -1; dy <= 0 && !inBlock; dy++)
                        {
                            var c = tile + new Vector2i(dx, dy);
                            inBlock = terrain.IsTier(c, tier) && terrain.IsTier(c + new Vector2i(1, 0), tier) &&
                                      terrain.IsTier(c + new Vector2i(0, 1), tier) && terrain.IsTier(c + new Vector2i(1, 1), tier);
                        }
                    }

                    Assert.That(inBlock, $"Seed {seed}: tier {tier} at {tile} is in a 2 by 2 block of that tier.");
                }

                if (height < 2)
                    continue;

                for (var dx = -2; dx <= 2; dx++)
                {
                    for (var dy = -2; dy <= 2; dy++)
                    {
                        Assert.That(terrain.Height(tile + new Vector2i(dx, dy)), Is.GreaterThanOrEqualTo(height - 1),
                            $"Seed {seed}: the tier below {tile} reaches two tiles round it, for its slope and a step.");
                    }
                }
            }
        }
    }

    [Test]
    public void NothingRisesOnTheLandingField()
    {
        // A region whose corner is the spot under the castle, as the four round the middle are.
        foreach (var seed in Seeds)
        {
            var plan = Terrain(seed).Plan(new Box2i(-64, -64, 64, 64));
            var used = plan.Heights.Keys.Concat(plan.Slopes.Keys)
                .Concat(plan.Trees.SelectMany(t => CFPlanetTerrain.Crown(t.Trunk, 2)));
            foreach (var tile in used)
            {
                Assert.That(CFPlanetRules.InBox(Landing, tile), Is.False, $"Seed {seed}: {tile} is on the landing field.");
            }
        }
    }

    [Test]
    public void EveryTierIsRingedBySlopesThatClimbOntoIt()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            var plan = terrain.Plan(Region);
            for (var x = Region.Left; x < Region.Right; x++)
            {
                for (var y = Region.Bottom; y < Region.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    var height = terrain.Height(tile);
                    var higherAround = Sides.Concat(Diagonals).Any(d => terrain.Height(tile + d) > height);
                    if (!higherAround)
                    {
                        Assert.That(plan.Slopes.ContainsKey(tile), Is.False,
                            $"Seed {seed}: no slope at {tile}, which has nothing higher beside it.");
                        continue;
                    }

                    if (terrain.Kept(tile) || plan.CaveMouths.Contains(tile) || plan.Pits.Contains(tile))
                    {
                        Assert.That(plan.Slopes.ContainsKey(tile), Is.False, $"Seed {seed}: {tile} is left flat.");
                        continue;
                    }

                    Assert.That(plan.Slopes.TryGetValue(tile, out var slope), $"Seed {seed}: the ring is broken at {tile}.");
                    Assert.That(slope.Level, Is.EqualTo(height), "A slope stands on its own tile's top.");

                    switch (slope.Piece)
                    {
                        case CFSlopePiece.Straight:
                            Assert.That(Sides, Does.Contain(slope.Up));
                            Assert.That(terrain.Height(tile + slope.Up), Is.EqualTo(height + 1),
                                $"Seed {seed}: the slope at {tile} climbs one level onto higher ground.");
                            break;
                        case CFSlopePiece.Inner:
                            Assert.That(Diagonals, Does.Contain(slope.Up));
                            Assert.That(terrain.Height(tile + new Vector2i(slope.Up.X, 0)), Is.GreaterThan(height));
                            Assert.That(terrain.Height(tile + new Vector2i(0, slope.Up.Y)), Is.GreaterThan(height),
                                $"Seed {seed}: the inner bend at {tile} has higher ground on both its sides.");
                            break;
                        case CFSlopePiece.Outer:
                            Assert.That(Diagonals, Does.Contain(slope.Up));
                            Assert.That(terrain.Height(tile + slope.Up), Is.GreaterThan(height));
                            Assert.That(Sides.All(side => terrain.Height(tile + side) <= height),
                                $"Seed {seed}: the outer corner at {tile} only touches higher ground at its corner.");
                            break;
                    }
                }
            }
        }
    }

    [Test]
    public void SlopesFaceEveryWay()
    {
        var straight = new HashSet<Vector2i>();
        var corners = new HashSet<Vector2i>();
        var inner = 0;
        foreach (var seed in Seeds)
        {
            foreach (var slope in Terrain(seed).Plan(Region).Slopes.Values)
            {
                if (slope.Piece == CFSlopePiece.Straight)
                    straight.Add(slope.Up);
                else
                    corners.Add(slope.Up);

                inner += slope.Piece == CFSlopePiece.Inner ? 1 : 0;
            }
        }

        Assert.That(straight, Is.EquivalentTo(Sides), "Straight slopes climb north, east, south and west.");
        Assert.That(corners, Is.EquivalentTo(Diagonals), "Corners rise toward all four diagonals.");
        Assert.That(inner, Is.GreaterThan(0), "And hills bend inward somewhere.");
    }

    [Test]
    public void CavesAreWalledInWithAFlatWayIn()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            var plan = terrain.Plan(Region);
            foreach (var cave in plan.Caves)
            {
                Assert.That(plan.Heights.ContainsKey(cave), $"Seed {seed}: the cave tile {cave} is under a hill's top.");

                // A cave tile open to the outside is an entrance: open on one side only.
                var open = Sides.Count(side => !terrain.IsHill(cave + side));
                Assert.That(open, Is.LessThanOrEqualTo(1), $"Seed {seed}: the cave tile {cave} is walled but for one way in.");
            }

            foreach (var mouth in plan.CaveMouths)
            {
                Assert.That(terrain.IsHill(mouth), Is.False, $"Seed {seed}: the mouth at {mouth} is open ground.");
                Assert.That(plan.Slopes.ContainsKey(mouth), Is.False, "And flat, so the way in is clear.");
                Assert.That(Sides.Any(side => plan.Caves.Contains(mouth + side)), "Beside the cave's entrance.");
            }

            foreach (var pit in plan.Pits)
            {
                Assert.That(plan.Caves, Does.Contain(pit), $"Seed {seed}: the pit at {pit} drops into a cave.");
                Assert.That(plan.Heights[pit], Is.EqualTo(1), "Through a first tier's top.");
            }
        }
    }

    [Test]
    public void TreesKeepTheirDistance()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            var plan = terrain.Plan(Region);
            var crowns = new HashSet<Vector2i>();
            foreach (var tree in plan.Trees)
            {
                Assert.That(tree.Level + 1, Is.LessThanOrEqualTo(terrain.Levels), "The crown is on a level the planet has.");
                foreach (var tile in CFPlanetTerrain.Crown(tree.Trunk, 2))
                {
                    Assert.That(CFPlanetRules.InBox(Region, tile), $"Seed {seed}: the crown of {tree.Trunk} stays in the region.");
                    Assert.That(crowns.Add(tile), $"Seed {seed}: two crowns meet at {tile}.");
                    Assert.That(terrain.Height(tile), Is.EqualTo(tree.Level), "A crown hangs over ground as high as its trunk.");
                    Assert.That(plan.Slopes.ContainsKey(tile) || plan.Pits.Contains(tile), Is.False,
                        "No crown over a slope or a pit.");
                }

                Assert.That(plan.Reserved.Contains(tree.Trunk) || tree.OnHill, "The ground grows nothing where a trunk stands.");
            }
        }
    }

    [TestCase(0, 1, 0d)]
    [TestCase(-1, 0, 90d)]
    [TestCase(0, -1, 180d)]
    [TestCase(1, 0, -90d)]
    public void ARampTurnsToClimbItsWay(int x, int y, double degrees)
    {
        var angle = CFPlanetTerrain.RampRotation(new Vector2i(x, y));
        Assert.That(angle.Degrees, Is.EqualTo(degrees).Within(0.001));

        // Turned that way, the ramp's own north points up the slope.
        var north = angle.RotateVec(new System.Numerics.Vector2(0, 1));
        Assert.That(north.X, Is.EqualTo(x).Within(0.001));
        Assert.That(north.Y, Is.EqualTo(y).Within(0.001));
    }

    [TestCase(1, 1, 0d)]
    [TestCase(-1, 1, 90d)]
    [TestCase(-1, -1, 180d)]
    [TestCase(1, -1, -90d)]
    public void ACornerTurnsToRiseItsWay(int x, int y, double degrees)
    {
        var angle = CFPlanetTerrain.CornerRotation(new Vector2i(x, y));
        Assert.That(angle.Degrees, Is.EqualTo(degrees).Within(0.001));

        // Turned that way, the corner's own north-east points up the slope.
        var high = angle.RotateVec(new System.Numerics.Vector2(1, 1));
        Assert.That(high.X, Is.EqualTo(x).Within(0.001));
        Assert.That(high.Y, Is.EqualTo(y).Within(0.001));
    }
}
