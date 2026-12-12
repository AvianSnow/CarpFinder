namespace Content.Shared.CF.Adventure;

/// <summary>
/// How large a climbing airship is drawn. Rising, it grows toward the camera; sinking, it has already moved down a
/// level and shrinks back to its size there. It is never drawn smaller than itself, so its drawn floor always covers
/// the real one. No game state: the client draws from it.
/// </summary>
public static class CFAirshipClimbScale
{
    /// <summary>The largest a climbing ship is drawn: at the top of a rise and the start of a sink.</summary>
    public const float MaxScale = 1.25f;

    /// <param name="offset">1 rising, -1 sinking.</param>
    /// <param name="progress">How far through the climb, 0 to 1. Clamped.</param>
    public static float Factor(int offset, float progress)
    {
        var t = Math.Clamp(progress, 0f, 1f);
        return offset > 0
            ? 1f + (MaxScale - 1f) * t
            : MaxScale - (MaxScale - 1f) * t;
    }

    /// <summary>How far through its climb a ship is, 0 to 1. A climb with no length counts as over.</summary>
    public static float Progress(TimeSpan now, CFAirshipClimbComponent climb)
    {
        if (climb.Duration <= TimeSpan.Zero)
            return 1f;

        var left = climb.EndsAt - now;
        return Math.Clamp(1f - (float) (left.TotalSeconds / climb.Duration.TotalSeconds), 0f, 1f);
    }
}
