using System.Linq;
using Content.Shared.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Party;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.CF.Character;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Templates;

/// <summary>
/// Puts creature templates on a monster and takes them off. The creature keeps a snapshot of every field a template
/// can change, taken as the first goes on. After any change the snapshot is put back and every template applied
/// again in its fixed order (<see cref="CFTemplateRules.InOrder"/>), so the result does not depend on the order they
/// were ticked in and taking one off leaves nothing behind. Hit Points keep their share of the maximum, and
/// anything not in the snapshot (wounds, conditions, a spell's resistance, the attack in use) is never touched.
/// The server decides; the client only reads the networked list and look.
/// </summary>
public sealed partial class CFMonsterTemplateSystem : EntitySystem
{
    /// <summary>The source every resistance a template gives is filed under.</summary>
    public const string ResistanceSource = "template";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    /// <summary>The templates on a creature, in the order they were put on.</summary>
    public IReadOnlyList<ProtoId<CFMonsterTemplatePrototype>> Of(EntityUid creature)
    {
        return TryComp(creature, out CFMonsterTemplateComponent? comp)
            ? comp.Templates
            : Array.Empty<ProtoId<CFMonsterTemplatePrototype>>();
    }

    /// <summary>
    /// Whether <paramref name="template"/> could go on <paramref name="creature"/> now. <paramref name="reason"/> is a
    /// locale id saying why not.
    /// </summary>
    public bool Fits(EntityUid creature, ProtoId<CFMonsterTemplatePrototype> template, out string? reason)
    {
        if (Of(creature).Contains(template))
        {
            reason = "cf-template-refuse-already";
            return false;
        }

        var list = new List<ProtoId<CFMonsterTemplatePrototype>>(Of(creature)) { template };
        return Allowed(creature, list, out reason);
    }

    /// <summary>Whether a creature may be templated at all: a monster, not a character or something bound to one.</summary>
    public bool CanHaveTemplates(EntityUid creature, out string? reason)
    {
        reason = null;
        if (!HasComp<CFCombatantComponent>(creature))
            reason = "cf-template-refuse-not-creature";
        else if (HasComp<CFPlayerCharacterComponent>(creature))
            reason = "cf-template-refuse-character";
        else if (HasComp<CFCompanionComponent>(creature) || HasComp<CFSummonedComponent>(creature)
                 || HasComp<CFThrallComponent>(creature) || HasComp<CFEidolonBodyComponent>(creature))
            reason = "cf-template-refuse-bound";

        return reason == null;
    }

    /// <summary>Puts a template on. False, and nothing changes, when it does not fit.</summary>
    public bool Add(EntityUid creature, ProtoId<CFMonsterTemplatePrototype> template)
    {
        if (!Fits(creature, template, out _))
            return false;

        var list = new List<ProtoId<CFMonsterTemplatePrototype>>(Of(creature)) { template };
        return Apply(creature, list);
    }

    /// <summary>Takes a template off. False when the creature does not have it.</summary>
    public bool Remove(EntityUid creature, ProtoId<CFMonsterTemplatePrototype> template)
    {
        if (!Of(creature).Contains(template))
            return false;

        var list = new List<ProtoId<CFMonsterTemplatePrototype>>(Of(creature));
        list.Remove(template);
        return Apply(creature, list);
    }

    /// <summary>Gives a creature exactly these templates. False, and nothing changes, when they do not fit together.</summary>
    public bool Set(EntityUid creature, IReadOnlyList<ProtoId<CFMonsterTemplatePrototype>> templates)
    {
        var list = templates.Distinct().ToList();
        if (list.Count > 0 && !Allowed(creature, list, out _))
            return false;

        return Apply(creature, list);
    }

    private bool Allowed(EntityUid creature, List<ProtoId<CFMonsterTemplatePrototype>> list, out string? reason)
    {
        if (!CanHaveTemplates(creature, out reason))
            return false;

        var traits = BaseTraits(creature);
        foreach (var id in list)
        {
            if (!_prototypes.TryIndex(id, out var template))
            {
                reason = "cf-template-refuse-unknown";
                return false;
            }

            foreach (var other in list)
            {
                if (other == id || !_prototypes.TryIndex(other, out var second))
                    continue;

                if (template.Excludes.Contains(other) || second.Excludes.Contains(id))
                {
                    reason = "cf-template-refuse-excludes";
                    return false;
                }
            }

            if (template.RequiresTraits.Count > 0 && !template.RequiresTraits.Any(traits.Contains)
                || template.ForbidsTraits.Any(traits.Contains))
            {
                reason = "cf-template-refuse-traits";
                return false;
            }
        }

        reason = null;
        return true;
    }

