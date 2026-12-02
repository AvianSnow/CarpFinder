using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The cave shaper on its own, with no game: it is pure, so any seed can be checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFCaveShaper))]
public sealed class CFCaveShaperTest
{
    private static readonly EntProtoId Water = "TestWater";
    private static readonly EntProtoId Chasm = "TestChasm";
    private static readonly EntProtoId Bridge = "TestBridge";
    private static readonly EntProtoId Rock = "TestRock";

    /// <summary>A ragged disk: what a noise layout gives, holes and all.</summary>
    private static HashSet<Vector2i> Blob(int seed, int radius = 30)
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

    /// <summary>A cave with every feature on and a lot of solid rock, to give the connectivity checks work.</summary>
    private static CFCaveGenerator Cave(float chasmChance = 1f)
    {
        return new CFCaveGenerator
        {
            Water = Water,
            Chasm = Chasm,
            Bridge = Bridge,
            ChasmChance = chasmChance,
            Dressing = new List<CFCaveDressing>
            {
                new() { Near = CFCaveSpot.Wall, Chance = 0.4f, Solid = true, Entities = new List<EntProtoId> { Rock } },
                new() { Near = CFCaveSpot.Open, Chance = 0.2f, Solid = true, Entities = new List<EntProtoId> { Rock } },
                new() { Near = CFCaveSpot.Narrow, Chance = 0.5f, Solid = true, Entities = new List<EntProtoId> { Rock } },
            },
        };
    }

    private static HashSet<Vector2i> TilesOf(CFSiteShape shape, EntProtoId id)
    {
        return shape.Entities.Where(e => e.Id == id).Select(e => e.Tile).ToHashSet();
    }

    [Test]
    public void SmoothingStaysInsideTheBlob()
    {
        var blob = Blob(7);
        var smooth = CFCaveShaper.Smooth(blob, 3);
        var minX = blob.Min(t => t.X);
        var maxX = blob.Max(t => t.X);
        var minY = blob.Min(t => t.Y);
        var maxY = blob.Max(t => t.Y);

        Assert.That(smooth, Is.Not.Empty);
        Assert.That(smooth.All(t => t.X >= minX && t.X <= maxX && t.Y >= minY && t.Y <= maxY));
        Assert.That(CFCaveShaper.Parts(smooth).Count, Is.LessThan(CFCaveShaper.Parts(blob).Count),
            "Smoothing joins the ragged blob up into fewer pieces.");
    }

    [Test]
    public void TheCaveStaysInOnePiece([Range(0, 40)] int seed)
    {
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(Cave(), Blob(seed), seed, shape);

        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Walkable, Is.Not.Empty);
            Assert.That(CFCaveShaper.Parts(open), Has.Count.EqualTo(1),
                "Every free tile can be reached from every other, across water and bridges, round every rock.");
            Assert.That(shape.Walkable.IsSubsetOf(shape.Floor));
            Assert.That(shape.Crossable.IsSubsetOf(shape.Floor));
        });
    }

    [Test]
    public void BridgesCrossTheChasmAndNothingStandsInIt([Range(0, 40)] int seed)
    {
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(Cave(), Blob(seed), seed, shape);

        var chasm = TilesOf(shape, Chasm);
        var bridges = TilesOf(shape, Bridge);
        var water = TilesOf(shape, Water);

        Assert.Multiple(() =>
        {
            Assert.That(bridges.IsSubsetOf(chasm), "A bridge only stands over the chasm.");
            Assert.That(chasm.Overlaps(shape.Walkable), Is.False, "The chasm is not floor to stand on.");
            Assert.That(chasm.Overlaps(water), Is.False, "The chasm takes the place of water it cuts through.");
            Assert.That(shape.Occupied.Overlaps(chasm), Is.False, "No rock stands in the chasm.");
            Assert.That(shape.Occupied.Overlaps(shape.Crossable), Is.False, "No rock stands in water or on a bridge.");
        });
    }

    [Test]
    public void HolesBecomeRockAndDroppedTilesAreGivenBack([Range(0, 10)] int seed)
    {
        var blob = Blob(seed);
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(Cave(), blob, seed, shape);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Rock.Overlaps(shape.Floor), Is.False);
            Assert.That(shape.Cleared.Overlaps(shape.Floor), Is.False);
            Assert.That(shape.Cleared.Overlaps(shape.Rock), Is.False);
            Assert.That(shape.Cleared.IsSubsetOf(blob), "Only tiles the layout laid are given back.");
            Assert.That(blob.All(t => shape.Floor.Contains(t) || shape.Rock.Contains(t) || shape.Cleared.Contains(t)),
                "Every laid tile ends up as floor, rock or ground again.");
        });
    }

    [Test]
    public void SomeCavesHaveAChasmWithBridges()
    {
        var chasms = 0;
        var bridged = 0;
        for (var seed = 0; seed < 30; seed++)
        {
            var shape = new CFSiteShape();
            CFCaveShaper.Shape(Cave(), Blob(seed), seed, shape);
            if (TilesOf(shape, Chasm).Count > 0)
                chasms++;
            if (TilesOf(shape, Bridge).Count > 0)
                bridged++;
        }

        Assert.That(chasms, Is.GreaterThan(10), "A cave sure to get a chasm usually manages one that can be bridged.");
        Assert.That(bridged, Is.GreaterThan(0));
    }

    [Test]
    public void NoChasmWhenItsChanceIsNil()
    {
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(Cave(chasmChance: 0f), Blob(3), 3, shape);
        Assert.That(TilesOf(shape, Chasm), Is.Empty);
    }

    [Test]
    public void PoolsKeepToTheirShare([Range(0, 20)] int seed)
    {
        var cave = Cave(chasmChance: 0f);
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, Blob(seed), seed, shape);
        Assert.That(TilesOf(shape, Water).Count, Is.LessThanOrEqualTo(shape.Floor.Count * cave.MaxWaterShare));
    }

    [Test]
    public void TheSameSeedGivesTheSameCave()
    {
        var a = new CFSiteShape();
        var b = new CFSiteShape();
        CFCaveShaper.Shape(Cave(), Blob(11), 11, a);
        CFCaveShaper.Shape(Cave(), Blob(11), 11, b);
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Walkable.SetEquals(b.Walkable));
    }
}
