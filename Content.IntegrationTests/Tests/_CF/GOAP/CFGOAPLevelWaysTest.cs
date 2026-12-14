using System.Collections.Generic;
using System.Numerics;
using Content.Server.CF.GOAP.Steering;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>Which way a stair climbs, where its ends are, and which way between levels to take. Plain math.</summary>
[TestFixture]
[TestOf(typeof(CFGOAPLevelWays))]
public sealed class CFGOAPLevelWaysTest
{
    private static readonly MapId Low = new(1);
    private static readonly MapId High = new(2);

    [Test]
    public void AStairIsLowOnTheSideItsRotationFacesWhenItsCurveFallsAway()
    {
        Assert.That(CFGOAPLevelWays.StairLowSide(Direction.South, new[] { 1.05f, 1.05f, 0.1f }), Is.EqualTo(Direction.South));
        Assert.That(CFGOAPLevelWays.StairLowSide(Direction.East, new[] { 1.05f, 0.1f }), Is.EqualTo(Direction.East));
    }

    [Test]
    public void AStairWhoseCurveRisesIsLowOnTheOtherSide()
    {
        Assert.That(CFGOAPLevelWays.StairLowSide(Direction.South, new[] { 0.1f, 1.05f }), Is.EqualTo(Direction.North));
    }

    [Test]
    public void AFlatOrLowRampIsNoStair()
    {
        Assert.That(CFGOAPLevelWays.StairLowSide(Direction.East, new[] { 0.5f, 0.5f }), Is.Null);
        Assert.That(CFGOAPLevelWays.StairLowSide(Direction.South, new[] { 0.9f, 0.1f }), Is.Null);
    }

    [Test]
    public void AStairsEndsAreOneTileOut()
    {
        var (low, high) = CFGOAPLevelWays.StairEnds(Vector2.Zero, Direction.South);
        Assert.That(low, Is.EqualTo(new Vector2(0, -1)));
        Assert.That(high, Is.EqualTo(new Vector2(0, 1)));
    }

    private static CFGOAPLevelWay Way(int id, int offset, Vector2 entry) =>
        new(CFGOAPLevelWayKind.Stair, new EntityUid(id), Low, High, offset, entry, entry + Vector2.UnitY * 2);

    [Test]
    public void ItPicksTheNearestWayThatGoesTheRightWay()
    {
        var ways = new List<CFGOAPLevelWay>
        {
            Way(1, 1, new Vector2(10, 0)),
            Way(2, 1, new Vector2(3, 0)),
            Way(3, -1, new Vector2(1, 0)),
        };

        Assert.That(CFGOAPLevelWays.TryPick(ways, Vector2.Zero, 1, new HashSet<Vector2>(), out var up));
        Assert.That(up.Entity, Is.EqualTo(new EntityUid(2)), "The nearer of the two ways up.");

        Assert.That(CFGOAPLevelWays.TryPick(ways, Vector2.Zero, -2, new HashSet<Vector2>(), out var down));
        Assert.That(down.Entity, Is.EqualTo(new EntityUid(3)), "Going two levels down starts with a way down.");

        Assert.That(CFGOAPLevelWays.TryPick(ways, Vector2.Zero, 1, new HashSet<Vector2> { new(3, 0) }, out var other));
        Assert.That(other.Entity, Is.EqualTo(new EntityUid(1)), "A way it gave up on is left out.");

        Assert.That(CFGOAPLevelWays.TryPick(new List<CFGOAPLevelWay>(), Vector2.Zero, 1, new HashSet<Vector2>(), out _), Is.False);
    }

    /// <summary>A drop hurts, so a stair or ladder a few tiles further off still beats a hole.</summary>
    [Test]
    public void AStairBeatsANearerHole()
    {
        var ways = new List<CFGOAPLevelWay>
        {
            Way(1, -1, new Vector2(4, 0)),
            new(CFGOAPLevelWayKind.Hole, new EntityUid(9), High, Low, -1, new Vector2(1, 0), new Vector2(2, 0)),
        };

        Assert.That(CFGOAPLevelWays.TryPick(ways, Vector2.Zero, -1, new HashSet<Vector2>(), out var down));
        Assert.That(down.Kind, Is.EqualTo(CFGOAPLevelWayKind.Stair));
    }

    /// <summary>Holes share the grid as their entity, so giving one up must not give up every hole on the level.</summary>
    [Test]
    public void GivingUpOneHoleKeepsTheOthers()
    {
        var ways = new List<CFGOAPLevelWay>
        {
            new(CFGOAPLevelWayKind.Hole, new EntityUid(9), High, Low, -1, new Vector2(1, 0), new Vector2(2, 0)),
            new(CFGOAPLevelWayKind.Hole, new EntityUid(9), High, Low, -1, new Vector2(5, 0), new Vector2(6, 0)),
        };

        Assert.That(CFGOAPLevelWays.TryPick(ways, Vector2.Zero, -1, new HashSet<Vector2> { new(1, 0) }, out var other));
        Assert.That(other.Entry, Is.EqualTo(new Vector2(5, 0)));
    }
}
