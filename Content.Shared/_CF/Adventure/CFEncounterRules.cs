using Content.Shared.CF.Character;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Templates;

namespace Content.Shared.CF.Adventure;

/// <summary>GM Core threat levels for an encounter.</summary>
public enum CFThreat : byte
{
    Low,
    Moderate,
    Severe,
    Extreme,

    // Last, so the numbers stored in prototypes and the treasure table's columns do not move.
    Trivial,
}

/// <summary>
/// GM Core's encounter budget (Remaster, "Building Encounters") and Treasure by Encounter tables. A creature's cost is
/// <see cref="CFExperienceAwards.TryAdversary"/>: 10 XP at party level - 4 up to 160 XP at party level + 4.
/// </summary>
public static class CFEncounterRules
{
    /// <summary>The XP budget assumes four characters.</summary>
    public const int BaseParty = 4;

    /// <summary>
    /// The highest a creature may stand above the party in a Trivial, Low or Moderate encounter. Creatures of party
    /// level + 3 and + 4 are kept for Severe and Extreme ones, the boss rooms, whatever the party's size.
    /// </summary>
    public const int MaxRelativeInStandardRoom = 2;

    /// <summary>A party this small gets weak creatures where its pool has nothing at or below its level.</summary>
    public const int SmallParty = 2;

    /// <summary>Gold pieces by party level 1 to 20: low, moderate, severe, extreme.</summary>
    private static readonly int[,] TreasureGold =
    {
        { 13, 18, 26, 35 },
        { 23, 30, 45, 60 },
        { 38, 50, 75, 100 },
        { 65, 85, 130, 170 },
        { 100, 135, 200, 270 },
        { 150, 200, 300, 400 },
        { 220, 290, 440, 580 },
        { 300, 400, 600, 800 },
        { 430, 570, 860, 1140 },
        { 600, 800, 1200, 1600 },
        { 865, 1150, 1725, 2300 },
        { 1250, 1650, 2475, 3300 },
        { 1875, 2500, 3750, 5000 },
        { 2750, 3650, 5500, 7300 },
        { 4100, 5450, 8200, 10900 },
        { 6200, 8250, 12400, 16500 },
        { 9600, 12800, 19200, 25600 },
        { 15600, 20800, 31200, 41600 },
        { 26600, 35500, 53250, 71000 },
        { 36800, 49000, 73500, 98000 },
    };

    /// <summary>
    /// XP to spend on an encounter: trivial 40, low 60, moderate 80, severe 120, extreme 160 for four characters, and
    /// 10, 15, 20, 30 or 40 more or less for each character above or below four. Never below one character's share.
    /// </summary>
    public static int Budget(CFThreat threat, int partySize)
    {
        var (budget, adjustment) = threat switch
        {
            CFThreat.Trivial => (40, 10),
            CFThreat.Low => (60, 15),
            CFThreat.Moderate => (80, 20),
            CFThreat.Severe => (120, 30),
            _ => (160, 40),
        };

        return Math.Max(adjustment, budget + adjustment * (partySize - BaseParty));
    }

    /// <summary>Whether a threat is kept for a boss room: severe or extreme.</summary>
    public static bool IsBossThreat(CFThreat threat)
    {
        return threat is CFThreat.Severe or CFThreat.Extreme;
    }

    /// <summary>The threat an ordinary room may hold: a severe or extreme one is lowered to moderate.</summary>
    public static CFThreat StandardRoom(CFThreat threat)
    {
        return IsBossThreat(threat) ? CFThreat.Moderate : threat;
    }

    /// <summary>
    /// The index of the hardest threat in a list (by budget; the last of equals), or -1 for an empty list. The site's
    /// deepest room takes it.
    /// </summary>
    public static int Hardest(IReadOnlyList<CFThreat> threats)
    {
        var best = -1;
        for (var i = 0; i < threats.Count; i++)
        {
            if (best < 0 || Budget(threats[i], BaseParty) >= Budget(threats[best], BaseParty))
                best = i;
        }

        return best;
    }

    /// <summary>How far above the party a creature may stand in an encounter of this threat.</summary>
    public static int MaxRelative(CFThreat threat)
    {
        return threat is CFThreat.Severe or CFThreat.Extreme
            ? CFExperienceAwards.MaxRelative
            : MaxRelativeInStandardRoom;
    }

    /// <summary>A party of this level or lower never meets a creature above party level + 2, not even a boss.</summary>
    public const int LowLevelGuard = 2;

