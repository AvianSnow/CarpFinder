using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Planet;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>The planet below's hills, caves, ways up and trees, worked out with no game, over many seeds.</summary>
[TestFixture]
[TestOf(typeof(CFPlanetTerrain))]
public sealed class CFPlanetTerrainTest
{
    private static readonly Box2i Region = new(0, 0, 128, 128);
    private static readonly Box2i Landing = new(-15, -15, 15, 15);

    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    private static IEnumerable<int> Seeds => Enumerable.Range(1, 30);

    private static CFPlanetTerrain Terrain(int seed) =>
        new(seed, new CFPlanetTerrainSettings(), new List<Box2i> { Landing });

    [Test]
    public void SomeSeedsRaiseHillsAndPlantTrees()
    {
        var hills = 0;
        var trees = 0;
        var caves = 0;
        foreach (var seed in Seeds)
        {
            var plan = Terrain(seed).Plan(Region);
            hills += plan.Hills.Count;
            trees += plan.Trees.Count;
            caves += plan.Caves.Count > 0 ? 1 : 0;
        }

        Assert.That(hills, Is.GreaterThan(30 * 128 * 128 / 50), "Hills cover a fair share of the ground.");
        Assert.That(hills, Is.LessThan(30 * 128 * 128 / 2), "But not most of it.");
        Assert.That(trees, Is.GreaterThan(30 * 50), "Trees grow.");
        Assert.That(caves, Is.GreaterThan(5), "Some hills have caves.");
    }

    [Test]
    public void TheSameSeedPlansTheSameGround()
    {
        var first = Terrain(7).Plan(Region);
        var second = Terrain(7).Plan(Region);
        Assert.That(second.Hills, Is.EquivalentTo(first.Hills));
        Assert.That(second.Caves, Is.EquivalentTo(first.Caves));
        Assert.That(second.Ramps, Is.EquivalentTo(first.Ramps));
        Assert.That(second.Trees, Is.EquivalentTo(first.Trees));
    }

    [Test]
    public void NoHillIsASingleTileWide()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            foreach (var tile in terrain.Plan(Region).Hills)
            {
                var inBlock = false;
                for (var dx = -1; dx <= 0 && !inBlock; dx++)
                {
                    for (var dy = -1; dy <= 0 && !inBlock; dy++)
                    {
                        var c = tile + new Vector2i(dx, dy);
                        inBlock = terrain.IsHill(c) && terrain.IsHill(c + new Vector2i(1, 0)) &&
                                  terrain.IsHill(c + new Vector2i(0, 1)) && terrain.IsHill(c + new Vector2i(1, 1));
                    }
                }

                Assert.That(inBlock, $"Seed {seed}: hill tile {tile} is in a 2 by 2 block of hill.");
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
            foreach (var tile in plan.Hills.Concat(plan.Ramps.Keys).Concat(plan.Trees.SelectMany(t => CFPlanetTerrain.Crown(t.Trunk, 2))))
            {
                Assert.That(CFPlanetRules.InBox(Landing, tile), Is.False, $"Seed {seed}: {tile} is on the landing field.");
            }
        }
    }

    [Test]
    public void EveryHillPartHasAWayUp()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            var plan = terrain.Plan(Region);
            foreach (var (ramp, up) in plan.Ramps)
            {
                var top = ramp + up;
                Assert.Multiple(() =>
                {
                    Assert.That(Sides, Does.Contain(up), $"Seed {seed}: the ramp at {ramp} climbs one way, straight.");
                    Assert.That(plan.Hills, Does.Not.Contain(ramp), $"Seed {seed}: the ramp at {ramp} stands on open ground.");
                    Assert.That(plan.Hills, Does.Contain(top), "It climbs onto a hill.");
                    Assert.That(terrain.IsHill(top + up), "With hill beyond.");
                    Assert.That(plan.Caves, Does.Not.Contain(top), "Not into a cave.");
                });
            }

            // Each hill part with room for a way up on any side inside the region has one.
            foreach (var part in PartsOf(plan.Hills))
            {
                var room = part.Any(tile => !plan.Caves.Contains(tile) && Sides.Any(side =>
                    !terrain.IsHill(tile + side) && !terrain.Kept(tile + side) &&
                    CFPlanetRules.InBox(Region, tile + side) &&
                    terrain.IsHill(tile - side) && !plan.Caves.Contains(tile - side)));
                if (!room)
                    continue;

                Assert.That(part.Any(tile => Sides.Any(side => plan.Ramps.TryGetValue(tile + side, out var up) && up == -side)),
                    $"Seed {seed}: the hill part at {part[0]} has a way up.");
            }
        }
    }

    [Test]
    public void WaysUpFaceEveryDirection()
    {
        var ways = new HashSet<Vector2i>();
        foreach (var seed in Seeds)
        {
            ways.UnionWith(Terrain(seed).Plan(Region).Ramps.Values);
        }

        Assert.That(ways, Is.EquivalentTo(Sides), "Over many seeds, ramps climb north, east, south and west.");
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

    [Test]
    public void CavesAreWalledIn()
    {
        foreach (var seed in Seeds)
        {
            var terrain = Terrain(seed);
            var plan = terrain.Plan(Region);
            foreach (var cave in plan.Caves)
            {
                Assert.That(plan.Hills, Does.Contain(cave), $"Seed {seed}: the cave tile {cave} is under the hill's top.");
            }

            // A cave tile open to the outside is an entrance: open on one side only.
            foreach (var cave in plan.Caves)
            {
                var open = Sides.Count(side => !terrain.IsHill(cave + side));
                Assert.That(open, Is.LessThanOrEqualTo(1), $"Seed {seed}: the cave tile {cave} is walled but for one way in.");
            }
        }
    }

    [Test]
    public void TreesKeepTheirDistance()
    {
        foreach (var seed in Seeds)
        {
            var plan = Terrain(seed).Plan(Region);
            var crowns = new Dictionary<Vector2i, CFPlanetTree>();
            foreach (var tree in plan.Trees)
            {
                foreach (var tile in CFPlanetTerrain.Crown(tree.Trunk, 2))
                {
                    Assert.That(CFPlanetRules.InBox(Region, tile), $"Seed {seed}: the crown of {tree.Trunk} stays in the region.");
                    Assert.That(crowns.TryAdd(tile, tree), $"Seed {seed}: two crowns meet at {tile}.");

                    Assert.That(plan.Hills.Contains(tile), Is.EqualTo(tree.OnHill),
                        $"Seed {seed}: a tree on a hill keeps its crown over it, one on the ground off every hill.");
                    Assert.That(plan.Ramps.ContainsKey(tile), Is.False, "No crown over a way up.");
                }

                Assert.That(plan.Caves.Contains(tree.Trunk), Is.False);
                Assert.That(plan.Reserved.Contains(tree.Trunk) || tree.OnHill, "The ground grows nothing where a trunk stands.");
            }
        }
    }

    private static List<List<Vector2i>> PartsOf(HashSet<Vector2i> hills)
    {
        var parts = new List<List<Vector2i>>();
        var seen = new HashSet<Vector2i>();
        foreach (var start in hills)
        {
            if (!seen.Add(start))
                continue;

            var part = new List<Vector2i>();
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var tile))
            {
                part.Add(tile);
                foreach (var side in Sides)
                {
                    if (hills.Contains(tile + side) && seen.Add(tile + side))
                        queue.Enqueue(tile + side);
                }
            }

            parts.Add(part);
        }

        return parts;
    }
}
