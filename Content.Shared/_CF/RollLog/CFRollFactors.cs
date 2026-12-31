using Content.Shared.CF.Checks;

namespace Content.Shared.CF.RollLog;

/// <summary>
/// A passing bonus or penalty that was part of one roll: frightened, Bless, flanking, cover. What a creature always has
/// (proficiency, attributes, runes, feats) and the multiple attack penalty are not factors.
/// </summary>
/// <param name="Label">What it is called, already worded.</param>
/// <param name="Value">What it added to the roll, or to the DC with <paramref name="OnDc"/>. Negative for a penalty.</param>
/// <param name="By">Who gave it, for a spell or an aura of someone's.</param>
public readonly record struct CFRollFactor(string Label, int Value, bool OnDc = false, EntityUid? By = null)
{
    /// <summary>How far it moved the roll toward success.</summary>
    public int Help => OnDc ? -Value : Value;
}

/// <summary>Factors that all pulled one way and changed the result between them.</summary>
public sealed class CFRollSwing
{
    /// <summary>Without any one of these the result would have been different.</summary>
    public readonly List<CFRollFactor> Needed = new();

    /// <summary>These only made the difference together with others, none of them by itself.</summary>
    public readonly List<CFRollFactor> Helped = new();

    /// <summary>The result without them.</summary>
    public CFDegree From;
}

/// <summary>
/// Which factors changed the result of a roll. The idea and its two strengths are the Foundry VTT module "PF2e Modifiers
/// Matter" by shemetz. The code is ours.
/// </summary>
public static class CFRollFactors
{
    /// <param name="helping">True for what pulled toward success, false for what pulled away from it.</param>
    /// <param name="attack">For an attack a critical miss is only a miss.</param>
    /// <returns>Null when they changed nothing.</returns>
    public static CFRollSwing? Judge(int d20, int modifier, int dc, List<CFRollFactor> factors, bool helping, bool attack)
    {
        var actual = Degree(d20, modifier, dc, attack);
        var swing = new CFRollSwing();
        var others = new List<CFRollFactor>();
        foreach (var factor in factors)
        {
            if (factor.Help == 0 || factor.Help > 0 != helping)
                continue;

            if (Degree(d20, modifier - factor.Help, dc, attack) != actual)
                swing.Needed.Add(factor);
            else
                others.Add(factor);
        }

        // The rest matter only if the result would have changed without all of them at once.
        var rest = Sum(others);
        if (others.Count > 1 && Degree(d20, modifier - rest, dc, attack) != actual)
            swing.Helped.AddRange(others);

        if (swing.Needed.Count == 0 && swing.Helped.Count == 0)
            return null;

        swing.From = Degree(d20, modifier - Sum(swing.Needed) - Sum(swing.Helped), dc, attack);
        return swing;
    }

    private static CFDegree Degree(int d20, int modifier, int dc, bool attack)
    {
        var degree = CFDegrees.DegreeOfSuccess(d20, modifier, dc);
        return attack && degree == CFDegree.CriticalFailure ? CFDegree.Failure : degree;
    }

    private static int Sum(List<CFRollFactor> factors)
    {
        var sum = 0;
        foreach (var factor in factors)
        {
            sum += factor.Help;
        }

        return sum;
    }
}
