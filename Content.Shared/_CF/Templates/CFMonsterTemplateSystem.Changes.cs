using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Templates;

public sealed partial class CFMonsterTemplateSystem
{
    /// <summary>Every field a template can change, read off the creature as it is.</summary>
    private sealed class CFTemplateState
    {
        public int Level, MaxHp, ArmorClass, StrikeAdjustment, Fly, Swim, Imprecise;
        public int? Fortitude, Reflex, Will, Perception, Attack, Damage, RangedDamage;
        public readonly Dictionary<string, int> Skills = new();
        public readonly HashSet<ProtoId<CFTraitPrototype>> Traits = new();
        public readonly HashSet<CFConditionKind> ImmuneConditions = new();
        public readonly HashSet<ProtoId<CFTraitPrototype>> ImmuneTraits = new();
        public bool ImmunePrecision, ImmuneCriticalHits, Darkvision, LowLightVision, VoidHealing, NoReactions;
        public bool HadLanguages;
        public readonly List<ProtoId<CFLanguagePrototype>> Languages = new();
        public string? NaturalType;
        public readonly Dictionary<CFMonsterAttack, (int Attack, int Bonus, int Dice, string Type, List<CFEffect> OnHit)> Attacks
            = new(ReferenceEqualityComparer.Instance);
    }

    private CFTemplateState Capture(EntityUid uid, CFCombatantComponent combat)
    {
        var state = new CFTemplateState
        {
            Level = combat.Level,
            MaxHp = combat.MaxHp,
            ArmorClass = combat.ArmorClass,
            StrikeAdjustment = combat.StrikeAdjustment,
            Fly = combat.FlySpeedFeet,
            Fortitude = combat.PrintedFortitude,
            Reflex = combat.PrintedReflex,
            Will = combat.PrintedWill,
            Perception = combat.PrintedPerception,
            Attack = combat.PrintedAttack,
            Damage = combat.PrintedDamage,
            RangedDamage = combat.PrintedRangedDamage,
            VoidHealing = HasComp<CFVoidHealingComponent>(uid),
        };

        foreach (var (skill, value) in combat.PrintedSkills)
            state.Skills[skill] = value;
        if (TryComp(uid, out CFTraitComponent? traits))
            state.Traits.UnionWith(traits.Traits);
        if (TryComp(uid, out CFConditionImmunityComponent? immunity))
        {
            state.ImmuneConditions.UnionWith(immunity.Conditions);
            state.ImmuneTraits.UnionWith(immunity.Traits);
            state.ImmunePrecision = immunity.Precision;
            state.ImmuneCriticalHits = immunity.CriticalHits;
        }

        if (TryComp(uid, out CFSensesComponent? senses))
        {
            state.Darkvision = senses.Darkvision;
            state.LowLightVision = senses.LowLightVision;
            state.Imprecise = senses.ImpreciseFeet;
        }

        if (TryComp(uid, out CFLanguagesComponent? languages))
        {
            state.HadLanguages = true;
            state.Languages.AddRange(languages.Known);
        }

        if (TryComp(uid, out CFTerrainWalkerComponent? walker))
            state.Swim = walker.SwimFeet;
        if (TryComp(uid, out CFCombatOptionsComponent? options))
        {
            state.NoReactions = options.NoReactions;
            state.NaturalType = options.NaturalType;
        }

        if (TryComp(uid, out CFMonsterAttacksComponent? attacks))
        {
            foreach (var attack in attacks.Attacks)
                state.Attacks[attack] = (attack.Attack, attack.Bonus, attack.Dice, attack.DamageType, attack.OnHit.ToList());
        }

        return state;
    }

