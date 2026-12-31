using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.RollLog;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Effects;

/// <summary>Which passing bonuses and penalties are in a total, for the chat's Log.</summary>
public sealed partial class CFBonusSystem
{
    private const string SpellSource = "spell:";

    /// <summary>
    /// Adds the bonuses <see cref="Total(EntityUid, CFBonusStat, CFBonusStat?, HashSet{ProtoId{CFTraitPrototype}}?, string?, int, int, int)"/>
    /// counts right now that will pass: a spell's, an aura's, a stance's. Only what one adds over the best lasting bonus
    /// of its type is listed, since the two do not stack.
    /// </summary>
    public void AddFactors(
        List<CFRollFactor> factors,
        EntityUid uid,
        CFBonusStat stat,
        CFBonusStat? also = null,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null,
        string? skill = null,
        bool onDc = false,
        int statusFloor = 0,
        int circumstanceFloor = 0,
        int itemFloor = 0)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp))
            return;

        AddType(CFBonusType.Status, statusFloor);
        AddType(CFBonusType.Circumstance, circumstanceFloor);
        AddType(CFBonusType.Item, itemFloor);
        foreach (var bonus in comp.Bonuses)
        {
            if (bonus.Type == CFBonusType.Untyped && Counts(bonus) && Passing(bonus))
                factors.Add(Factor(bonus, bonus.Value, onDc));
        }

        return;

        bool Counts(CFActiveBonus bonus)
        {
            return (bonus.Stat == stat || bonus.Stat == also)
                   && (bonus.Trait is not { } trait || traits?.Contains(trait) == true)
                   && (bonus.Skill == null || bonus.Skill == skill);
        }

        void AddType(CFBonusType type, int floor)
        {
            var lasting = floor;
            var lastingPenalty = 0;
            CFActiveBonus? best = null;
            CFActiveBonus? worst = null;
            foreach (var bonus in comp.Bonuses)
            {
                if (bonus.Type != type || !Counts(bonus))
                    continue;

                if (!Passing(bonus))
                {
                    lasting = Math.Max(lasting, bonus.Value);
                    lastingPenalty = Math.Min(lastingPenalty, bonus.Value);
                }
                else if (bonus.Value > (best?.Value ?? 0))
                {
                    best = bonus;
                }
                else if (bonus.Value < (worst?.Value ?? 0))
                {
                    worst = bonus;
                }
            }

            if (best != null && best.Value > lasting)
                factors.Add(Factor(best, best.Value - lasting, onDc));

            if (worst != null && worst.Value < lastingPenalty)
                factors.Add(Factor(worst, worst.Value - lastingPenalty, onDc));
        }
    }

    /// <summary>Whether a bonus comes and goes, unlike a feat's or a worn item's.</summary>
    private static bool Passing(CFActiveBonus bonus)
    {
        return bonus.Expires != TimeSpan.MaxValue
               || bonus.Label != null
               || CFAuraSystem.IsAuraSource(bonus.Source)
               || bonus.Source == CFStanceSystem.BonusSource;
    }

    private CFRollFactor Factor(CFActiveBonus bonus, int value, bool onDc)
    {
        var label = bonus.Label;
        EntityUid? by = null;
        if (bonus.Source is { } source)
        {
            // What a spell leaves is filed under "spell:<id>:<caster>", and an aura's under "aura:<owner>:<entry>".
            var parts = source.Split(':');
            if (source.StartsWith(SpellSource, StringComparison.Ordinal) && parts.Length >= 3)
            {
                label ??= _prototypes.TryIndex<CFSpellPrototype>(parts[1], out var spell) ? spell.Name : null;
                by = Owner(parts[2]);
            }
            else if (CFAuraSystem.IsAuraSource(source) && parts.Length >= 2)
            {
                label ??= Loc.GetString("cf-factor-aura");
                by = Owner(parts[1]);
            }
        }

        label ??= Loc.GetString($"cf-factor-{(value > 0 ? "bonus" : "penalty")}-{bonus.Type.ToString().ToLowerInvariant()}");
        return new CFRollFactor(label, value, onDc, by);
    }

    private EntityUid? Owner(string text)
    {
        // Not EntityUid.TryParse: it takes a span, which the client's sandbox may refuse.
        if (!int.TryParse(text, out var id))
            return null;

        var uid = new EntityUid(id);
        return Exists(uid) ? uid : null;
    }
}
