namespace Content.Shared.CF.Adventure;

/// <summary>Which ceiling a dungeon's encounters climb to: a standard dungeon's core is severe, a mega dungeon's extreme.</summary>
public enum CFDungeonKind : byte
{
    Standard,
    Mega,
}

/// <summary>
/// Where one floor sits in a voyage's descent, so its encounters can be paced: <see cref="Floor"/> 0 is the first the
/// party walks into (a mega dungeon's first ground stage), <see cref="Floors"/> how many there are in all, the deepest
/// holding the core. Only voyage adventures are paced; a site built without one keeps its own list of threats.
/// </summary>
public readonly record struct CFDungeonPacing(CFDungeonKind Kind, int Floor, int Floors, CFMuster? Muster = null);

/// <summary>
/// One encounter of a floor: its threat (for treasure and how strong a creature may be), the XP the party's size gives
/// it, whether it is a quiet room (no fight, only traps or treasure), whether it is the core's, and whether it came from
/// pacing (a paced list is already capped, so a severe room on a mega dungeon's deep floor stays severe).
/// </summary>
public readonly record struct CFEncounterSlot(CFThreat Threat, int Budget, bool Quiet = false, bool Core = false, bool Paced = false,
    int Base = 0, CFDungeonKind Kind = CFDungeonKind.Standard)
{
    /// <summary>The XP this encounter has for a party of another size than it was made for.</summary>
    public int BudgetFor(int partySize)
    {
        return Paced
            ? Math.Min(CFEncounterPacing.Scale(Base, partySize), CFEncounterPacing.Ceiling(Kind, partySize))
            : CFEncounterRules.Budget(Threat, partySize);
    }
}

/// <summary>
/// Spreads a voyage's encounter budgets across its floors and toward the core, on GM Core's tables. Progress is 0 at
/// the first room the party meets and 1 at the core:
/// <list type="bullet">
/// <item>up to 0.35, trivial to low, 40 to 60 XP;</item>
/// <item>up to 0.70, low to moderate, 60 to 80 XP;</item>
/// <item>beyond, 80 to 100 XP in a standard dungeon, a severe 120 XP in a mega dungeon;</item>
/// <item>the core, a severe 120 XP in a standard dungeon, an extreme 160 XP in a mega dungeon.</item>
/// </list>
/// Each is for four characters; GM Core's step for one more or one fewer is always a quarter of the base, so a party of
/// any size gets base × size / 4. Nothing goes past the dungeon's ceiling for its party size.
/// </summary>
public static class CFEncounterPacing
{
    /// <summary>A standard dungeon's core, and the most any of its rooms holds: severe.</summary>
    public const int StandardCore = 120;

    /// <summary>A mega dungeon's core, the boss's own fight: extreme.</summary>
    public const int MegaCore = 160;

    /// <summary>What a mega dungeon's deep floors hold, guarding the way to the core: severe.</summary>
    public const int MegaDeep = 120;

    /// <summary>The share of a floor's rooms, the core's aside, left with no fight: only traps or treasure.</summary>
    public const double QuietFraction = 0.25;

    /// <summary>How far through the whole descent room <paramref name="room"/> of <paramref name="rooms"/> on a floor is.</summary>
    public static double Progress(int floor, int floors, int room, int rooms)
    {
        if (floors <= 0 || rooms <= 0)
            return 1;

        return Math.Clamp((floor + (room + 1) / (double) rooms) / floors, 0, 1);
    }

    /// <summary>The XP of an encounter this far through, for four characters, rounded to 5.</summary>
    public static int BaseBudget(double progress, CFDungeonKind kind, bool core)
    {
        if (core)
            return kind == CFDungeonKind.Mega ? MegaCore : StandardCore;

        var p = Math.Clamp(progress, 0, 1);
        double xp;
        if (p <= 0.35)
            xp = Lerp(40, 60, p / 0.35);
        else if (p <= 0.70)
            xp = Lerp(60, 80, (p - 0.35) / 0.35);
        else if (kind == CFDungeonKind.Mega)
            xp = MegaDeep;
        else
            xp = Lerp(80, 100, Math.Min(1, (p - 0.70) / 0.25));

        return (int) Math.Round(xp / 5, MidpointRounding.AwayFromZero) * 5;
    }

    /// <summary>A budget for four scaled to <paramref name="partySize"/>: a quarter of it for each character, at least one's.</summary>
    public static int Scale(int baseXp, int partySize)
    {
        return Math.Max(baseXp / 4, (int) Math.Round(baseXp * Math.Max(1, partySize) / 4.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>The most any encounter of the dungeon holds for this party: severe for a standard one, extreme for a mega one.</summary>
    public static int Ceiling(CFDungeonKind kind, int partySize)
    {
        return Scale(kind == CFDungeonKind.Mega ? MegaCore : StandardCore, partySize);
    }

    /// <summary>The GM Core threat a budget for four falls in.</summary>
    public static CFThreat ThreatOf(int baseXp)
    {
        return baseXp switch
        {
            >= 160 => CFThreat.Extreme,
            >= 120 => CFThreat.Severe,
            >= 80 => CFThreat.Moderate,
            >= 60 => CFThreat.Low,
            _ => CFThreat.Trivial,
        };
    }

    /// <summary>
    /// Whether room <paramref name="room"/> of a floor's <paramref name="rooms"/> is quiet: of the rooms before the last,
    /// <see cref="QuietFraction"/> (rounded) are, spread evenly so the last of them sits just before the floor's last
    /// fight. The last room never is.
    /// </summary>
    public static bool IsQuiet(int room, int rooms)
    {
        var before = rooms - 1;
        if (room < 0 || room >= before)
            return false;

        var quiet = (int) Math.Round(before * QuietFraction, MidpointRounding.AwayFromZero);
        return (room + 1) * quiet / before > room * quiet / before;
    }

    /// <summary>
    /// A floor's encounters. Without <paramref name="pacing"/>, the threats as they are, each at its GM Core budget. With
    /// it, the same number of rooms, each at its place on the curve, every so often a quiet one, and the core (the last
    /// room of the deepest floor) at the dungeon's ceiling.
    /// </summary>
    public static List<CFEncounterSlot> Slots(IReadOnlyList<CFThreat> threats, int partySize, CFDungeonPacing? pacing)
    {
        var slots = new List<CFEncounterSlot>(threats.Count);
        if (pacing is not { } pace)
        {
            foreach (var threat in threats)
            {
                slots.Add(new CFEncounterSlot(threat, CFEncounterRules.Budget(threat, partySize)));
            }

            return slots;
        }

        var rooms = threats.Count;
        var ceiling = Ceiling(pace.Kind, partySize);
        for (var i = 0; i < rooms; i++)
        {
            var core = pace.Floor >= pace.Floors - 1 && i == rooms - 1;
            var baseXp = BaseBudget(Progress(pace.Floor, pace.Floors, i, rooms), pace.Kind, core);
            var budget = Math.Min(Scale(baseXp, partySize), ceiling);
            slots.Add(new CFEncounterSlot(ThreatOf(baseXp), budget, IsQuiet(i, rooms) && !core, core, true, baseXp, pace.Kind));
        }

        return slots;
    }

    private static double Lerp(double from, double to, double t)
    {
        return from + (to - from) * Math.Clamp(t, 0, 1);
    }
}
