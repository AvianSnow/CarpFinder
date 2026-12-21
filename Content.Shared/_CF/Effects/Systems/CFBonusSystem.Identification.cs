using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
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
        if (!TryComp(target, out CFResistancesComponent? defenses))
            return string.Empty;

        var weaknesses = new Dictionary<string, int>();
        var resistances = new Dictionary<string, int>();
        var immunities = new List<string>();
        foreach (var entry in defenses.Entries)
        {
            if (entry.Expires != TimeSpan.Zero || !entry.Weakness && !includeResistances)
                continue;

            var type = entry.All ? Loc.GetString("cf-recall-all") : DamageName(entry.DamageType);
            if (entry.All && entry.Except.Count > 0)
                type = Loc.GetString("cf-recall-except", ("type", type), ("list", string.Join(", ", entry.Except.ConvertAll(DamageName))));
            if (entry.ExceptMagical && !entry.Weakness)
                type = Loc.GetString("cf-recall-nonmagical", ("type", type));

            var table = entry.Weakness ? weaknesses : resistances;
            var amount = ResistanceAmount(target, entry);
            if (amount > table.GetValueOrDefault(type))
                table[type] = amount;
        }

        var text = string.Empty;
        Append(weaknesses, "cf-recall-weaknesses", false);
        Append(resistances, "cf-recall-resistances", true);
        if (immunities.Count > 0)
            text += "\n" + Loc.GetString("cf-recall-immunities", ("list", string.Join(", ", immunities)));
        return text;

        void Append(Dictionary<string, int> table, LocId key, bool canBeImmune)
        {
            var list = new List<string>();
            foreach (var (type, amount) in table)
            {
                if (canBeImmune && amount >= DamageImmunity)
                    immunities.Add(type);
                else
                    list.Add(Loc.GetString("cf-recall-amount", ("type", type), ("amount", amount)));
            }

            if (list.Count > 0)
                text += "\n" + Loc.GetString(key, ("list", string.Join(", ", list)));
        }
    }

    public int GreatestWeakness(EntityUid target, out string name)
    {
        name = string.Empty;
        var highest = 0;
        if (!TryComp(target, out CFResistancesComponent? defenses))
            return highest;

        foreach (var entry in defenses.Entries)
        {
            if (!entry.Weakness || entry.Expires != TimeSpan.Zero)
                continue;

            var amount = ResistanceAmount(target, entry);
            if (amount <= highest)
                continue;

            highest = amount;
            name = entry.All ? Loc.GetString("cf-recall-all") : DamageName(entry.DamageType);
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