    /// <summary>Writes into <paramref name="changes"/> what applying the templates changed from before to after.</summary>
    private static void Diff(CFTemplateState before, CFTemplateState after, CFTemplateChanges changes)
    {
        changes.Level = after.Level - before.Level;
        changes.MaxHp = after.MaxHp - before.MaxHp;
        changes.ArmorClass = after.ArmorClass - before.ArmorClass;
        changes.StrikeAdjustment = after.StrikeAdjustment - before.StrikeAdjustment;
        changes.Fortitude = Delta(before.Fortitude, after.Fortitude);
        changes.Reflex = Delta(before.Reflex, after.Reflex);
        changes.Will = Delta(before.Will, after.Will);
        changes.Perception = Delta(before.Perception, after.Perception);
        changes.Attack = Delta(before.Attack, after.Attack);
        changes.Damage = Delta(before.Damage, after.Damage);
        changes.RangedDamage = Delta(before.RangedDamage, after.RangedDamage);

        foreach (var (skill, value) in after.Skills)
        {
            if (before.Skills.TryGetValue(skill, out var old) && value != old)
                changes.Skills[skill] = value - old;
        }

        changes.Fly = new CFTemplateRaise(before.Fly, after.Fly);
        changes.Swim = new CFTemplateRaise(before.Swim, after.Swim);
        changes.Imprecise = new CFTemplateRaise(before.Imprecise, after.Imprecise);

        changes.TraitsAdded.UnionWith(after.Traits.Except(before.Traits));
        changes.TraitsRemoved.UnionWith(before.Traits.Except(after.Traits));
        changes.ImmuneConditions.UnionWith(after.ImmuneConditions.Except(before.ImmuneConditions));
        changes.ImmuneTraits.UnionWith(after.ImmuneTraits.Except(before.ImmuneTraits));
        changes.ImmunePrecision = after.ImmunePrecision && !before.ImmunePrecision;
        changes.ImmuneCriticalHits = after.ImmuneCriticalHits && !before.ImmuneCriticalHits;
        changes.Darkvision = after.Darkvision && !before.Darkvision;
        changes.LowLightVision = after.LowLightVision && !before.LowLightVision;
        changes.VoidHealing = after.VoidHealing && !before.VoidHealing;
        changes.NoReactions = after.NoReactions && !before.NoReactions;

        changes.Languages.AddRange(after.Languages.Except(before.Languages));
        changes.CreatedLanguages = after.HadLanguages && !before.HadLanguages;
        changes.NaturalTypeBefore = before.NaturalType;
        changes.NaturalTypeAfter = after.NaturalType;

        foreach (var (attack, now) in after.Attacks)
        {
            if (!before.Attacks.TryGetValue(attack, out var old))
                continue;

            var change = new CFTemplateAttackChange
            {
                Attack = attack,
                AttackBonus = now.Attack - old.Attack,
                Bonus = now.Bonus - old.Bonus,
                Dice = now.Dice - old.Dice,
                TypeBefore = old.Type,
                TypeAfter = now.Type,
            };
            foreach (var effect in now.OnHit)
            {
                if (!old.OnHit.Contains(effect))
                    change.OnHit.Add(effect);
            }

            changes.Attacks.Add(change);
        }
    }

    private static int Delta(int? before, int? after)
    {
        return before is { } b && after is { } a ? a - b : 0;
    }

    /// <summary>
    /// Takes off what the templates changed and nothing else. A value something else has changed since is changed back
    /// by the template's share only, and one a template set to a floor stays as it is if something else moved it.
    /// </summary>
    private void Undo(EntityUid uid, CFCombatantComponent combat, CFTemplateChanges changes)
    {
        combat.Level -= changes.Level;
        combat.MaxHp = Math.Max(1, combat.MaxHp - changes.MaxHp);
        combat.ArmorClass -= changes.ArmorClass;
        combat.StrikeAdjustment -= changes.StrikeAdjustment;
        combat.PrintedFortitude -= changes.Fortitude;
        combat.PrintedReflex -= changes.Reflex;
        combat.PrintedWill -= changes.Will;
        combat.PrintedPerception -= changes.Perception;
        combat.PrintedAttack -= changes.Attack;
        combat.PrintedDamage -= changes.Damage;
        combat.PrintedRangedDamage -= changes.RangedDamage;
        foreach (var (skill, delta) in changes.Skills)
        {
            if (combat.PrintedSkills.ContainsKey(skill))
                combat.PrintedSkills[skill] -= delta;
        }

        if (combat.FlySpeedFeet == changes.Fly.After)
            combat.FlySpeedFeet = changes.Fly.Before;

        if (TryComp(uid, out CFTerrainWalkerComponent? walker) && walker.SwimFeet == changes.Swim.After
                                                                && changes.Swim.After != changes.Swim.Before)
        {
            walker.SwimFeet = changes.Swim.Before;
            Dirty(uid, walker);
        }

        if (TryComp(uid, out CFTraitComponent? traits))
        {
            traits.Traits.ExceptWith(changes.TraitsAdded);
            traits.Traits.UnionWith(changes.TraitsRemoved);
            Dirty(uid, traits);
        }

        if (TryComp(uid, out CFConditionImmunityComponent? immunity))
        {
            immunity.Conditions.ExceptWith(changes.ImmuneConditions);
            immunity.Traits.ExceptWith(changes.ImmuneTraits);
            if (changes.ImmunePrecision)
                immunity.Precision = false;
            if (changes.ImmuneCriticalHits)
                immunity.CriticalHits = false;
        }

        if (TryComp(uid, out CFSensesComponent? senses))
        {
            if (changes.Darkvision)
                senses.Darkvision = false;
            if (changes.LowLightVision)
                senses.LowLightVision = false;
            if (senses.ImpreciseFeet == changes.Imprecise.After)
                senses.ImpreciseFeet = changes.Imprecise.Before;
            Dirty(uid, senses);
        }

        // A creature with no languages understands everyone, so one the templates gave languages to loses them all.
        if (TryComp(uid, out CFLanguagesComponent? languages))
        {
            foreach (var language in changes.Languages)
                languages.Known.Remove(language);

            if (changes.CreatedLanguages && languages.Known.Count == 0)
                RemComp<CFLanguagesComponent>(uid);
            else
                Dirty(uid, languages);
        }

        if (changes.VoidHealing)
            RemComp<CFVoidHealingComponent>(uid);

        if (TryComp(uid, out CFCombatOptionsComponent? options))
        {
            if (changes.NoReactions)
                options.NoReactions = false;
            if (options.NaturalType == changes.NaturalTypeAfter && changes.NaturalTypeBefore != null)
                options.NaturalType = changes.NaturalTypeBefore;
            Dirty(uid, options);
        }

        if (TryComp(uid, out CFMonsterAttacksComponent? attacks))
        {
            // An attack no longer in the list (a werewolf's other form) is not this creature's to change.
            foreach (var change in changes.Attacks)
            {
                if (!attacks.Attacks.Contains(change.Attack))
                    continue;

                change.Attack.Attack -= change.AttackBonus;
                change.Attack.Bonus -= change.Bonus;
                change.Attack.Dice -= change.Dice;
                if (change.Attack.DamageType == change.TypeAfter)
                    change.Attack.DamageType = change.TypeBefore;
                foreach (var effect in change.OnHit)
                    change.Attack.OnHit.Remove(effect);
            }

            Dirty(uid, attacks);
        }

        UndoInnate(uid, changes);

        foreach (var action in changes.Actions)
            _actions.RemoveAction(uid, action);

        _bonuses.RemoveResistancesFrom(uid, ResistanceSource);

        if (changes.Name != null && changes.BaseName != null && Name(uid) == changes.Name)
            _metadata.SetEntityName(uid, changes.BaseName);
    }

