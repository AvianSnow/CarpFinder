using Content.Shared.CF.Adventure;

namespace Content.Shared.CF.Airship;

/// <summary>
/// How large a climbing airship is drawn. Rising, it grows toward the camera; sinking, it has already moved down a
/// level and shrinks back to its size there. Unless it shrinks in place, it is never drawn smaller than itself, so its
/// drawn floor covers the real one. No game state: the client draws from it.
/// </summary>
public static class CFAirshipClimbScale
{
    /// <summary>The largest a climbing ship is drawn: at the top of a rise and the start of a sink.</summary>
    public const float MaxScale = 1.25f;

    /// <summary>The smallest a ship shrinking in place is drawn, at the end of a sink.</summary>
    public const float MinScale = 0.8f;

    /// <param name="offset">1 rising, -1 sinking.</param>
    /// <param name="progress">How far through the climb, 0 to 1. Clamped.</param>
    /// <param name="shrinkInPlace">
    /// A sinking ship shrinks below its own size, from 1 to <see cref="MinScale"/>, with what lies under it painted
    /// over its real floor (the client setting <c>cf.airship_shrink_in_place</c>). Otherwise it shrinks from
    /// <see cref="MaxScale"/> back to 1 and never shows its real floor. Rising is the same either way.
    /// </param>
    public static float Factor(int offset, float progress, bool shrinkInPlace = false)
    {
        var t = Math.Clamp(progress, 0f, 1f);
        if (offset > 0)
            return 1f + (MaxScale - 1f) * t;

        return shrinkInPlace
            ? 1f - (1f - MinScale) * t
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
