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
        return DescribeDefenses(target, includeResistances, false);
    }

    /// <summary>Owner-only snapshot. Recall Knowledge must not reveal temporary defenses.</summary>
    public string DescribeSheetDefenses(EntityUid target) => DescribeDefenses(target, true, true).Trim();

    private string DescribeDefenses(EntityUid target, bool includeResistances, bool sheet)
    {
        var weaknesses = new Dictionary<string, int>();
        var resistances = new Dictionary<string, int>();
        var immunities = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (sheet)
        {
            foreach (var damage in _prototypes.EnumeratePrototypes<CFDamageTypePrototype>())
            {
                var value = SituationalResistance(target, damage.ID);
                if (value > 0)
                    resistances[DamageName(damage.ID)] = value;
            }

            var conditions = EntityManager.System<CFConditionSystem>();
            if (TryComp(target, out CFConditionImmunityComponent? immune))
            {
                foreach (var condition in immune.Conditions)
                    immunities.Add(condition.ToString());
                foreach (var trait in immune.Traits)
                    immunities.Add(_prototypes.Index(trait).Name);
                foreach (var affliction in immune.Afflictions)
                    immunities.Add(affliction.Id);
            }

            if (conditions.ImmuneToCriticalHits(target))
                immunities.Add(Loc.GetString("cf-sheet-critical-hits"));
            if (conditions.ImmuneToPrecision(target))
                immunities.Add(Loc.GetString("cf-sheet-precision"));
            if (conditions.ImmuneToNonlethal(target))
                immunities.Add(Loc.GetString("cf-sheet-nonlethal"));
            if (HasComp<Content.Shared.CF.Character.CFAtmosphereImmunityComponent>(target))
                immunities.Add(Loc.GetString("cf-sheet-atmosphere"));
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
            if (amount > table.GetValueOrDefault(type))
                table[type] = amount;
        }

        var text = string.Empty;
        Append(weaknesses, "cf-recall-weaknesses", false);
        Append(resistances, sheet ? "cf-sheet-resistances" : "cf-recall-resistances", true);
        if (immunities.Count > 0 || sheet)
        {
            var key = sheet ? "cf-sheet-immunities" : "cf-recall-immunities";
            text += "\n" + Loc.GetString(key, ("list", immunities.Count == 0 ? "\u2014" : string.Join(", ", immunities)));
        }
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

            if (list.Count > 0 || sheet && canBeImmune)
                text += "\n" + Loc.GetString(key, ("list", list.Count == 0 ? "\u2014" : string.Join(", ", list)));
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
