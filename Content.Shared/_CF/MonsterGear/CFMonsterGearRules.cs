namespace Content.Shared.CF.MonsterGear;

/// <summary>
/// The numbers of refining, after Battlezoo Bestiary's monster parts. An item, and each power in it, has the level its
/// parts add up to. They are the prices of the runes that give the same, so neither way is cheaper.
/// </summary>
public static class CFMonsterGearRules
{
    /// <summary>The game stops at level 10.</summary>
    public const int MaxLevel = 10;

    /// <summary>What someone without training in Crafting gets out of the parts, in percent.</summary>
    public const int UntrainedPercent = 75;

    public const int SalvagePercent = 50;

    /// <summary>Total copper by level, from level 1.</summary>
    private static readonly int[] Costs =
    {
        2_000, 3_500, 6_000, 10_000, 16_000, 25_000, 36_000, 50_000, 70_000, 100_000,
    };

    /// <summary>All the copper an item or a power of this level has in it.</summary>
    public static int Cost(int level)
    {
        return level <= 0 ? 0 : Costs[Math.Min(level, MaxLevel) - 1];
    }

    public static int LevelOf(int copper)
    {
        var level = 0;
        while (level < MaxLevel && copper >= Costs[level])
        {
            level++;
        }

        return level;
    }

    public static int WeaponPotency(int level) => level >= 10 ? 2 : level >= 2 ? 1 : 0;

    public static int Striking(int level) => level >= 4 ? 1 : 0;

    public static int ArmorPotency(int level) => level >= 5 ? 1 : 0;

    public static int Resilient(int level) => level >= 8 ? 1 : 0;

    /// <summary>How many powers an item holds: as many as its potency.</summary>
    public static int Slots(CFGearKind kind, int level) => kind == CFGearKind.Weapon ? WeaponPotency(level) : ArmorPotency(level);

    /// <summary>What an armor power resists: half its level, at least 1.</summary>
    public static int Resistance(int level) => level <= 0 ? 0 : Math.Max(1, level / 2);

    /// <summary>The next level that gives a refined item something new, or 0.</summary>
    public static int NextGain(CFGearKind kind, int level)
    {
        foreach (var at in kind == CFGearKind.Weapon ? WeaponGains : ArmorGains)
        {
            if (at > level)
                return at;
        }

        return 0;
    }

    private static readonly int[] WeaponGains = { 2, 4, 10 };
    private static readonly int[] ArmorGains = { 5, 8 };
}