    /// <summary>
    /// As <see cref="MaxRelative(CFThreat)"/>, and at party level <see cref="LowLevelGuard"/> or lower + 2 at most
    /// whatever the threat: a level 1 or 2 boss fight is a + 2 creature and its minions, never a + 3 or + 4 alone that
    /// kills a character with one critical hit.
    /// </summary>
    public static int MaxRelative(CFThreat threat, int partyLevel)
    {
        var max = MaxRelative(threat);
        return partyLevel <= LowLevelGuard ? Math.Min(max, MaxRelativeInStandardRoom) : max;
    }

    /// <summary>
    /// What a creature of <paramref name="level"/> costs a party of <paramref name="partyLevel"/>, with the weak
    /// adjustment when <paramref name="weak"/> (a level lower, two from level 1: <see cref="CFTemplateRules.LevelStep"/>). False and 0 outside party level - 4 to + 4.
    /// </summary>
    public static bool TryCost(int level, int partyLevel, bool weak, out int xp)
    {
        return CFExperienceAwards.TryAdversary(Weakened(level, weak) - partyLevel, out xp) && xp > 0;
    }

    /// <summary>
    /// What a creature counts against a budget whatever its level: as <see cref="TryCost"/>, with one more than 4 levels
    /// above the party counted as the +4 cost and one more than 4 below as nothing. For creatures a quest names, which
    /// must appear whether or not they fit.
    /// </summary>
    public static int Cost(int level, int partyLevel, bool weak)
    {
        return CFExperienceAwards.CreatureXp(Weakened(level, weak) - partyLevel);
    }

    /// <summary>The level a creature counts as, weak or not.</summary>
    public static int Weakened(int level, bool weak)
    {
        return weak ? level + CFTemplateRules.LevelStep(CFTemplateAdjustment.Weak, level) : level;
    }

    /// <summary>The threat a quest's own fights are built to, by its tier: minor is low, moderate is moderate, major severe.</summary>
    public static CFThreat QuestThreat(CFQuestTier tier)
    {
        return tier switch
        {
            CFQuestTier.Minor => CFThreat.Low,
            CFQuestTier.Major => CFThreat.Severe,
            _ => CFThreat.Moderate,
        };
    }

    /// <summary>
    /// Fits a fixed group of creatures (a quest's quarry, an ambush, a wave) into <paramref name="budget"/>: makes the
    /// costliest weak, one at a time, until the group fits or all are weak. Returns which are weak and what the group
    /// then costs, which can still be over when even all weak it does not fit.
    /// </summary>
    public static (bool[] Weak, int Cost) WeakenToFit(IReadOnlyList<int> levels, int partyLevel, int budget)
    {
        var weak = new bool[levels.Count];
        var cost = 0;
        for (var i = 0; i < levels.Count; i++)
        {
            cost += Cost(levels[i], partyLevel, false);
        }

        while (cost > budget)
        {
            var best = -1;
            var bestSaving = 0;
            for (var i = 0; i < levels.Count; i++)
            {
                if (weak[i])
                    continue;

                var saving = Cost(levels[i], partyLevel, false) - Cost(levels[i], partyLevel, true);
                if (saving > bestSaving)
                {
                    best = i;
                    bestSaving = saving;
                }
            }

            if (best < 0)
                break;

            weak[best] = true;
            cost -= bestSaving;
        }

        return (weak, cost);
    }

    /// <summary>
    /// As <see cref="WeakenToFit"/>, then leaves out the costliest creatures still over the budget: for a group that
    /// may come smaller, such as an ambush or a wave. Returns which are kept, which are weak, and what is kept costs.
    /// </summary>
    public static (bool[] Keep, bool[] Weak, int Cost) TrimToFit(IReadOnlyList<int> levels, int partyLevel, int budget)
    {
        var (weak, cost) = WeakenToFit(levels, partyLevel, budget);
        var keep = new bool[levels.Count];
        Array.Fill(keep, true);

        while (cost > budget)
        {
            var worst = -1;
            var worstCost = -1;
            for (var i = 0; i < levels.Count; i++)
            {
                var each = Cost(levels[i], partyLevel, weak[i]);
                if (keep[i] && each > worstCost)
                {
                    worst = i;
                    worstCost = each;
                }
            }

            if (worst < 0)
                break;

            keep[worst] = false;
            cost -= worstCost;
        }

        return (keep, weak, cost);
    }

    /// <summary>The encounter's treasure in copper, for a party of this level. A trivial one carries the low treasure.</summary>
    public static int TreasureCopper(int partyLevel, CFThreat threat)
    {
        var row = Math.Clamp(partyLevel, 1, TreasureGold.GetLength(0)) - 1;
        var column = threat == CFThreat.Trivial ? (int) CFThreat.Low : (int) threat;
        return TreasureGold[row, column] * CFCoins.CopperPerGold;
    }
}