    /// <summary>The creature's traits before any template: what fits is judged on the creature itself.</summary>
    private HashSet<ProtoId<CFTraitPrototype>> BaseTraits(EntityUid creature)
    {
        if (TryComp(creature, out CFMonsterTemplateComponent? comp))
            return comp.Snapshot.Traits;

        return TryComp(creature, out CFTraitComponent? traits)
            ? traits.Traits
            : new HashSet<ProtoId<CFTraitPrototype>>();
    }

    private bool Apply(EntityUid uid, List<ProtoId<CFMonsterTemplatePrototype>> list)
    {
        if (!_net.IsServer || !TryComp(uid, out CFCombatantComponent? combat))
            return false;

        var down = combat.CurrentHp <= 0 || combat.Dying > 0 || _mobState.IsDead(uid);
        var oldMax = Math.Max(1, combat.MaxHp);
        var oldCurrent = combat.CurrentHp;

        if (!TryComp(uid, out CFMonsterTemplateComponent? comp))
        {
            if (list.Count == 0)
                return true;

            comp = AddComp<CFMonsterTemplateComponent>(uid);
            TakeSnapshot(uid, comp.Snapshot);
        }

        Restore(uid, comp);

        var templates = CFTemplateRules.InOrder(list
            .Select(id => _prototypes.TryIndex(id, out var proto) ? proto : null)
            .OfType<CFMonsterTemplatePrototype>());

        foreach (var template in templates)
            ApplyOne(uid, comp, combat, template);

        if (!down)
            combat.CurrentHp = Math.Max(1, (int) Math.Round((double) oldCurrent * combat.MaxHp / oldMax));

        Dirty(uid, combat);
        if (list.Count == 0)
        {
            Light(uid, comp, null);
            SetThresholds(uid, combat, comp.Snapshot, down, restore: true);
            RemComp<CFMonsterTemplateComponent>(uid);
            return true;
        }

        SetThresholds(uid, combat, comp.Snapshot, down, restore: false);
        comp.Templates = list;
        comp.Look = CombinedLook(templates);
        Light(uid, comp, comp.Look);
        _metadata.SetEntityName(uid, Named(comp.Snapshot.Name, templates));
        Dirty(uid, comp);
        return true;
    }

    private void SetThresholds(EntityUid uid, CFCombatantComponent combat, CFTemplateSnapshot snapshot, bool down, bool restore)
    {
        // A creature that is down keeps its state: moving its thresholds could stand it up or kill it.
        if (down || !HasComp<MobThresholdsComponent>(uid))
            return;

        // The stock bar mirrors CF Hit Points, so its thresholds move with them, as CFAdjustment always did.
        var critical = restore && snapshot.CriticalThreshold is { } c ? c : FixedPoint2.New(Math.Max(1, combat.MaxHp - 1));
        var dead = restore && snapshot.DeadThreshold is { } d ? d : FixedPoint2.New(combat.MaxHp);
        _thresholds.SetMobStateThreshold(uid, critical, MobState.Critical);
        _thresholds.SetMobStateThreshold(uid, dead, MobState.Dead);
    }

    private string Named(string name, List<CFMonsterTemplatePrototype> templates)
    {
        // Elite or weak first, as "elite zombie wolf", then the rest in the order they apply.
        var words = templates.Where(t => t.Adjustment != CFTemplateAdjustment.None)
            .Concat(templates.Where(t => t.Adjustment == CFTemplateAdjustment.None))
            .Select(t => Loc.GetString(t.Adjective))
            .ToList();
        words.Add(name);
        return string.Join(" ", words);
    }

