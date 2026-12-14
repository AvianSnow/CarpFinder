using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Steering;

/// <summary>How a creature gets from one level to the next.</summary>
public enum CFGOAPLevelWayKind : byte
{
    /// <summary>A ramp it walks up or down.</summary>
    Stair,

    /// <summary>A wall ladder it climbs. Only companions use these.</summary>
    Ladder,

    /// <summary>An opening it drops through, with floor below. Only companions use these.</summary>
    Hole,
}

/// <summary>
/// One way between two adjacent levels: walk to <see cref="Entry"/> on <see cref="From"/>, then cross toward
/// <see cref="Exit"/>, which is on <see cref="To"/>. Both are world positions, which every level of a network shares.
/// </summary>
/// <param name="Entity">The stair or ladder, which steering ignores while crossing. For a hole, the level's grid.</param>
/// <param name="Offset">+1 for a way up, -1 for a way down.</param>
public readonly record struct CFGOAPLevelWay(
    CFGOAPLevelWayKind Kind,
    EntityUid Entity,
    MapId From,
    MapId To,
    int Offset,
    Vector2 Entry,
    Vector2 Exit);

/// <summary>Stair geometry and the choice of way, as plain math.</summary>
public static class CFGOAPLevelWays
{
    /// <summary>A stair's high end must reach this far up to lead to the level above.</summary>
    private const float ReachesAbove = 1f;

    /// <summary>
    /// The side a stair is low on, where it is walked onto from its own level. Height runs from the side opposite its
    /// facing to the side it faces (<c>CFSharedZLevelsSystem.HighGroundHeight</c>), so a curve that falls away is low on
    /// the facing side. Null for anything that does not climb a whole level: a flat top or a low bank.
    /// </summary>
    public static Direction? StairLowSide(Direction rotation, IReadOnlyList<float> curve)
    {
        if (curve.Count < 2)
            return null;

        var first = curve[0];
        var last = curve[^1];
        if (MathF.Abs(first - last) < 0.01f || MathF.Max(first, last) < ReachesAbove)
            return null;

        return first > last ? rotation : rotation.GetOpposite();
    }

    /// <summary>The centres of the tiles just off a stair's low end and its high end.</summary>
    public static (Vector2 Low, Vector2 High) StairEnds(Vector2 center, Direction lowSide)
    {
        var step = lowSide.ToVec();
        return (center + step, center - step);
    }

    /// <summary>
    /// The way nearest <paramref name="from"/> by where it is entered that heads the way <paramref name="offset"/> does,
    /// leaving out any whose entry is in <paramref name="skip"/>. Holes all share their grid as the entity, so a way is
    /// known by where it is entered.
    /// </summary>
    /// <summary>A drop hurts, so a hole counts as this many tiles further off than it is.</summary>
    public const float HolePenaltyTiles = 6f;

    public static bool TryPick(
        IReadOnlyList<CFGOAPLevelWay> ways,
        Vector2 from,
        int offset,
        IReadOnlySet<Vector2> skip,
        out CFGOAPLevelWay way)
    {
        way = default;
        var best = float.MaxValue;
        var sign = Math.Sign(offset);
        foreach (var candidate in ways)
        {
            if (Math.Sign(candidate.Offset) != sign || skip.Contains(candidate.Entry))
                continue;

            var distance = (candidate.Entry - from).Length()
                           + (candidate.Kind == CFGOAPLevelWayKind.Hole ? HolePenaltyTiles : 0f);
            if (distance >= best)
                continue;

            best = distance;
            way = candidate;
        }

        return best < float.MaxValue;
    }
}