    /// <summary>
    /// Gives a template's condition by nature. Its value is only set where nothing stronger or timed holds it, so a
    /// spell's slowed 2 on a zombie stays slowed 2 and keeps its end.
    /// </summary>
    private void ApplyInnate(EntityUid uid, CFMonsterTemplateComponent comp, CFMonsterTemplatePrototype template)
    {
        if (template.InnateConditions.Count == 0)
            return;

        var innate = EnsureComp<CFInnateConditionsComponent>(uid);
        TryComp(uid, out CFConditionComponent? conditions);
        foreach (var (kind, value) in template.InnateConditions)
        {
            var before = innate.Conditions.GetValueOrDefault(kind);
            var now = Math.Max(before, value);
            innate.Conditions[kind] = now;

            var held = conditions != null && (conditions.ValueUntil.ContainsKey(kind)
                                              || conditions.Values.GetValueOrDefault(kind) >= now);
            if (!held)
                _conditions.SetMarker(uid, kind, now);

            comp.Changes.Innate.Add(new CFTemplateInnateChange { Kind = kind, Before = before, Set = now, Marked = !held });
        }

        _conditions.RefreshMaxActions(uid);
    }

    private void UndoInnate(EntityUid uid, CFTemplateChanges changes)
    {
        if (changes.Innate.Count == 0)
            return;

        TryComp(uid, out CFInnateConditionsComponent? innate);
        TryComp(uid, out CFConditionComponent? conditions);
        for (var i = changes.Innate.Count - 1; i >= 0; i--)
        {
            var change = changes.Innate[i];
            if (innate != null && innate.Conditions.GetValueOrDefault(change.Kind) == change.Set)
            {
                if (change.Before > 0)
                    innate.Conditions[change.Kind] = change.Before;
                else
                    innate.Conditions.Remove(change.Kind);
            }

            if (change.Marked && conditions != null && !conditions.ValueUntil.ContainsKey(change.Kind)
                && conditions.Values.GetValueOrDefault(change.Kind) == change.Set)
                _conditions.SetMarker(uid, change.Kind, change.Before);
        }

        _conditions.RefreshMaxActions(uid);
    }

    /// <summary>The creature's traits without what the templates added or took: what fits is judged on the creature.</summary>
    private HashSet<ProtoId<CFTraitPrototype>> BaseTraits(EntityUid creature)
    {
        var traits = TryComp(creature, out CFTraitComponent? comp)
            ? new HashSet<ProtoId<CFTraitPrototype>>(comp.Traits)
            : new HashSet<ProtoId<CFTraitPrototype>>();

        if (TryComp(creature, out CFMonsterTemplateComponent? templates))
        {
            traits.ExceptWith(templates.Changes.TraitsAdded);
            traits.UnionWith(templates.Changes.TraitsRemoved);
        }

        return traits;
    }
}
