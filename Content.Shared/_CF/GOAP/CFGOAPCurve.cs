namespace Content.Shared.CF.GOAP;

public enum CFGOAPCurveKind : byte
{
    /// <summary><c>slope * (x - xShift) + yShift</c>.</summary>
    Linear,

    /// <summary><c>slope * (x - xShift) ^ exponent + yShift</c>.</summary>
    Quadratic,

    /// <summary>Flat at first and steep at the end: <c>(e^(exponent x) - 1) / (e^exponent - 1)</c>, scaled and shifted.</summary>
    Exponential,

    /// <summary>An S, half way at the middle, steeper with a larger exponent.</summary>
    Logistic,

    /// <summary><c>slope</c> from <c>xShift</c> on, <c>yShift</c> below it.</summary>
    Step,
}

/// <summary>
/// A response curve: turns something a creature can tell about a target, from 0 to 1, into how much it counts, from 0
/// to 1. Both ends are clamped.
/// </summary>
[DataDefinition]
public sealed partial class CFGOAPCurve
{
    [DataField]
    public CFGOAPCurveKind Kind = CFGOAPCurveKind.Linear;

    [DataField]
    public float Slope = 1f;

    [DataField]
    public float Exponent = 2f;

    [DataField]
    public float XShift;

    [DataField]
    public float YShift;

    public float Evaluate(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        var y = Kind switch
        {
            CFGOAPCurveKind.Linear => Slope * (x - XShift) + YShift,
            CFGOAPCurveKind.Quadratic => Slope * MathF.Pow(MathF.Max(0f, x - XShift), Exponent) + YShift,
            CFGOAPCurveKind.Exponential => Slope * Exponential(x - XShift) + YShift,
            CFGOAPCurveKind.Logistic => Slope / (1f + MathF.Exp(-Exponent * 5f * (x - 0.5f - XShift))) + YShift,
            CFGOAPCurveKind.Step => x >= XShift ? Slope : YShift,
            _ => x,
        };

        return Math.Clamp(y, 0f, 1f);
    }

    private float Exponential(float x)
    {
        return MathF.Abs(Exponent) < 0.0001f ? x : (MathF.Exp(Exponent * x) - 1f) / (MathF.Exp(Exponent) - 1f);
    }
}
