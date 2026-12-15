namespace Content.Shared.CF.Character;

/// <summary>How an accomplishment ranks, after the Player Core's XP awards.</summary>
public enum CFQuestTier : byte
{
    Minor,
    Moderate,
    Major,
}

/// <summary>How XP shrinks for a party larger than the baseline (<c>cf.xp_party_scaling</c>).</summary>
public enum CFPartyScaling : byte
{
    /// <summary>Every character gets the whole award, however many share it.</summary>
    None,

    /// <summary>
    /// Player Core's rule: XP is awarded as if the party had the baseline number of characters, so each gets
    /// baseline / size of it.
    /// </summary>
    Pf2e,

    /// <summary>A flat share off for each character above the baseline, down to a floor.</summary>
    Flat,
}

/// <summary>
/// Carpfinder medium-advancement awards, per character. The tables assume a party of four, the Player Core's
/// baseline; <see cref="PartySizeMultiplier"/> scales them for a larger one.
/// </summary>
public static class CFExperienceAwards
{
    /// <summary>The relative levels the tables cover.</summary>
    public const int MinRelative = -4;

    public const int MaxRelative = 4;

    /// <summary>A creature of the party's level is worth this much.</summary>
    public const int EvenLevelCreature = 40;

    public static bool TryAccomplishment(string name, out int xp)
    {
        if (Enum.TryParse<CFQuestTier>(name, ignoreCase: true, out var tier))
        {
            xp = Accomplishment(tier);
            return true;
        }

        xp = 0;
        return false;
    }

    /// <summary>Player Core's accomplishment XP times ten: minor 100, moderate 300, major 800.</summary>
    public static int Accomplishment(CFQuestTier tier)
    {
        return tier switch
        {
            CFQuestTier.Minor => 100,
            CFQuestTier.Major => 800,
            _ => 300,
        };
    }

    /// <summary>
    /// Creature XP by how far its level sits from the party level. Range is -4 through +4: outside it this is false
    /// and 0, which encounter building reads as "not a fit". Awards use <see cref="CreatureXp"/>.
    /// </summary>
    public static bool TryAdversary(int relativeLevel, out int xp)
    {
        xp = relativeLevel switch
        {
            -4 => 10,
            -3 => 15,
            -2 => 20,
            -1 => 30,
            0 => 40,
            1 => 60,
            2 => 80,
            3 => 120,
            4 => 160,
            _ => 0,
        };
        return relativeLevel is >= MinRelative and <= MaxRelative;
    }

    /// <summary>
    /// XP for defeating a creature. One more than 4 levels below the party is trivial and worth nothing, as in the
    /// rules; one more than 4 above is worth the +4 award.
    /// </summary>
    public static int CreatureXp(int relativeLevel)
    {
        TryAdversary(Math.Min(relativeLevel, MaxRelative), out var xp);
        return xp;
    }

    /// <summary>XP for overcoming a hazard, clamped as <see cref="CreatureXp"/>.</summary>
    public static int HazardXp(bool complex, int relativeLevel)
    {
        TryHazard(complex, Math.Min(relativeLevel, MaxRelative), out var xp);
        return xp;
    }

    /// <summary>
    /// Quest XP: the tier's award, scaled by the quest's level against the party's as the creature table scales,
    /// so a moderate quest of the party's level is 300, one 2 above 600 and one 2 below 150. Clamped at -4 and +4: an
    /// easy quest still pays something, unlike a trivial creature.
    /// </summary>
    public static int QuestXp(CFQuestTier tier, int relativeLevel)
    {
        var clamped = Math.Clamp(relativeLevel, MinRelative, MaxRelative);
        TryAdversary(clamped, out var creature);
        return Math.Max(1, (int) Math.Round(Accomplishment(tier) * creature / (double) EvenLevelCreature,
            MidpointRounding.AwayFromZero));
    }

    /// <summary>Hazard XP for the same relative levels. A complex hazard matches a creature. A simple hazard is lower.</summary>
    public static bool TryHazard(bool complex, int relativeLevel, out int xp)
    {
        if (complex)
            return TryAdversary(relativeLevel, out xp);

        xp = relativeLevel switch
        {
            -4 => 20,
            -3 => 30,
            -2 => 40,
            -1 => 60,
            0 => 80,
            1 => 120,
            2 => 160,
            3 => 240,
            4 => 320,
            _ => 0,
        };
        return relativeLevel is >= MinRelative and <= MaxRelative;
    }

    /// <summary>
    /// What share of an award each character gets in a party of <paramref name="size"/>. At or below
    /// <paramref name="baseline"/> it is all of it: a small party is not paid more. Above it, <see cref="CFPartyScaling.Pf2e"/>
    /// is baseline / size (5 get 80%, 6 get 67%, 8 get 50%), and <see cref="CFPartyScaling.Flat"/> takes
    /// <paramref name="flatPercent"/> off for each extra character. Neither goes below <paramref name="minPercent"/>.
    /// </summary>
    public static double PartySizeMultiplier(int size, CFPartyScaling scaling, int baseline = 4,
        double flatPercent = 20, double minPercent = 10)
    {
        baseline = Math.Max(1, baseline);
        if (scaling == CFPartyScaling.None || size <= baseline)
            return 1;

        var multiplier = scaling == CFPartyScaling.Flat
            ? 1 - flatPercent / 100 * (size - baseline)
            : baseline / (double) size;

        return Math.Clamp(multiplier, Math.Clamp(minPercent / 100, 0, 1), 1);
    }

    /// <summary>An award after its party share, rounded. Anything worth something stays worth at least 1.</summary>
    public static int Scale(int xp, double multiplier)
    {
        if (xp <= 0)
            return 0;

        return Math.Max(1, (int) Math.Round(xp * multiplier, MidpointRounding.AwayFromZero));
    }

    /// <summary>Reads <c>cf.xp_party_scaling</c>. Anything it does not know is the Player Core's rule.</summary>
    public static CFPartyScaling ParseScaling(string value)
    {
        return Enum.TryParse<CFPartyScaling>(value, ignoreCase: true, out var scaling) ? scaling : CFPartyScaling.Pf2e;
    }
}
