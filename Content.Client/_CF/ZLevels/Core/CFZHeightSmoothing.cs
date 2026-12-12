namespace Content.Client.CF.ZLevels.Core;

/// <summary>
/// CarpFinder: eases a drawn height toward the height the server last sent. Heights come in once a tick with no
/// interpolation of their own, so drawn as they arrive a jump or a fall steps visibly.
/// </summary>
public static class CFZHeightSmoothing
{
    /// <summary>How fast the drawn height closes the gap, per second. About one server tick behind.</summary>
    public const float Rate = 30f;

    /// <summary>A gap wider than this is not motion (a teleport, a missed level change) and is jumped.</summary>
    public const float SnapDistance = 2f;

    /// <summary>A gap narrower than this is closed outright: easing alone never quite arrives.</summary>
    public const float ArriveDistance = 0.001f;

    public static float Step(float visual, float target, float frameTime)
    {
        var gap = MathF.Abs(target - visual);
        if (gap > SnapDistance || gap < ArriveDistance)
            return target;

        return visual + (target - visual) * (1f - MathF.Exp(-frameTime * Rate));
    }
}
