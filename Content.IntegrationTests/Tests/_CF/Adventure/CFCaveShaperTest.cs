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
    private static readonly EntProtoId Crevice = "TestCrevice";

    [Test]
    public void CrevicesOnlyJoinDryFloorThroughOneWallAndPreserveOre()
    {
        var cave = new CFCaveGenerator { SmoothPasses = 0, Crevice = Crevice, Water = null, Chasm = null };
        var blob = new HashSet<Vector2i>
        {
            new(-1, 0), new(-1, 1), new(0, 1), new(1, 1), new(1, 0),
        };
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, blob, 42, shape);
        Assert.That(shape.Walkable, Is.EquivalentTo(blob));
        Assert.That(shape.WallOverrides.Keys, Is.EquivalentTo(new[] { Vector2i.Zero }));
        Assert.That(shape.WallOverrides[Vector2i.Zero], Is.EqualTo(Crevice));

        cave.Ore.Add(Rock);
        cave.OreChance = 1f;
        shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, blob, 42, shape);
        Assert.That(shape.WallOverrides[Vector2i.Zero], Is.EqualTo(Rock));
    }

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

    private static readonly EntProtoId Cliff = "TestCliff";
    private static readonly EntProtoId CliffOuter = "TestCliffOuter";
    private static readonly EntProtoId CliffInner = "TestCliffInner";

    private static CFCaveGenerator CliffCave()
    {
        var cave = Cave();
        cave.PatchCliff = Cliff;
        cave.PatchCliffOuterCorner = CliffOuter;
        cave.PatchCliffInnerCorner = CliffInner;
        return cave;
    }

    /// <summary>
    /// With patch cliffs, each patch of earth is ringed: every piece stands on a dry patch tile and draws on the dry
    /// floor beside it, every dry floor tile beside a patch has one, and none of them gets in anyone's way.
    /// </summary>
    [Test]
    public void PatchesOfEarthAreRingedByACliff([Range(0, 20)] int seed)
    {
        var cave = CliffCave();
        var shape = new CFSiteShape();
        CFCaveShaper.Shape(cave, Blob(seed), seed, shape);

        bool High(Vector2i tile) => shape.Walkable.Contains(tile) && shape.Tiles.TryGetValue(tile, out var id) && id == cave.PatchFloor;
        var kinds = new Dictionary<EntProtoId, CFCliffPiece>
        {
            [Cliff] = CFCliffPiece.Straight,
            [CliffOuter] = CFCliffPiece.OuterCorner,
            [CliffInner] = CFCliffPiece.InnerCorner,
        };

        var drawn = new HashSet<Vector2i>();
        var wrong = new List<string>();
        foreach (var placed in shape.Entities.Where(e => kinds.ContainsKey(e.Id)))
        {
            var turns = (int) System.Math.Round(placed.Rotation.Reduced().FlipPositive().Theta / (System.Math.PI / 2)) % 4;
            var at = CFCliffRim.DrawnOn(new CFCliffPlacement(placed.Tile, kinds[placed.Id], turns));
            drawn.Add(at);
            if (!High(placed.Tile))
                wrong.Add($"{placed.Id} at {placed.Tile} stands off the patch");
            if (High(at) || !shape.Walkable.Contains(at))
                wrong.Add($"{placed.Id} at {placed.Tile} draws on {at}, which is not dry floor below the patch");
        }

        var bare = shape.Walkable
            .Where(t => !High(t) && CFSiteTiles.Cardinal.Any(side => High(t + side)) && !drawn.Contains(t))
            .ToList();

        // The same cave without the cliff: the pieces take no tile, so nothing else moves.
        var flat = new CFSiteShape();
        var plain = CliffCave();
        plain.PatchCliff = null;
        CFCaveShaper.Shape(plain, Blob(seed), seed, flat);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Occupied.SetEquals(flat.Occupied), "A cliff piece does not take its tile.");
            Assert.That(drawn, Is.Not.Empty, "The cave has patches with a cliff round them.");
            Assert.That(wrong, Is.Empty, string.Join("; ", wrong.Take(5)));
            Assert.That(bare, Is.Empty, $"Floor beside a patch with no cliff on it: {string.Join(", ", bare.Take(5))}");
        });
    }

    /// <summary>Smoothed patches have no notch, spur or one-tile channel for the cliff to crowd into, and none is tiny.</summary>
    [Test]
    public void SmoothedPatchesHaveCleanEdges([Range(0, 20)] int seed)
    {
        var floor = CFCaveShaper.Smooth(Blob(seed), 3);
        var patches = floor.Where(t => (t.X * 7 + t.Y * 13 + seed) % 3 == 0 || (t.X / 4 + t.Y / 5) % 2 == 0).ToHashSet();
        CFCaveShaper.SmoothPatches(floor, patches);

        var notches = new List<Vector2i>();
        foreach (var tile in floor)
        {
            var east = patches.Contains(tile + new Vector2i(1, 0));
            var west = patches.Contains(tile + new Vector2i(-1, 0));
            var north = patches.Contains(tile + new Vector2i(0, 1));
            var south = patches.Contains(tile + new Vector2i(0, -1));
            var count = (east ? 1 : 0) + (west ? 1 : 0) + (north ? 1 : 0) + (south ? 1 : 0);
            if (!patches.Contains(tile) && count >= 3)
                notches.Add(tile);
        }

        Assert.Multiple(() =>
        {
            Assert.That(patches.IsSubsetOf(floor));
            Assert.That(notches, Is.Empty, $"Floor hemmed in by a patch on three sides: {string.Join(", ", notches.Take(5))}");
            Assert.That(CFSiteTiles.Parts(patches).All(p => p.Count >= 5), "No patch is too small to hold a cliff.");
        });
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
        Assert.That(CFSiteTiles.Parts(smooth).Count, Is.LessThan(CFSiteTiles.Parts(blob).Count),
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
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1),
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
