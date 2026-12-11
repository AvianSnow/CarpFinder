namespace Content.Shared.CF.Phylactery;

/// <summary>
/// The numbers of a Phylactery: the fee taken from a deposit, and Soul Decay, which takes more of what is banked
/// each day it is left: 1% the first day, 2% the second, until the timer is restored. It has no game
/// state, so the window and the server work out the same answers.
/// </summary>
public static class CFPhylacteryRules
{
    /// <summary>A tenth of every deposit is lost.</summary>
    public const double DepositKept = 0.90;

    /// <summary>
    /// Soul Decay takes this many hundredths more each period: 1 for the first, 2 for the second, and so on, until
    /// the timer is restored or the vault is emptied.
    /// </summary>
    public const int DecayStepPercent = 1;

    /// <summary>How long a vault lasts before Soul Decay next takes from it.</summary>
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

    /// <summary>
    /// The hundredths Soul Decay takes at the end of the period a vault is in: 1 in the first period since its timer
    /// was last restored, 2 in the second, and never more than all of it.
    /// </summary>
    public static int NextPercent(DateTime timerResetUtc, DateTime lastProcessedUtc)
    {
        var taken = PeriodsDue(timerResetUtc, lastProcessedUtc);
        return (int) Math.Min(100L, ((long) taken + 1) * DecayStepPercent);
    }

    /// <summary>
    /// <paramref name="amount"/> after <paramref name="periods"/> periods of Soul Decay, the first of them taking
    /// <paramref name="firstPercent"/> hundredths and each one after a step more, rounded down each time.
    /// </summary>
    public static long Decayed(long amount, int firstPercent, int periods)
    {
        long percent = firstPercent;
        for (var i = 0; i < periods && amount > 0; i++)
        {
            var kept = 100 - Math.Clamp(percent, 0, 100);
            amount = amount / 100 * kept + amount % 100 * kept / 100;
            percent += DecayStepPercent;
        }

        return Math.Max(0, amount);
    }

    /// <summary>
    /// Works out the Soul Decay a vault owes. Nothing runs on a timer: this is called whenever the vault is read or
    /// written, and takes each whole period since it was last called, at the rate that period had reached. The part
    /// of a period left over is kept, so the countdown carries on from where it was.
    /// </summary>
    /// <returns>True if anything changed.</returns>
    public static bool ApplyLazyDecay(ref long xp, ref long copper, ref DateTime lastProcessedUtc, DateTime timerResetUtc, DateTime nowUtc)
    {
        var periods = PeriodsDue(lastProcessedUtc, nowUtc);
        if (periods <= 0)
            return false;

        var first = NextPercent(timerResetUtc, lastProcessedUtc);
        xp = Decayed(xp, first, periods);
        copper = Decayed(copper, first, periods);
        lastProcessedUtc += TimeSpan.FromTicks(DecayPeriod.Ticks * periods);
        return true;
    }

    /// <summary>How long until Soul Decay next takes from the vault.</summary>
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