    /// <summary>
    /// Gives the creature the look's glow, or takes it away. A creature with a light of its own keeps it as it is, and
    /// only a light a template gave is ever removed.
    /// </summary>
    private void Light(EntityUid uid, CFMonsterTemplateComponent comp, CFTemplateLook? look)
    {
        if (look is not { LightRadius: > 0 })
        {
            if (comp.AddedLight)
                _lights.RemoveLightDeferred(uid);
            comp.AddedLight = false;
            return;
        }

        if (!comp.AddedLight)
        {
            if (_lights.TryGetLight(uid, out _))
                return;

            comp.AddedLight = true;
        }

        var light = _lights.EnsureLight(uid);
        _lights.SetRadius(uid, look.LightRadius, light);
        _lights.SetColor(uid, look.LightColor, light);
        _lights.SetEnabled(uid, true, light);
    }

    private static CFTemplateLook? CombinedLook(List<CFMonsterTemplatePrototype> templates)
    {
        CFTemplateLook? look = null;
        foreach (var template in templates)
        {
            if (template.Look is not { } own)
                continue;

            look ??= new CFTemplateLook();
            look.Color = new Color(look.Color.R * own.Color.R, look.Color.G * own.Color.G, look.Color.B * own.Color.B);
            look.Alpha = Math.Min(look.Alpha, own.Alpha);
            if (own.LightRadius > look.LightRadius)
            {
                look.LightRadius = own.LightRadius;
                look.LightColor = own.LightColor;
            }
        }

        return look;
    }

    private void ApplyOne(EntityUid uid, CFMonsterTemplateComponent comp, CFCombatantComponent combat, CFMonsterTemplatePrototype template)
    {
        if (template.Adjustment != CFTemplateAdjustment.None)
        {
            var hp = CFTemplateRules.HitPoints(template.Adjustment, combat.Level);
            Numbers(uid, combat, template.Adjustment == CFTemplateAdjustment.Elite ? 2 : -2);
            combat.Level += CFTemplateRules.LevelStep(template.Adjustment, combat.Level);
            combat.MaxHp = Math.Max(1, combat.MaxHp + hp);
        }
        else
        {
            Numbers(uid, combat, template.Numbers);
            combat.Level += template.LevelStep;
        }

        var row = CFTemplateRules.Row(template.LevelTable, combat.Level);
        if (row != null)
            combat.MaxHp = Math.Max(1, combat.MaxHp + row.Hp);

        if (template.Saves != 0)
        {
            combat.PrintedFortitude += template.Saves;
            combat.PrintedReflex += template.Saves;
            combat.PrintedWill += template.Saves;
        }

        Traits(uid, template);
        Immunities(uid, template);
        Senses(uid, template);
        Languages(uid, template);
        Strikes(uid, template);

        foreach (var entry in template.Resistances)
        {
            var amount = entry.Immunity ? 9999
                : entry.ByLevel ? row?.Amount ?? CFTemplateRules.GhostTable(combat.Level)
                : entry.Amount;
            _bonuses.AddSourcedResistance(uid, ResistanceSource, new CFActiveResistance
            {
                DamageType = entry.DamageType,
                Amount = amount,
                Weakness = entry.Weakness,
            });
        }

        if (template.FlyFromHighestSpeed)
            combat.FlySpeedFeet = Math.Max(combat.FlySpeedFeet, combat.SpeedFeet);
        if (template.FlyFeet > 0 && combat.Level >= template.FlyFromLevel)
            combat.FlySpeedFeet = Math.Max(combat.FlySpeedFeet, template.FlyFeet);

        var swim = combat.Level >= 8 && template.SwimFeetFromEight > 0 ? template.SwimFeetFromEight : template.SwimFeet;
        if (swim > 0)
        {
            var walker = EnsureComp<CFTerrainWalkerComponent>(uid);
            walker.SwimFeet = Math.Max(walker.SwimFeet, swim);
            Dirty(uid, walker);
        }

        if (template.VoidHealing)
            EnsureComp<CFVoidHealingComponent>(uid);
        if (template.NoReactions && TryComp(uid, out CFCombatOptionsComponent? options))
            options.NoReactions = true;

        if (template.InnateConditions.Count > 0)
        {
            var innate = EnsureComp<CFInnateConditionsComponent>(uid);
            foreach (var (kind, value) in template.InnateConditions)
            {
                var now = Math.Max(innate.Conditions.GetValueOrDefault(kind), value);
                innate.Conditions[kind] = now;
                _conditions.SetMarker(uid, kind, now);
            }

            _conditions.RefreshMaxActions(uid);
        }

        foreach (var action in template.Actions)
        {
            if (_actions.AddAction(uid, action.Id) is { } added)
                comp.AddedActions.Add(added);
        }
    }

