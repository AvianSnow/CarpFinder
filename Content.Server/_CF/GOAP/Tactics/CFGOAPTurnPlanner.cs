namespace Content.Server.CF.GOAP.Tactics;

/// <summary>One thing a creature can do in a turn. Each costs 1 action.</summary>
public enum CFGOAPTurnPart : byte
{
    Strike,
    Demoralize,
    Feint,
    RaiseShield,

    /// <summary>A spell, with its target and mode in <see cref="CFGOAPTurnOption.Cast"/>.</summary>
    Cast,

    /// <summary>An instant action of its own, the action entity in <see cref="CFGOAPTurnOption.Ability"/>.</summary>
    Ability,
}

/// <summary>
/// A part on offer, with what it is worth at each Multiple Attack Penalty stage it could be made at.
/// <paramref name="Attack"/> parts move the stage on. <paramref name="Once"/> parts are made at most once a turn.
/// <paramref name="NeedsStrikeAfter"/> parts are worth nothing without a Strike after them, as a Feint, and only as much
/// as that Strike is worth where it stands: their value is for helping a clean Strike.
/// <paramref name="Last"/> parts end the turn, as a shield raised once the swinging is done.
/// <paramref name="Cost"/> is in actions: a spell may take 2. A <paramref name="Cast"/> says which spell, at whom.
/// <paramref name="Slot"/> parts spend a spell slot or Focus Point: a turn has one at most, since a second might not be there.
/// An <paramref name="Ability"/> is the creature's own action that the part uses.
/// </summary>
public readonly record struct CFGOAPTurnOption(
    CFGOAPTurnPart Part,
    float Stage0,
    float Stage1,
    float Stage2,
    bool Attack = false,
    bool Once = false,
    bool NeedsStrikeAfter = false,
    bool Last = false,
    int Cost = 1,
    CFGOAPCastChoice? Cast = null,
    bool Slot = false,
    EntityUid? Ability = null)
{
    public float ValueAt(int stage)
    {
        return stage <= 0 ? Stage0 : stage == 1 ? Stage1 : Stage2;
    }
}

/// <summary>
/// Picks the best sequence of parts for one turn: every sequence up to the actions on hand, each part valued at the
/// stage of Multiple Attack Penalty it is made at. Plain arithmetic, so it is tested without a game.
/// </summary>
public static class CFGOAPTurnPlanner
{
    private const float Epsilon = 0.0001f;

    /// <summary>
    /// The best sequence of parts costing at most <paramref name="actions"/>, starting at MAP stage
    /// <paramref name="stage"/>, written to <paramref name="parts"/>. The highest total wins, and the shorter on a tie. False when nothing is
    /// worth doing.
    /// </summary>
    public static bool TryPlan(int actions, int stage, IReadOnlyList<CFGOAPTurnOption> options, List<CFGOAPTurnOption> parts, out float score)
    {
        parts.Clear();
        var best = new List<int>();
        var current = new List<int>();
        var bestScore = 0f;
        Search(Math.Max(0, actions), Math.Clamp(stage, 0, 2), options, current, best, ref bestScore);

        score = bestScore;
        foreach (var index in best)
        {
            parts.Add(options[index]);
        }

        return parts.Count > 0;
    }

    private static void Search(int left, int stage, IReadOnlyList<CFGOAPTurnOption> options, List<int> current, List<int> best, ref float bestScore)
    {
        if (current.Count > 0)
        {
            var value = Value(stage, options, current);
            if (value > bestScore + Epsilon
                || value > Epsilon && MathF.Abs(value - bestScore) <= Epsilon && current.Count < best.Count)
            {
                bestScore = value;
                best.Clear();
                best.AddRange(current);
            }

            if (options[current[^1]].Last)
                return;
        }

        if (left == 0)
            return;

        for (var i = 0; i < options.Count; i++)
        {
            var cost = Math.Max(1, options[i].Cost);
            if (cost > left || options[i].Once && current.Contains(i) || options[i].Slot && HasSlotPart(options, current))
                continue;

            current.Add(i);
            Search(left - cost, stage, options, current, best, ref bestScore);
            current.RemoveAt(current.Count - 1);
        }
    }

    private static bool HasSlotPart(IReadOnlyList<CFGOAPTurnOption> options, List<int> current)
    {
        foreach (var index in current)
        {
            if (options[index].Slot)
                return true;
        }

        return false;
    }

    /// <summary>What a sequence is worth, or nothing when any part of it is worth nothing where it stands.</summary>
    private static float Value(int stage, IReadOnlyList<CFGOAPTurnOption> options, List<int> sequence)
    {
        var total = 0f;
        for (var i = 0; i < sequence.Count; i++)
        {
            var option = options[sequence[i]];
            var value = option.ValueAt(stage);
            if (option.NeedsStrikeAfter)
                value *= NextStrikeShare(options, sequence, i, stage);

            if (value <= 0f)
                return 0f;

            total += value;
            if (option.Attack)
                stage = Math.Min(stage + 1, 2);
        }

        return total;
    }

    /// <summary>The next Strike after <paramref name="from"/>, as a share of a clean one, or 0 when none comes.</summary>
    private static float NextStrikeShare(IReadOnlyList<CFGOAPTurnOption> options, List<int> sequence, int from, int stage)
    {
        for (var i = from + 1; i < sequence.Count; i++)
        {
            var option = options[sequence[i]];
            if (option.Part == CFGOAPTurnPart.Strike)
                return option.Stage0 <= 0f ? 0f : option.ValueAt(stage) / option.Stage0;

            if (option.Attack)
                stage = Math.Min(stage + 1, 2);
        }

        return 0f;
    }
}
