namespace Content.Server.CF.GOAP.Tactics;

/// <summary>One thing a creature can do in a turn. Each costs 1 action.</summary>
public enum CFGOAPTurnPart : byte
{
    Strike,
    Demoralize,
    Feint,
    RaiseShield,
    TakeCover,

    /// <summary>A spell, with its target and mode in <see cref="CFGOAPTurnOption.Cast"/>.</summary>
    Cast,

    /// <summary>An instant action of its own, the action entity in <see cref="CFGOAPTurnOption.Ability"/>.</summary>
    Ability,

    /// <summary>A shot with the ranged weapon in hand.</summary>
    Shoot,

    /// <summary>A Step away from whoever has it in reach.</summary>
    Step,

    /// <summary>A walk to the tile in <see cref="CFGOAPTurnOption.Spot"/>, with more cover from the target.</summary>
    Stride,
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
/// <paramref name="First"/> parts only open a turn, as a Step out of reach. <paramref name="NeedsShotAfter"/> parts are
/// worth nothing without a shot later or once an attack is made, as a walk to cover. A <paramref name="Once"/> part with a <paramref name="Cost"/>
/// of 0 takes no action. <paramref name="Spot"/> is where a Stride goes.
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
    EntityUid? Ability = null,
    bool First = false,
    bool NeedsShotAfter = false,
    System.Numerics.Vector2? Spot = null,
    bool CastFromCover = false)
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
            var cost = CostOf(options[i]);
            if (cost > left
                || options[i].Once && current.Contains(i)
                || options[i].First && current.Count > 0
                || options[i].Slot && HasSlotPart(options, current))
                continue;

            current.Add(i);
            Search(left - cost, stage, options, current, best, ref bestScore);
            current.RemoveAt(current.Count - 1);
        }
    }

    /// <summary>The actions a part takes: none for a free one, at least 1 for any other.</summary>
    public static int CostOf(CFGOAPTurnOption option)
    {
        return option.Cost <= 0 && option.Once ? 0 : Math.Max(1, option.Cost);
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
        var attacked = false;
        var stepped = false;
        var shot = false;
        for (var i = 0; i < sequence.Count; i++)
        {
            var option = options[sequence[i]];

            // A Step leaves the foe's reach, so a Strike after it would swing at nothing.
            if (stepped && option.Part == CFGOAPTurnPart.Strike)
                return 0f;

            // Take Cover finishes a volley. It must not replace the only shot.
            if (option.Part == CFGOAPTurnPart.TakeCover && !shot)
                return 0f;

            shot |= option.Part == CFGOAPTurnPart.Shoot;
            stepped |= option.Part == CFGOAPTurnPart.Step;
            var value = option.ValueAt(stage);
            if (option.NeedsStrikeAfter)
                value *= NextStrikeShare(options, sequence, i, stage);

            // A caster walks to cover immediately before the spell that fits the new range.
            if (option.NeedsShotAfter && (attacked || !ShotAfter(options, sequence, i)
                && !(option.Part == CFGOAPTurnPart.Stride && i + 1 < sequence.Count && options[sequence[i + 1]].CastFromCover)))
                return 0f;

            if (value <= 0f)
                return 0f;

            total += value;
            if (option.Attack)
            {
                stage = Math.Min(stage + 1, 2);
                attacked = true;
            }
        }

        return total;
    }

    private static bool ShotAfter(IReadOnlyList<CFGOAPTurnOption> options, List<int> sequence, int from)
    {
        for (var i = from + 1; i < sequence.Count; i++)
        {
            if (options[sequence[i]].Part == CFGOAPTurnPart.Shoot)
                return true;
        }

        return false;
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
