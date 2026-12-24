using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.Mobs;

namespace Content.Shared.CF.Templates;

public sealed partial class CFMonsterTemplateSystem
{
    /// <summary>Writes down every field a template can change, as the creature has it now.</summary>
    private void TakeSnapshot(EntityUid uid, CFTemplateSnapshot snapshot)
    {
        var combat = Comp<CFCombatantComponent>(uid);
        snapshot.Name = MetaData(uid).EntityName;
        snapshot.Level = combat.Level;
        snapshot.MaxHp = combat.MaxHp;
        snapshot.ArmorClass = combat.ArmorClass;
        snapshot.StrikeAdjustment = combat.StrikeAdjustment;
        snapshot.PrintedFortitude = combat.PrintedFortitude;
        snapshot.PrintedReflex = combat.PrintedReflex;
        snapshot.PrintedWill = combat.PrintedWill;
        snapshot.PrintedPerception = combat.PrintedPerception;
        snapshot.PrintedAttack = combat.PrintedAttack;
        snapshot.PrintedDamage = combat.PrintedDamage;
        snapshot.PrintedRangedDamage = combat.PrintedRangedDamage;
        snapshot.PrintedSkills = new Dictionary<string, int>(combat.PrintedSkills);
        snapshot.SpeedFeet = combat.SpeedFeet;
        snapshot.FlySpeedFeet = combat.FlySpeedFeet;
        snapshot.NaturalType = CompOrNull<CFCombatOptionsComponent>(uid)?.NaturalType ?? string.Empty;

        snapshot.Attacks.Clear();
        if (TryComp(uid, out CFMonsterAttacksComponent? attacks))
        {
            foreach (var attack in attacks.Attacks)
            {
                snapshot.Attacks.Add(new CFTemplateAttackSnapshot
                {
                    Attack = attack.Attack,
                    Bonus = attack.Bonus,
                    Dice = attack.Dice,
                    DamageType = attack.DamageType,
                    Traits = new List<Robust.Shared.Prototypes.ProtoId<CFTraitPrototype>>(attack.Traits),
                    OnHit = new List<CFEffect>(attack.OnHit),
                });
            }
        }

        snapshot.HadTraits = TryComp(uid, out CFTraitComponent? traits);
        snapshot.Traits = traits == null ? new() : new(traits.Traits);

        snapshot.HadImmunity = TryComp(uid, out CFConditionImmunityComponent? immunity);
        snapshot.ImmuneConditions = immunity == null ? new() : new(immunity.Conditions);
        snapshot.ImmuneTraits = immunity == null ? new() : new(immunity.Traits);
        snapshot.ImmuneCriticalHits = immunity?.CriticalHits ?? false;
        snapshot.ImmunePrecision = immunity?.Precision ?? false;

        snapshot.HadSenses = TryComp(uid, out CFSensesComponent? senses);
        snapshot.Darkvision = senses?.Darkvision ?? false;
        snapshot.LowLightVision = senses?.LowLightVision ?? false;
        snapshot.ImpreciseFeet = senses?.ImpreciseFeet ?? 0;

        snapshot.HadWalker = TryComp(uid, out CFTerrainWalkerComponent? walker);
        snapshot.SwimFeet = walker?.SwimFeet ?? 0;

        snapshot.VoidHealing = HasComp<CFVoidHealingComponent>(uid);
        snapshot.NoReactions = CompOrNull<CFCombatOptionsComponent>(uid)?.NoReactions ?? false;

        snapshot.HadLanguages = TryComp(uid, out CFLanguagesComponent? languages);
        snapshot.Languages = languages == null ? new() : new(languages.Known);

        snapshot.HadInnate = TryComp(uid, out CFInnateConditionsComponent? innate);
        snapshot.InnateConditions = innate == null ? new() : new(innate.Conditions);

        snapshot.CriticalThreshold = _thresholds.TryGetThresholdForState(uid, MobState.Critical, out var critical) ? critical : null;
        snapshot.DeadThreshold = _thresholds.TryGetThresholdForState(uid, MobState.Dead, out var dead) ? dead : null;
    }

