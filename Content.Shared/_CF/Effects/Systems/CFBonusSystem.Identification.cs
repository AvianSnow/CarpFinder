using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Recall;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Effects;

public sealed partial class CFBonusSystem
{
    // Monster stat blocks encode immunity to a damage type as resistance 9999.
    private const int DamageImmunity = 9999;

    private int ResistanceAmount(EntityUid target, CFActiveResistance entry)
    {
        var amount = entry.Amount;
        var level = CompOrNull<CFCombatantComponent>(target)?.Level ?? 1;
        if (entry.HalfLevel)
            amount = Math.Max(amount, Math.Max(1, level / 2));

        if (entry.LevelWhileUnleashed && HasComp<CFUnleashedComponent>(target))
            amount = Math.Max(amount, level);

        return amount;
    }

    /// <summary>Innate damage defenses only. A passing spell or terrain bonus isn't part of a creature's identity.</summary>
    public string DescribeDefenses(EntityUid target, bool includeResistances = false)
    {
        return DescribeDefenses(target, includeResistances, false);
    }

    /// <summary>Owner-only snapshot. Recall Knowledge must not reveal temporary defenses.</summary>
    public string DescribeSheetDefenses(EntityUid target) => DescribeDefenses(target, true, true).Trim();

    /// <summary>The same innate defenses as <see cref="DescribeDefenses(EntityUid, bool)"/>, one entry each.</summary>
    public List<CFRecallDefense> Defenses(EntityUid target, bool includeResistances = false)
    {
        return Defenses(target, includeResistances, false);
    }

    /// <summary>The defenses as lines of text, each line beginning with a line break.</summary>
    public string FormatDefenses(List<CFRecallDefense> defenses, bool sheet = false)
    {
        var text = string.Empty;
        Append(CFRecallDefenseKind.Weakness, "cf-recall-weaknesses");
        Append(CFRecallDefenseKind.Resistance, sheet ? "cf-sheet-resistances" : "cf-recall-resistances");
        Append(CFRecallDefenseKind.Immunity, sheet ? "cf-sheet-immunities" : "cf-recall-immunities");
        return text;

        void Append(CFRecallDefenseKind kind, LocId key)
        {
            var list = new List<string>();
            foreach (var defense in defenses)
            {
                if (defense.Kind != kind)
                    continue;

                list.Add(kind == CFRecallDefenseKind.Immunity
                    ? defense.Label
                    : Loc.GetString("cf-recall-amount", ("type", defense.Label), ("amount", defense.Amount)));
            }

            // The sheet names its resistances and immunities even when there are none.
            if (list.Count > 0 || sheet && kind != CFRecallDefenseKind.Weakness)
                text += "\n" + Loc.GetString(key, ("list", list.Count == 0 ? "\u2014" : string.Join(", ", list)));
        }
    }

    private string DescribeDefenses(EntityUid target, bool includeResistances, bool sheet)
    {
        return FormatDefenses(Defenses(target, includeResistances, sheet), sheet);
    }

    private List<CFRecallDefense> Defenses(EntityUid target, bool includeResistances, bool sheet)
    {
        var weaknesses = new Dictionary<string, (string? Type, int Amount)>();
        var resistances = new Dictionary<string, (string? Type, int Amount)>();
        var immunities = new SortedDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (sheet)
        {
            foreach (var damage in _prototypes.EnumeratePrototypes<CFDamageTypePrototype>())
            {
                var value = SituationalResistance(target, damage.ID);
                if (value > 0)
                    resistances[DamageName(damage.ID)] = (damage.ID, value);
            }

            var conditions = EntityManager.System<CFConditionSystem>();
            if (TryComp(target, out CFConditionImmunityComponent? immune))
            {
                foreach (var condition in immune.Conditions)
                    immunities.TryAdd(condition.ToString(), null);
                foreach (var trait in immune.Traits)
                    immunities.TryAdd(_prototypes.Index(trait).Name, null);
                foreach (var affliction in immune.Afflictions)
                    immunities.TryAdd(affliction.Id, null);
            }

            if (conditions.ImmuneToCriticalHits(target))
                immunities.TryAdd(Loc.GetString("cf-sheet-critical-hits"), null);
            if (conditions.ImmuneToPrecision(target))
                immunities.TryAdd(Loc.GetString("cf-sheet-precision"), null);
            if (conditions.ImmuneToNonlethal(target))
                immunities.TryAdd(Loc.GetString("cf-sheet-nonlethal"), null);
            if (HasComp<Content.Shared.CF.Character.CFAtmosphereImmunityComponent>(target))
                immunities.TryAdd(Loc.GetString("cf-sheet-atmosphere"), null);
        }

        foreach (var entry in CompOrNull<CFResistancesComponent>(target)?.Entries ?? new List<CFActiveResistance>())
        {
            if (entry.Expires != TimeSpan.Zero && (!sheet || entry.Expires <= _timing.CurTime)
                || !entry.Weakness && !includeResistances)
                continue;

            if (!entry.All && entry.DamageType == null)
                continue;
            var type = entry.All ? Loc.GetString("cf-recall-all") : DamageName(entry.DamageType!.Value);
            if (entry.All && entry.Except.Count > 0)
                type = Loc.GetString("cf-recall-except", ("type", type), ("list", string.Join(", ", entry.Except.ConvertAll(DamageName))));
            if (entry.ExceptMagical && !entry.Weakness)
                type = Loc.GetString("cf-recall-nonmagical", ("type", type));

            var table = entry.Weakness ? weaknesses : resistances;
            var amount = ResistanceAmount(target, entry);
            if (amount > table.GetValueOrDefault(type).Amount)
                table[type] = (entry.All ? null : entry.DamageType!.Value.Id, amount);
        }

        var defenses = new List<CFRecallDefense>();
        foreach (var (label, (type, amount)) in weaknesses)
        {
            defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Weakness, Label = label, DamageType = type, Amount = amount });
        }

        foreach (var (label, (type, amount)) in resistances)
        {
            if (amount >= DamageImmunity)
                immunities[label] = type;
            else
                defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Resistance, Label = label, DamageType = type, Amount = amount });
        }

        foreach (var (label, type) in immunities)
        {
            defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Immunity, Label = label, DamageType = type });
        }

        return defenses;
    }

    public int GreatestWeakness(EntityUid target, out string name)
    {
        name = string.Empty;
        var highest = 0;
        if (!TryComp(target, out CFResistancesComponent? defenses))
            return highest;

        foreach (var entry in defenses.Entries)
        {
            if (!entry.Weakness || entry.Expires != TimeSpan.Zero || !entry.All && entry.DamageType == null)
                continue;

            var amount = ResistanceAmount(target, entry);
            if (amount <= highest)
                continue;

            highest = amount;
            name = entry.All ? Loc.GetString("cf-recall-all") : DamageName(entry.DamageType!.Value);
        }
        return highest;
    }

    /// <summary>Mortal weakness works against the same monster prototype, personal antithesis only against this foe.</summary>
    public int ExploitedWeakness(CFCombatOptionsComponent? style, EntityUid target)
    {
        if (style?.Exploited == null || style.ExploitWeakness == 0)
            return 0;

        return style.Exploited == target
            || style.ExploitedKind != null && MetaData(target).EntityPrototype?.ID == style.ExploitedKind
                ? style.ExploitWeakness : 0;
    }

    private string DamageName(ProtoId<CFDamageTypePrototype> type) => Loc.GetString(_prototypes.Index(type).Name);
}
