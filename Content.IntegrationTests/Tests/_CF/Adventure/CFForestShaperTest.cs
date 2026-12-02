// The room kinds here are built in code, because this test runs with no game and no prototype manager.
#pragma warning disable RA0039
using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The forest on its own, with no game: it is pure, so any seed can be checked quickly.</summary>
[TestFixture]
[TestOf(typeof(CFForestShaper))]
public sealed class CFForestShaperTest
{
    private static readonly EntProtoId Tree = "TestTree";
    private static readonly EntProtoId Ridge = "TestRidge";
    private static readonly EntProtoId Cliff = "TestCliff";
    private static readonly EntProtoId End = "TestCliffEnd";
    private static readonly EntProtoId Bush = "TestBush";
    private static readonly EntProtoId Fire = "TestFire";

    private static CFSiteShape Build(int seed, float climbChance = 0.35f)
    {
        var gen = new CFForestGenerator
        {
            Trees = new List<EntProtoId> { Tree },
            ThicketDensity = 0.35f,
            RidgeWall = Ridge,
            Cliff = Cliff,
            CliffEndLeft = End,
            CliffEndRight = End,
            ClimbChance = climbChance,
            Undergrowth = new List<CFSiteScatter> { new() { Chance = 0.05f, Entities = new List<EntProtoId> { Bush } } },
        };
        var kinds = new List<CFSiteRoomPrototype>
        {
            new()
            {
                Items = new List<CFRoomItem>
                {
                    new() { Spot = CFRoomSpot.Centre, Min = 1, Max = 1, Entities = new List<EntProtoId> { Fire } },
                },
            },
        };

        var shape = new CFSiteShape();
        CFForestShaper.Shape(gen, kinds, seed, Vector2i.Zero, shape);
        return shape;
    }

    private static HashSet<Vector2i> TilesOf(CFSiteShape shape, params EntProtoId[] ids)
    {
        return shape.Entities.Where(e => ids.Contains(e.Id)).Select(e => e.Tile).ToHashSet();
    }

    [Test]
    public void TheForestCanBeCrossedRoundEveryTreeAndOverEveryRidge([Range(0, 30)] int seed)
    {
        var shape = Build(seed);
        var open = new HashSet<Vector2i>(shape.Walkable);
        open.UnionWith(shape.Crossable);
        open.ExceptWith(shape.Occupied);

        Assert.Multiple(() =>
        {
            Assert.That(shape.WallIn, Is.False, "A forest stands on open ground.");
            Assert.That(TilesOf(shape, Ridge), Is.Not.Empty, "Ridges cross it.");
            Assert.That(TilesOf(shape, Cliff, End).Except(shape.Crossable), Is.Not.Empty, "The ridges have a cliff face.");
            Assert.That(CFSiteTiles.Parts(open), Has.Count.EqualTo(1),
                "Every free tile can be reached from every other, through the passes and over the climbs.");
        });
    }

    [Test]
    public void ClearingsAreOpenAndWaitingForEncounters([Range(0, 20)] int seed)
    {
        var shape = Build(seed);
        var trees = TilesOf(shape, Tree);

        Assert.Multiple(() =>
        {
            Assert.That(shape.Rooms, Has.Count.GreaterThanOrEqualTo(4), "Enough clearings for the encounters.");
            foreach (var room in shape.Rooms)
            {
                var centre = room.Centre;
                Assert.That(trees, Does.Not.Contain(centre), $"The clearing at {centre} is open.");
                Assert.That(TilesOf(shape, Fire).Any(room.Contains), $"The clearing at {centre} is furnished.");
            }
        });
    }

    [Test]
    public void SomeWaysAcrossAreCliffsToClimb()
    {
        var climbs = 0;
        for (var seed = 0; seed < 10; seed++)
        {
            var shape = Build(seed, climbChance: 1f);
            climbs += TilesOf(shape, Cliff).Count(shape.Crossable.Contains);
        }

        Assert.That(climbs, Is.GreaterThan(0));
    }

    [Test]
    public void TheSameSeedGivesTheSameForest()
    {
        var a = Build(9);
        var b = Build(9);
        Assert.That(a.Entities, Is.EqualTo(b.Entities));
        Assert.That(a.Walkable.SetEquals(b.Walkable));
    }
}