    /// <summary>
    /// Puts the snapshot back and takes away what the templates gave that lives outside it: their resistances, actions
    /// and conditions. Hit Points are left to the caller.
    /// </summary>
    private void Restore(EntityUid uid, CFMonsterTemplateComponent comp)
    {
        var snapshot = comp.Snapshot;
        var combat = Comp<CFCombatantComponent>(uid);
        combat.Level = snapshot.Level;
        combat.MaxHp = snapshot.MaxHp;
        combat.ArmorClass = snapshot.ArmorClass;
        combat.StrikeAdjustment = snapshot.StrikeAdjustment;
        combat.PrintedFortitude = snapshot.PrintedFortitude;
        combat.PrintedReflex = snapshot.PrintedReflex;
        combat.PrintedWill = snapshot.PrintedWill;
        combat.PrintedPerception = snapshot.PrintedPerception;
        combat.PrintedAttack = snapshot.PrintedAttack;
        combat.PrintedDamage = snapshot.PrintedDamage;
        combat.PrintedRangedDamage = snapshot.PrintedRangedDamage;
        combat.PrintedSkills = new Dictionary<string, int>(snapshot.PrintedSkills);
        combat.SpeedFeet = snapshot.SpeedFeet;
        combat.FlySpeedFeet = snapshot.FlySpeedFeet;
        if (TryComp(uid, out CFCombatOptionsComponent? options))
        {
            options.NaturalType = snapshot.NaturalType;
            options.NoReactions = snapshot.NoReactions;
        }

        if (TryComp(uid, out CFTerrainWalkerComponent? walker))
        {
            if (snapshot.HadWalker)
            {
                walker.SwimFeet = snapshot.SwimFeet;
                Dirty(uid, walker);
            }
            else
            {
                RemComp<CFTerrainWalkerComponent>(uid);
            }
        }

        if (!snapshot.VoidHealing)
            RemComp<CFVoidHealingComponent>(uid);

        if (TryComp(uid, out CFMonsterAttacksComponent? attacks))
        {
            for (var i = 0; i < attacks.Attacks.Count && i < snapshot.Attacks.Count; i++)
            {
                var attack = attacks.Attacks[i];
                var was = snapshot.Attacks[i];
                attack.Attack = was.Attack;
                attack.Bonus = was.Bonus;
                attack.Dice = was.Dice;
                attack.DamageType = was.DamageType;
                attack.Traits = new(was.Traits);
                attack.OnHit = new List<CFEffect>(was.OnHit);
            }

            Dirty(uid, attacks);
        }

        if (TryComp(uid, out CFTraitComponent? traits))
        {
            if (snapshot.HadTraits)
            {
                traits.Traits = new(snapshot.Traits);
                Dirty(uid, traits);
            }
            else
            {
                RemComp<CFTraitComponent>(uid);
            }
        }

        if (TryComp(uid, out CFConditionImmunityComponent? immunity))
        {
            if (snapshot.HadImmunity)
            {
                immunity.Conditions = new(snapshot.ImmuneConditions);
                immunity.Traits = new(snapshot.ImmuneTraits);
                immunity.CriticalHits = snapshot.ImmuneCriticalHits;
                immunity.Precision = snapshot.ImmunePrecision;
            }
            else
            {
                RemComp<CFConditionImmunityComponent>(uid);
            }
        }

        if (TryComp(uid, out CFSensesComponent? senses))
        {
            if (snapshot.HadSenses)
            {
                senses.Darkvision = snapshot.Darkvision;
                senses.LowLightVision = snapshot.LowLightVision;
                senses.ImpreciseFeet = snapshot.ImpreciseFeet;
                Dirty(uid, senses);
            }
            else
            {
                RemComp<CFSensesComponent>(uid);
            }
        }

        if (TryComp(uid, out CFLanguagesComponent? languages))
        {
            if (snapshot.HadLanguages)
            {
                languages.Known = new(snapshot.Languages);
                if (languages.Speaking is { } speaking && !languages.Known.Contains(speaking))
                    languages.Speaking = null;
                Dirty(uid, languages);
            }
            else
            {
                RemComp<CFLanguagesComponent>(uid);
            }
        }

        if (TryComp(uid, out CFInnateConditionsComponent? innate))
        {
            // A condition a template gave goes back to the creature's own value, or away.
            foreach (var (kind, _) in innate.Conditions)
                _conditions.SetMarker(uid, kind, snapshot.InnateConditions.GetValueOrDefault(kind));
            foreach (var (kind, value) in snapshot.InnateConditions)
                _conditions.SetMarker(uid, kind, value);

            if (snapshot.HadInnate)
                innate.Conditions = new(snapshot.InnateConditions);
            else
                RemComp<CFInnateConditionsComponent>(uid);

            _conditions.RefreshMaxActions(uid);
        }

        _bonuses.RemoveResistancesFrom(uid, ResistanceSource);

        foreach (var action in comp.AddedActions)
            _actions.RemoveAction(uid, action);
        comp.AddedActions.Clear();

        _metadata.SetEntityName(uid, snapshot.Name);
    }
}
