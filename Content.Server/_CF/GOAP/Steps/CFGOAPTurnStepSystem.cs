using Content.Server.CF.GOAP.Combat;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Actions;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.GOAP;
using Content.Shared.CombatMode;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>
/// Fights in turns. It keeps beside its target while its pool refills, and once the pool is full plans the turn as a
/// whole (<see cref="CFGOAPTurnPlanner"/>) and spends it in one burst, each part as soon as the last is done. A part
/// that cannot be done drops the rest, and it waits for the next full pool. With its target gone the step is over.
/// </summary>
public sealed partial class CFGOAPTurnStepSystem : CFGOAPStepSystem
{
    /// <summary>How long a Strike has to land before the burst is given up.</summary>
    private static readonly TimeSpan PartTimeout = TimeSpan.FromSeconds(3);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private CFMonsterAttackSystem _attacks = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedActionsSystem _actionSystem = default!;
    [Dependency] private CFSpellSystem _spells = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Turn;

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        var turn = EnsureComp<CFGOAPTurnComponent>(ent);
        turn.Parts.Clear();
        turn.Done = false;
        if (action.AidOnly || ent.Comp.Target is not { } target)
            return;

        _combatMode.SetInCombatMode(ent, true);

        // A turn in reach keeps beside its foe. A caster's turn from afar stays where it is.
        if (!action.FromRange)
            Steering.Engage(ent, target);
    }

    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        // A fight needs its foe. An aid turn needs nobody in particular.
        EntityUid? target = ent.Comp.Target is { } foe && !TerminatingOrDeleted(foe) ? foe : null;
        if (!action.AidOnly && target == null)
            return true;

        var turn = EnsureComp<CFGOAPTurnComponent>(ent);
        if (turn.Index >= turn.Parts.Count)
        {
            Drop(ent, turn);
            if (turn.Done)
                return true;

            if (_actions.ReadyCount(ent) < FullPool(ent))
                return false;

            if (!_tactics.PlanTurn(ent, turn.Parts, out _, action.AidOnly, !action.FromRange))
                return action.AidOnly;

            turn.Index = 0;
            turn.PartStarted = false;
            turn.Continuing = false;
            turn.Done = action.AidOnly;
        }
        else if (turn.Index > 0 && !turn.PartStarted && !Replan(ent, turn, action))
        {
            return action.AidOnly;
        }

        RunPart(ent, turn, target);
        return false;
    }

    public override void End(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        RemComp<CFGOAPMeleeComponent>(ent);
        RemComp<CFGOAPTurnComponent>(ent);
    }

    /// <summary>
    /// Something the burst did not plan took actions from it, such as the Grab after a monster's hit. The rest is planned
    /// again from what is left, at the penalty it stands at. False when nothing is left worth doing.
    /// </summary>
    private bool Replan(Entity<CFGOAPComponent> ent, CFGOAPTurnComponent turn, CFGOAPActionPrototype action)
    {
        var left = 0;
        for (var i = turn.Index; i < turn.Parts.Count; i++)
        {
            left += Math.Max(1, turn.Parts[i].Cost);
        }

        var ready = _actions.ReadyCount(ent);
        if (ready >= left)
            return true;

        var stage = Math.Min(2, CompOrNull<CFActionPoolComponent>(ent)?.MapAttacks ?? 0);
        if (ready <= 0 || !_tactics.PlanTurn(ent, turn.Parts, out _, action.AidOnly, !action.FromRange, ready, stage))
        {
            Drop(ent, turn);
            return false;
        }

        turn.Index = 0;
        turn.PartStarted = false;
        return true;
    }

    private void RunPart(Entity<CFGOAPComponent> ent, CFGOAPTurnComponent turn, EntityUid? foe)
    {
        var option = turn.Parts[turn.Index];
        var part = option.Part;
        if (part != CFGOAPTurnPart.Cast && foe == null)
        {
            Drop(ent, turn);
            return;
        }

        var target = foe ?? default;
        var now = _timing.CurTime;
        if (!turn.PartStarted)
        {
            turn.PartStarted = true;
            turn.PartSince = now;
            turn.Paid = false;
            if (part == CFGOAPTurnPart.Strike)
            {
                _attacks.PickFor(ent.Owner, target);
                EnsureComp<CFGOAPMeleeComponent>(ent).Target = target;

                // The weapon's own rate would space a burst out to one swing a second, as any monster fights. The
                // actions are what limit it: a burst spends them as fast as it has them.
                if (turn.Continuing && _melee.TryGetWeapon(ent, out var weaponUid, out var weapon) && weapon.NextAttack > now)
                {
                    weapon.NextAttack = now;
                    DirtyField(weaponUid, weapon, nameof(MeleeWeaponComponent.NextAttack));
                }
            }
        }

        // The turn was thought through before the first part, so the rest come back to back.
        if (turn.Continuing)
            _actions.SkipThinking(ent);

        switch (part)
        {
            case CFGOAPTurnPart.Strike:
                if (turn.Paid)
                    Next(ent, turn);
                else if (now - turn.PartSince > PartTimeout)
                    Drop(ent, turn);
                break;

            case CFGOAPTurnPart.Demoralize:
            case CFGOAPTurnPart.Feint:
                if (_actions.StillThinking(ent))
                    return;

                _actions.FinishThinking(ent);
                var basic = part == CFGOAPTurnPart.Feint ? CFBasicAction.Feint : CFBasicAction.Demoralize;
                if (_maneuvers.TryUse(ent, basic, target))
                    Next(ent, turn);
                else
                    Drop(ent, turn);
                break;

            case CFGOAPTurnPart.RaiseShield:
                if (_shields.TryGetUsableShield(ent, out var shield) && !shield.Comp.Raised)
                    _interaction.UseInHandInteraction(ent, shield);

                Next(ent, turn);
                break;

            case CFGOAPTurnPart.Cast:
                if (option.Cast is { } cast && Cast(ent, cast))
                    Next(ent, turn);
                else
                    Drop(ent, turn);
                break;

            case CFGOAPTurnPart.Ability:
                if (option.Ability is { } ability && UseAbility(ent, ability, option.Cost))
                    Next(ent, turn);
                else
                    Drop(ent, turn);
                break;
        }
    }

    /// <summary>
    /// Casts through the same action a player clicks, so the actions, the slot and the spell's own rules are the real
    /// ones. The mode is set on the wheel first, as a player's pick is.
    /// </summary>
    private bool Cast(EntityUid uid, CFGOAPCastChoice cast)
    {
        if (TerminatingOrDeleted(cast.Spell)
            || cast.Target is { } aimed && (TerminatingOrDeleted(aimed) || _mobState.IsDead(aimed))
            || !TryComp(cast.Spell, out ActionComponent? action)
            || !TryComp(cast.Spell, out CFSpellComponent? spell)
            || !_spells.HasSlot(uid, (cast.Spell, spell))
            || !_actions.CanAffordActions(uid, cast.Actions))
        {
            return false;
        }

        if (cast.Mode != 0 && TryComp(cast.Spell, out CFModeChoiceComponent? modes))
            modes.Chosen = cast.Mode;

        BaseActionEvent ev;
        if (HasComp<EntityTargetActionComponent>(cast.Spell))
        {
            if (cast.Target is not { } target)
                return false;

            ev = new CFSpellCastTargetEvent { Target = target };
        }
        else if (HasComp<WorldTargetActionComponent>(cast.Spell))
        {
            ev = new CFSpellCastAreaEvent { Target = Transform(uid).Coordinates };
        }
        else
        {
            ev = new CFSpellCastInstantEvent();
        }

        _actionSystem.PerformAction(uid, (cast.Spell, action), ev);
        return ev.Handled;
    }

    /// <summary>An instant action of its own, such as a screech, used as a player's click would.</summary>
    private bool UseAbility(EntityUid uid, EntityUid ability, int cost)
    {
        if (TerminatingOrDeleted(ability)
            || !TryComp(ability, out ActionComponent? action)
            || _actionSystem.IsCooldownActive(action)
            || !_actions.CanAffordActions(uid, cost))
        {
            return false;
        }

        var ev = new CFActivityInstantEvent();
        _actionSystem.PerformAction(uid, (ability, action), ev);
        return ev.Handled;
    }

    /// <summary>
    /// A Strike part is done once it has swung. An action spent on anything else meanwhile (standing up, Escape, the
    /// Grab after a monster's hit) is not the Strike.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnSwing(Entity<CFGOAPTurnComponent> ent, ref MeleeAttackEvent args)
    {
        var turn = ent.Comp;
        if (!turn.PartStarted || turn.Index >= turn.Parts.Count || turn.Parts[turn.Index].Part != CFGOAPTurnPart.Strike)
            return;

        turn.Paid = true;

        // Off at once, so the melee loop cannot swing a second time before the next part begins.
        StopSwinging(ent);
    }

    private void StopSwinging(EntityUid uid)
    {
        if (HasComp<CFGOAPMeleeComponent>(uid))
            RemCompDeferred<CFGOAPMeleeComponent>(uid);
    }

    private void Next(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        turn.Index++;
        turn.PartStarted = false;
        turn.Continuing = true;
    }

    /// <summary>The rest of the burst is dropped; the next is planned once the pool is full again.</summary>
    private void Drop(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        turn.Parts.Clear();
        turn.Index = 0;
        turn.PartStarted = false;
        turn.Continuing = false;
    }

    private int FullPool(EntityUid uid)
    {
        if (!TryComp(uid, out CFActionPoolComponent? pool))
            return 0;

        return pool.StaminaPerAction <= 0f
            ? pool.MaxActions
            : (int) MathF.Floor(CFActionPoolSystem.MaxStamina(pool) / pool.StaminaPerAction + 0.001f);
    }
}
