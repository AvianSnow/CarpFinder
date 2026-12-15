using System.Collections.Generic;
using System.Numerics;
using Content.Shared.CF.Planet;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>The arithmetic of the planet below: regions, the regions near a point, levels by distance, seeds.</summary>
[TestFixture]
[TestOf(typeof(CFPlanetRules))]
public sealed class CFPlanetRulesTest
{
    private static readonly List<CFPlanetRing> Rings = new()
    {
        new CFPlanetRing { MaxDistance = 192, MinLevel = 0, MaxLevel = 1 },
        new CFPlanetRing { MaxDistance = 448, MinLevel = 2, MaxLevel = 3 },
        new CFPlanetRing { MinLevel = 4, MaxLevel = 5 },
    };

    [Test]
    public void TilesFallInTheirRegion()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFPlanetRules.RegionOf(new Vector2i(0, 0), 128), Is.EqualTo(new Vector2i(0, 0)));
            Assert.That(CFPlanetRules.RegionOf(new Vector2i(127, 127), 128), Is.EqualTo(new Vector2i(0, 0)));
            Assert.That(CFPlanetRules.RegionOf(new Vector2i(128, 0), 128), Is.EqualTo(new Vector2i(1, 0)));
            Assert.That(CFPlanetRules.RegionOf(new Vector2i(-1, -1), 128), Is.EqualTo(new Vector2i(-1, -1)));
            Assert.That(CFPlanetRules.RegionOf(new Vector2i(-128, -129), 128), Is.EqualTo(new Vector2i(-1, -2)));
            Assert.That(CFPlanetRules.RegionBox(new Vector2i(-1, 2), 128), Is.EqualTo(new Box2i(-128, 256, 0, 384)));
        });
    }

    [Test]
    public void TheRegionsNearAPointAreThoseWithinTheMargin()
    {
        var atOrigin = CFPlanetRules.RegionsNear(Vector2.Zero, 128, 64);
        Assert.That(atOrigin, Is.EquivalentTo(new[]
        {
            new Vector2i(-1, -1), new Vector2i(-1, 0), new Vector2i(0, -1), new Vector2i(0, 0),
        }));

        var middle = CFPlanetRules.RegionsNear(new Vector2(64, 64), 128, 32);
        Assert.That(middle, Is.EquivalentTo(new[] { new Vector2i(0, 0) }), "Far from every edge, only its own region.");
    }

    [TestCase(0f, 0, 1)]
    [TestCase(191f, 0, 1)]
    [TestCase(193f, 2, 3)]
    [TestCase(447f, 2, 3)]
    [TestCase(449f, 4, 5)]
    [TestCase(2000f, 4, 5)]
    public void TheLevelFollowsTheDistance(float distance, int min, int max)
    {
        for (var seed = -50; seed < 50; seed++)
        {
            Assert.That(CFPlanetRules.LevelAt(distance, Rings, seed), Is.InRange(min, max), $"At {distance} tiles, seed {seed}.");
        }
    }

    [Test]
    public void ARegionsSeedIsStableAndItsOwn()
    {
        var seed = CFPlanetRules.RegionSeed(1234, new Vector2i(3, -2));
        Assert.Multiple(() =>
        {
            Assert.That(CFPlanetRules.RegionSeed(1234, new Vector2i(3, -2)), Is.EqualTo(seed), "The same every time.");
            Assert.That(CFPlanetRules.RegionSeed(1234, new Vector2i(4, -2)), Is.Not.EqualTo(seed), "A neighbour differs.");
            Assert.That(CFPlanetRules.RegionSeed(1235, new Vector2i(3, -2)), Is.Not.EqualTo(seed), "Another round differs.");
        });
    }
}
