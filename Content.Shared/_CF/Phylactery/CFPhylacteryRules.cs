namespace Content.Shared.CF.Phylactery;

/// <summary>
/// The numbers of a Phylactery: the fee taken from a deposit, and how what is banked wastes away. It has no game
/// state, so the window and the server work out the same answers.
/// </summary>
public static class CFPhylacteryRules
{
    /// <summary>A tenth of every deposit is lost.</summary>
    public const double DepositKept = 0.90;

    /// <summary>What is banked loses a hundredth each period.</summary>
    public const double DecayKept = 0.99;

    /// <summary>How long a vault lasts before it next loses a hundredth.</summary>
    public static readonly TimeSpan DecayPeriod = TimeSpan.FromHours(24);

    /// <summary>What a deposit of <paramref name="amount"/> adds to the vault, after the fee.</summary>
    public static long AfterFee(long amount)
    {
        return amount <= 0 ? 0 : (long) Math.Floor(amount * DepositKept);
    }

    /// <summary>What the fee takes from a deposit of <paramref name="amount"/>.</summary>
    public static long Fee(long amount)
    {
        return amount <= 0 ? 0 : amount - AfterFee(amount);
    }

    /// <summary>How many whole periods have passed since decay was last worked out.</summary>
    public static int PeriodsDue(DateTime lastProcessedUtc, DateTime nowUtc)
    {
        if (nowUtc <= lastProcessedUtc)
            return 0;

        var periods = (nowUtc - lastProcessedUtc).Ticks / DecayPeriod.Ticks;
        return (int) Math.Min(periods, int.MaxValue);
    }

    /// <summary><paramref name="amount"/> after losing a hundredth <paramref name="periods"/> times, rounded down each time.</summary>
    public static long Decayed(long amount, int periods)
    {
        for (var i = 0; i < periods && amount > 0; i++)
        {
            amount = (long) Math.Floor(amount * DecayKept);
        }

        return Math.Max(0, amount);
    }

    /// <summary>
    /// Works out the decay a vault owes. Nothing runs on a timer: this is called whenever the vault is read or
    /// written, and takes a hundredth for each whole period since it was last called. The part of a period left over
    /// is kept, so the countdown carries on from where it was.
    /// </summary>
    /// <returns>True if anything changed.</returns>
    public static bool ApplyLazyDecay(ref long xp, ref long copper, ref DateTime lastProcessedUtc, DateTime nowUtc)
    {
        var periods = PeriodsDue(lastProcessedUtc, nowUtc);
        if (periods <= 0)
            return false;

        xp = Decayed(xp, periods);
        copper = Decayed(copper, periods);
        lastProcessedUtc += TimeSpan.FromTicks(DecayPeriod.Ticks * periods);
        return true;
    }

    /// <summary>How long until the vault next loses a hundredth.</summary>
    public static TimeSpan UntilDecay(DateTime lastProcessedUtc, DateTime nowUtc)
    {
        var left = lastProcessedUtc + DecayPeriod - nowUtc;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    /// <summary>All the XP a character has earned: 1000 for each level past the first, and what it has toward the next.</summary>
    public static int TotalXp(int level, int xp, int xpPerLevel)
    {
        return Math.Max(0, level - 1) * xpPerLevel + Math.Max(0, xp);
    }
}