    private void Numbers(EntityUid uid, CFCombatantComponent combat, int step)
    {
        if (step == 0)
            return;

        combat.ArmorClass += step;
        combat.StrikeAdjustment += step;
        combat.PrintedAttack += step;
        combat.PrintedDamage += step;
        combat.PrintedRangedDamage += step;
        combat.PrintedFortitude += step;
        combat.PrintedReflex += step;
        combat.PrintedWill += step;
        combat.PrintedPerception += step;

        foreach (var skill in new List<string>(combat.PrintedSkills.Keys))
            combat.PrintedSkills[skill] += step;

        if (!TryComp(uid, out CFMonsterAttacksComponent? attacks))
            return;

        foreach (var each in attacks.Attacks)
        {
            each.Attack += step;
            each.Bonus += step;
        }

        Dirty(uid, attacks);
    }

    private void Traits(EntityUid uid, CFMonsterTemplatePrototype template)
    {
        if (template.AddTraits.Count == 0 && template.RemoveTraits.Count == 0)
            return;

        var traits = EnsureComp<CFTraitComponent>(uid);
        foreach (var trait in template.RemoveTraits)
            traits.Traits.Remove(trait);
        foreach (var trait in template.AddTraits)
            traits.Traits.Add(trait);

        Dirty(uid, traits);
    }

    private void Immunities(EntityUid uid, CFMonsterTemplatePrototype template)
    {
        if (template.ImmuneConditions.Count == 0 && template.ImmuneTraits.Count == 0
            && !template.ImmunePrecision && !template.ImmuneCriticalHits)
            return;

        var immunity = EnsureComp<CFConditionImmunityComponent>(uid);
        immunity.Conditions.UnionWith(template.ImmuneConditions);
        immunity.Traits.UnionWith(template.ImmuneTraits);
        immunity.Precision |= template.ImmunePrecision;
        immunity.CriticalHits |= template.ImmuneCriticalHits;
    }

    private void Senses(EntityUid uid, CFMonsterTemplatePrototype template)
    {
        if (!template.Darkvision && !template.LowLightVision && template.ImpreciseFeet <= 0)
            return;

        var senses = EnsureComp<CFSensesComponent>(uid);
        senses.Darkvision |= template.Darkvision;
        senses.LowLightVision |= template.LowLightVision;
        senses.ImpreciseFeet = Math.Max(senses.ImpreciseFeet, template.ImpreciseFeet);
        Dirty(uid, senses);
    }

    private void Languages(EntityUid uid, CFMonsterTemplatePrototype template)
    {
        if (template.Languages.Count == 0)
            return;

        var languages = EnsureComp<CFLanguagesComponent>(uid);
        foreach (var language in template.Languages)
        {
            if (!languages.Known.Contains(language))
                languages.Known.Add(language);
        }

        Dirty(uid, languages);
    }

    private void Strikes(EntityUid uid, CFMonsterTemplatePrototype template)
    {
        if (template.Strikes is not { } strikes)
            return;

        if (strikes.ReplaceType is { } replace && TryComp(uid, out CFCombatOptionsComponent? options)
                                                && options.NaturalType != string.Empty)
            options.NaturalType = replace.Id;

        if (!TryComp(uid, out CFMonsterAttacksComponent? attacks))
            return;

        foreach (var attack in attacks.Attacks)
        {
            if (strikes.ReplaceType is { } type)
                attack.DamageType = type.Id;

            if (strikes.ElementType is not { } element)
                continue;

            // Rage of Elements: one die of several becomes the element; a single die adds 1 of it.
            if (attack.Dice >= 2)
            {
                attack.Dice--;
                attack.OnHit.Add(new CFDamageEffect { Dice = 1, Die = attack.Die, DamageType = element });
            }
            else
            {
                attack.OnHit.Add(new CFDamageEffect { Flat = 1, DamageType = element });
            }
        }

        Dirty(uid, attacks);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFMonsterTemplateComponent> ent, ref ExaminedEvent args)
    {
        foreach (var id in ent.Comp.Templates)
        {
            if (_prototypes.TryIndex(id, out var template))
                args.PushMarkup(Loc.GetString("cf-template-examine", ("name", Loc.GetString(template.Name)),
                    ("description", Loc.GetString(template.Description))));
        }
    }
}
