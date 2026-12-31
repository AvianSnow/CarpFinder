using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFRetchActionComponent : Component;

[RegisterComponent]
public sealed partial class CFBrushDanderActionComponent : Component;

/// <summary>Keep the original DC and expiry of each source, even when a stronger effect masks it.</summary>
public sealed class CFSickness(EntityUid source, int dc, int value, TimeSpan until, HashSet<ProtoId<CFTraitPrototype>>? traits)
{
    public readonly EntityUid Source = source;
    public readonly int Dc = dc;
    public readonly HashSet<ProtoId<CFTraitPrototype>> Traits = traits == null ? new() : new(traits);
    public int Value = value;
    public TimeSpan Until = until;
}

public sealed partial class CFConditionSystem
{
    private static readonly EntProtoId Retch = "CFActRetch";
    private static readonly EntProtoId Brush = "CFActBrushDander";
    private const string SicknessSource = "condition:sickened";
    private static readonly CFBonusStat[] SicknessPenalties =
    {
        CFBonusStat.ArmorClass, CFBonusStat.AttackRoll, CFBonusStat.Saves,
        CFBonusStat.Perception, CFBonusStat.SkillChecks,
    };

    private void ApplySickened(EntityUid target, int value, float seconds, EntityUid source, int dc,
        HashSet<ProtoId<CFTraitPrototype>>? traits)
    {
        value = _reactions.AnswerSickened(target, value);
        if (value <= 0)
            return;

        if (dc <= 0)
            dc = CFCraftingRules.LevelDc(CompOrNull<CFCombatantComponent>(source)?.Level ?? 1);

        var cond = Ensure(target);
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        var effects = cond.Sicknesses ??= new();
        var existing = effects.Find(s => s.Source == source && s.Dc == dc && s.Value == value
            && (traits == null ? s.Traits.Count == 0 : s.Traits.SetEquals(traits)));
        if (existing == null)
            effects.Add(new CFSickness(source, dc, value, until, traits));
        else if (until > existing.Until)
            existing.Until = until;

        RefreshSickness(target, cond);
    }

    public void ApplyDander(EntityUid target)
    {
        if (IsImmune(target, CFConditionKind.Sickened) || _reactions.AnswerSickened(target, 1) <= 0)
            return;

        var cond = Ensure(target);
        cond.Dander = true;
        RefreshSickness(target, cond);
    }

    /// <summary>Check immunity and reactions on entry, once per attempt to inflict persistent sickness.</summary>
    public int AfflictionSickness(EntityUid uid, int value)
    {
        return IsImmune(uid, CFConditionKind.Sickened) ? 0 : _reactions.AnswerSickened(uid, value);
    }

    /// <summary>Keep independent ordinary effects when the affliction improves or ends.</summary>
    public void SetAfflictionSymptoms(EntityUid uid, int sickened, int slowed)
    {
        if (sickened == 0 && slowed == 0 && !HasComp<CFConditionComponent>(uid))
            return;

        var cond = Ensure(uid);
        if (cond.AfflictionSickened != sickened)
        {
            cond.AfflictionSickened = sickened;
            RefreshSickness(uid, cond);
        }

        if (slowed > 0 && IsImmune(uid, CFConditionKind.Slowed))
            slowed = 0;
        if (cond.AfflictionSlowed == slowed)
            return;

        cond.AfflictionSlowed = slowed;
        var value = Math.Max(slowed, cond.TimedSlowed);
        if (value > 0)
            cond.Values[CFConditionKind.Slowed] = value;
        else
            cond.Values.Remove(CFConditionKind.Slowed);
        RefreshMaxActions(uid);
        Dirty(uid, cond);
    }

    private void RefreshSickness(EntityUid uid, CFConditionComponent cond)
    {
        var worst = Math.Max(cond.AfflictionSickened, cond.Dander ? 1 : 0);
        if (cond.Sicknesses != null)
        {
            foreach (var sickness in cond.Sicknesses)
                worst = Math.Max(worst, sickness.Value);
        }

        if (worst != cond.SickenedValue)
        {
            cond.SickenedValue = worst;
            _bonuses.RemoveBonusesFrom(uid, SicknessSource);
            if (worst > 0)
            {
                foreach (var stat in SicknessPenalties)
                    _bonuses.AddPermanentBonus(uid, stat, CFBonusType.Status, -worst, source: SicknessSource, label: Loc.GetString("cf-hud-status-sickened"));
            }
            Dirty(uid, cond);
        }

        if (!_net.IsServer)
            return;

        var actions = EntityManager.System<SharedActionsSystem>();
        UpdateAction(ref cond.RetchAction, Retch, cond.Sicknesses is { Count: > 0 });
        UpdateAction(ref cond.BrushAction, Brush, cond.Dander);

        void UpdateAction(ref EntityUid? action, EntProtoId id, bool enabled)
        {
            if (enabled && !Exists(action))
                actions.AddAction(uid, ref action, id);
            else if (!enabled && action != null)
            {
                actions.RemoveAction(action);
                action = null;
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnRetch(Entity<CFRetchActionComponent> ent, ref CFActivityInstantEvent args)
    {
        var user = args.Performer;
        if (!_net.IsServer || args.Handled || !TryComp(user, out CFConditionComponent? cond)
            || cond.RetchAction != ent.Owner || cond.Sicknesses is not { Count: > 0 } effects)
            return;

        var strongest = effects[0];
        foreach (var effect in effects)
        {
            if (effect.Value > strongest.Value || effect.Value == strongest.Value && effect.Dc > strongest.Dc)
                strongest = effect;
        }

        args.Handled = true;
        var degree = RollDefense(user, CFDefenseType.Fortitude, strongest.Dc, out _, strongest.Traits);
        if (degree is CFDegree.Failure or CFDegree.CriticalFailure)
        {
            _popup.PopupEntity(Loc.GetString("cf-act-retch-no-change"), user, user);
            return;
        }

        strongest.Value -= degree == CFDegree.CriticalSuccess ? 2 : 1;
        if (strongest.Value <= 0)
            effects.Remove(strongest);
        RefreshSickness(user, cond);
        _popup.PopupEntity(Loc.GetString("cf-act-retch-better"), user, user);
    }

    [SubscribeLocalEvent]
    private void OnBrush(Entity<CFBrushDanderActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (!_net.IsServer || args.Handled || !TryComp(args.Performer, out CFConditionComponent? cond)
            || cond.BrushAction != ent.Owner || !cond.Dander)
            return;

        args.Handled = true;
        cond.Dander = false;
        RefreshSickness(args.Performer, cond);
    }
}
