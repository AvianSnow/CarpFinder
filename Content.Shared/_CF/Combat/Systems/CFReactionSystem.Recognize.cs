using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CF.Combat;

/// <summary>Recognize Spell (Player Core): the reaction that names a spell as an enemy casts it.</summary>
public sealed partial class CFReactionSystem
{
    public const string RecognizeSpellKey = "builtin:RecognizeSpell";

    private static readonly (CFSpellTradition Tradition, string Skill, CFAbility Ability)[] SpellSkills =
    {
        (CFSpellTradition.Arcane, "Arcana", CFAbility.Intelligence),
        (CFSpellTradition.Primal, "Nature", CFAbility.Wisdom),
        (CFSpellTradition.Occult, "Occultism", CFAbility.Intelligence),
        (CFSpellTradition.Divine, "Religion", CFAbility.Wisdom),
    };

    /// <summary>The highest rank of a common spell that is recognized with no check, by proficiency.</summary>
    public static int RecognizedRank(CFProficiencyRank rank)
    {
        return rank switch
        {
            CFProficiencyRank.Trained => 2,
            CFProficiencyRank.Expert => 4,
            CFProficiencyRank.Master => 6,
            CFProficiencyRank.Legendary => 10,
            _ => -1,
        };
    }

    /// <summary>Every enemy with the feat that sees the caster gets its chance to say what the spell is.</summary>
    public void RecognizeSpell(EntityUid caster, CFSpellComponent spell)
    {
        if (!_net.IsServer || !_prototypes.TryIndex(spell.Spell, out var cast))
            return;

        foreach (var (uid, options) in _lookup.GetEntitiesInRange<CFCombatOptionsComponent>(Transform(caster).Coordinates, CounterspellSearchRange))
        {
            if (uid == caster || !options.RecognizeSpell || !_mobState.IsAlive(uid) || _conditions.Incapacitated(uid)
                || !_factions.CanHarm(uid, caster) || _stealth.IsUnseenBy(caster, uid)
                || !EntityManager.System<Content.Shared.CF.Cover.CFCoverSystem>().HasLineOfEffect(_transform.GetMapCoordinates(uid), _transform.GetMapCoordinates(caster), caster, uid))
                continue;

            // A spell the character could cast itself is known at a glance.
            if (HasSpellReady(uid, spell.Spell))
            {
                Name(uid, caster, cast);
                continue;
            }

            if (!KeepsReaction(uid, caster, spell, options))
                TryRecognize((uid, options), caster, spell, cast);
        }
    }

    private bool HasSpellReady(EntityUid uid, ProtoId<CFSpellPrototype> spell)
    {
        if (!TryComp(uid, out CFSpellbookComponent? book))
            return false;

        foreach (var entry in book.Entries)
        {
            if (entry.Prepared ? CFPreparedSpells.Charges(entry, spell).Total > 0 : entry.Repertoire.Contains(spell))
                return true;
        }

        return false;
    }

    /// <summary>A reaction this same spell is about to set off, and that the player ranks higher, comes first.</summary>
    private bool KeepsReaction(EntityUid uid, EntityUid caster, CFSpellComponent spell, CFCombatOptionsComponent options)
    {
        var rank = Rank(uid, RecognizeSpellKey);
        if (options.ReactiveStrike && Rank(uid, ReactiveStrikeKey) < rank
            && EntityManager.System<CFSizeSystem>().InReach(uid, caster))
            return true;

        if (!TryComp(uid, out CFReactionsComponent? reactions) || spell.Focus)
            return false;

        foreach (var known in reactions.Known)
        {
            if (known.Reaction.Trigger != CFReactionTrigger.EnemyCastsSpell || Rank(uid, known.Key) > rank
                || !WithinFeet(uid, caster, known.Reaction.RangeFeet) || !CanFire(uid, known))
                continue;

            // A prepared counterspell needs the very spell, which HasSpellReady has already answered.
            if (known.Reaction.CounterspellSlot
                && (known.Reaction.Trait is not { } trait || _prototypes.Index(spell.Spell).Traits.Contains(trait)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Spends the reaction. A common spell of low enough rank is recognized outright, anything else takes a secret check
    /// against the DC for its rank. A critical success gives +1 to the AC or save against it, and a critical failure
    /// names another spell and reads just like a success. Null when the character cannot try.
    /// </summary>
    public CFDegree? TryRecognize(Entity<CFCombatOptionsComponent> ent, EntityUid caster, CFSpellComponent spell, CFSpellPrototype cast)
    {
        if (!TryComp(ent, out CFCombatantComponent? combat) || !CFReactions.CanSpend(ent.Comp, CFReactions.Granted))
            return null;

        var best = int.MinValue;
        var skill = string.Empty;
        var ability = CFAbility.Intelligence;
        var rank = Math.Max(1, spell.ResolvedRank);
        var known = false;
        foreach (var option in SpellSkills)
        {
            // A spell of no tradition, such as a focus spell, can be read with any of the four.
            if (cast.Traditions.Count > 0 && !cast.HasTradition(option.Tradition)
                || !CFDefense.CanAttemptTrainedAction(_prototypes, combat, option.Skill))
                continue;

            known |= cast.Rarity == CFRarity.Common && rank <= RecognizedRank(CFDefense.SkillRank(_prototypes, combat, option.Skill));
            var modifier = _conditions.SkillCheckModifier(ent, option.Skill, option.Ability);
            if (modifier <= best)
                continue;

            best = modifier;
            skill = option.Skill;
            ability = option.Ability;
        }

        if (best == int.MinValue)
            return null;

        CFReactions.Spend(ent.Comp, CFReactions.Granted);
        Dirty(ent);
        if (known)
        {
            Name(ent, caster, cast);
            return CFDegree.Success;
        }

        var degree = _conditions.RollSkillAgainst(ent, skill, ability, CFCraftingRules.Dc(rank * 2 - 1, cast.Rarity), out _, secret: true);
        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                _bonuses.SetRecognized(ent, caster);
                goto case CFDegree.Success;
            case CFDegree.Success:
                Name(ent, caster, cast);
                break;
            case CFDegree.CriticalFailure:
                Name(ent, caster, Mistaken(cast));
                break;
            default:
                _popup.PopupEntity(Loc.GetString("cf-recognize-failed"), caster, ent);
                break;
        }

        return degree;
    }

    private CFSpellPrototype Mistaken(CFSpellPrototype cast)
    {
        var others = _prototypes.EnumeratePrototypes<CFSpellPrototype>()
            .Where(other => other.ID != cast.ID && other.Rank == cast.Rank
                && (cast.Traditions.Count == 0 || other.Traditions.Exists(cast.HasTradition)))
            .ToList();
        return others.Count > 0 ? _random.Pick(others) : cast;
    }

    private void Name(EntityUid uid, EntityUid caster, CFSpellPrototype spell)
    {
        _popup.PopupEntity(Loc.GetString("cf-recognize-spell", ("spell", spell.Name)), caster, uid);
    }
}
