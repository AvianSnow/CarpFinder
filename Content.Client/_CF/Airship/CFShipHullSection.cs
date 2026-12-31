using Content.Shared.CF.Airship;

namespace Content.Client.CF.Airship;

/// <summary>
/// A ship's hull cut across: how deep it is and how it draws in, from the ship's width (<see cref="For"/>). Lengths are
/// in pixels, 32 to a tile.
/// </summary>
public readonly record struct CFShipHullSection(float Round, float Depth, float Wall, float Taper, float Rise)
{
    /// <summary>The slanted part is cut into this many bands, so a round hull looks round.</summary>
    public const int Bands = 6;

    // What a ship with a flat bottom has of the numbers of one with a keel.
    private const float FlatDepth = 0.7f;
    private const float FlatWall = 0.55f;
    private const float FlatTaper = 0.2f;
    private const float FlatRise = 0.35f;

    public static CFShipHullSection For(int beam, CFShipHullPrototype hull)
    {
        var range = MathF.Max(1f, hull.FlatBeam - hull.KeelBeam);
        var full = Math.Clamp((beam - hull.KeelBeam) / range, 0f, 1f);

        var wall = MathF.Max(0f, MathF.Min(hull.StraightSide, hull.KeelDepth) - hull.Raise);
        var depth = MathF.Max(wall, hull.KeelDepth - hull.Raise) * MathHelper.Lerp(1f, FlatDepth, full);

        return new CFShipHullSection(
            MathF.Sqrt(full),
            depth,
            MathHelper.Lerp(wall, depth * FlatWall, full),
            MathHelper.Lerp(hull.Sharpness, FlatTaper, full),
            hull.Rise * MathHelper.Lerp(1f, FlatRise, full));
    }

    /// <summary>
    /// How much of <see cref="Taper"/> the hull has drawn in at a share of the way from the foot of the side to the keel:
    /// evenly for a V, and round the corner to a flat bottom for a wide ship.
    /// </summary>
    public float Inward(float share)
    {
        return MathHelper.Lerp(share, 1f - MathF.Cos(share * MathF.PI / 2f), Round);
    }

    /// <summary>How much of the depth below the side the hull has reached at the same share.</summary>
    public float Down(float share)
    {
        return MathHelper.Lerp(share, MathF.Sin(share * MathF.PI / 2f), Round);
    }
}
