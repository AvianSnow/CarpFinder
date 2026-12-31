using System.Numerics;
using Content.Shared.CF.ZLevels.Core.Components;

namespace Content.Shared.CF.ZLevels.Core;

/// <summary>
/// The shape of a ramp (<see cref="CFZLevelHighGroundComponent"/>) as plain math: how high it is at a point, and how steep.
/// A flat foot, a slope that eases in and out, and a flat top. The foot lets a body brush a ramp's low side, on a path
/// between two of them, without being lifted or slowed.
/// </summary>
public static class CFRampShape
{
    /// <summary>
    /// How far onto the flat top the slowdown reaches, in tiles. A creature at full pace covers a third of the slope in
    /// one tick, so one that starts down has to be slowing already, or its camera drops.
    /// </summary>
    public const float SlowTop = 0.25f;

    /// <param name="dir">The way the ramp faces: south unturned, when it climbs north.</param>
    /// <param name="local">The point inside the ramp's tile, 0 to 1 each way.</param>
    /// <param name="slow">How much of the ramp's slowdown counts: 1 in the middle of the slope, 0 off it.</param>
    /// <returns>The height, in levels.</returns>
    public static float Height(CFZLevelHighGroundComponent ramp, Direction dir, Vector2 local, out float slow)
    {
        slow = 0f;
        if (ramp.HeightCurve.Count == 1)
            return ramp.HeightCurve[0];

        // How far the point is from the low side, and for a corner also from the low side a quarter turn on.
        var (far, across) = dir switch
        {
            Direction.East => (1f - local.X, local.Y),
            Direction.West => (local.X, 1f - local.Y),
            Direction.North => (1f - local.Y, 1f - local.X),
            _ => (local.Y, local.X),
        };

        var height = Along(ramp, far, out slow);
        if (!ramp.Corner)
            return height;

        // Each side of a corner is as high as the straight ramp that meets it there: the outside of a bend is the lower
        // of its two slopes, the inside the higher.
        var other = Along(ramp, across, out var otherSlow);
        if (ramp.Inner ? other <= height : other >= height)
            return height;

        slow = otherSlow;
        return other;
    }

    private static float Along(CFZLevelHighGroundComponent ramp, float far, out float slow)
    {
        var eased = Ease((far - ramp.Foot) / (ramp.Head - ramp.Foot));
        var middle = (ramp.Foot + ramp.Head) / 2f;
        slow = far < middle
            ? Ease((far - ramp.Foot) / (middle - ramp.Foot))
            : 1f - Ease((far - middle) / (ramp.Head + SlowTop - middle));

        // The curve runs from the high side to the low one.
        var curve = ramp.HeightCurve;
        var at = (1f - eased) * (curve.Count - 1);
        var index = Math.Min((int) at, curve.Count - 2);
        return MathHelper.Lerp(curve[index], curve[index + 1], at - index);
    }

    /// <summary>0 to 1, starting and ending gently.</summary>
    private static float Ease(float part)
    {
        part = Math.Clamp(part, 0f, 1f);
        return part * part * (3f - 2f * part);
    }
}
