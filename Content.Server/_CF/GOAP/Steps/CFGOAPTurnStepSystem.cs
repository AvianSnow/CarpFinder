using Content.Server.CF.GOAP.Combat;
using Content.Server.CF.GOAP.Steering;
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
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using System.Numerics;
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

    /// <summary>How long a Step out of reach may take before the turn goes on from where it stands.</summary>
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How far a Step goes, in tiles: out of a 5-foot reach from beside the foe.</summary>
    private const float StepTiles = 1.5f;

    /// <summary>How near the cover tile counts as there, in tiles.</summary>
    private const float ArrivedTiles = 0.35f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private CFMonsterAttackSystem _attacks = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedActionsSystem _actionSystem = default!;
    [Dependency] private CFSpellSystem _spells = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedWieldableSystem _wieldable = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Turn;

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        var turn = EnsureComp<CFGOAPTurnComponent>(ent);
        turn.Parts.Clear();
        turn.Done = false;
        if (action.AidOnly || ent.Comp.Target is not { } target)
            return;

        _combatMode.SetInCombatMode(ent, true);

        // A turn in reach keeps beside its foe. A caster's or an archer's turn from afar stays where it is.
        if (!action.FromRange)
            Steering.Engage(ent, target);
        else
            Steering.Hold(ent);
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
        RemComp<CFGOAPRangedComponent>(ent);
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
            left += CFGOAPTurnPlanner.CostOf(turn.Parts[i]);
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
            else if (part == CFGOAPTurnPart.Step && _tactics.TryFoeInReach(ent, out var threat))
            {
                // Paid before it is taken, as a player's Step is: with no player it would count as a Stride and provoke.
                if (!_reactions.TryStep(ent, StepTimeout))
                {
                    Next(ent, turn);
                    return;
                }

                var here = _transform.GetWorldPosition(ent);
                var away = here - _transform.GetWorldPosition(threat);
                if (away.LengthSquared() < 0.0001f)
                    away = new Vector2(1f, 0f);

                Steering.MoveTo(ent, here + Vector2.Normalize(away) * StepTiles, CFGOAPFeltMobs.Ignore);
            }
            else if (part == CFGOAPTurnPart.Stride && option.Spot is { } spot)
            {
                Steering.MoveTo(ent, spot, CFGOAPFeltMobs.Ignore);
            }
            else if (part == CFGOAPTurnPart.Shoot)
            {
                // The bow keeps its own rate, a shot a second as a player's: a burst of shots takes that long.
                EnsureComp<CFGOAPRangedComponent>(ent).Target = target;
            }
        }

        // The turn was thought through before the first part, so the rest come back to back.
        if (turn.Continuing)
            _actions.SkipThinking(ent);

        switch (part)
        {
            case CFGOAPTurnPart.Strike:
            case CFGOAPTurnPart.Shoot:
                if (part == CFGOAPTurnPart.Shoot)
                    Wield(ent);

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

            case CFGOAPTurnPart.TakeCover:
                // The obstacle may have moved or been destroyed since the plan was made.
                _maneuvers.TryUse(ent, CFBasicAction.TakeCover);
                Next(ent, turn);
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

            case CFGOAPTurnPart.Step:
                // Out of reach, or long enough trying: the turn goes on from where it stands.
                if (!_tactics.TryFoeInReach(ent, out _) || now - turn.PartSince > StepTimeout)
                {
                    Steering.Hold(ent);
                    Next(ent, turn);
                }
                break;

            case CFGOAPTurnPart.Stride:
                if (option.Spot is not { } to
                    || (_transform.GetWorldPosition(ent) - to).Length() <= ArrivedTiles
                    || now - turn.PartSince > PartTimeout)
                {
                    Steering.Hold(ent);
                    Next(ent, turn);
                }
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
            || !TryComp(cast.Spell, out ActionComponent? action)
            || !action.Enabled || _actionSystem.IsCooldownActive(action)
            || !TryComp(cast.Spell, out CFSpellComponent? spell)
            || !_spells.HasSlot(uid, (cast.Spell, spell))
            || !_actions.CanAffordActions(uid, cast.Actions))
        {
            return false;
        }

        var modes = CompOrNull<CFModeChoiceComponent>(cast.Spell);
        var previous = modes?.Chosen ?? 0;
        if (modes != null)
            modes.Chosen = cast.Mode;

        if (cast.Target is { } aimed && (TerminatingOrDeleted(aimed) || _mobState.IsDead(aimed)
            || !_tactics.CanStillAim(uid, cast.Spell, aimed)))
        {
            if (modes != null)
                modes.Chosen = previous;
            return false;
        }

        BaseActionEvent ev;
        if (HasComp<EntityTargetActionComponent>(cast.Spell))
        {
            if (cast.Target is not { } target)
                return false;

            ev = new CFSpellCastTargetEvent { Target = target };
        }
        else if (HasComp<WorldTargetActionComponent>(cast.Spell))
        {
            ev = new CFSpellCastAreaEvent { Target = Transform(cast.Target ?? uid).Coordinates };
        }
        else
        {
            ev = new CFSpellCastInstantEvent();
        }

        _actionSystem.PerformAction(uid, (cast.Spell, action), ev);
        return ev.Handled;
    }

    /// <summary>Use the same action as a player and recheck the song's target after any movement.</summary>
    private bool UseAbility(EntityUid uid, EntityUid ability, int cost)
    {
        if (TerminatingOrDeleted(ability)
            || !TryComp(ability, out ActionComponent? action)
            || _actionSystem.IsCooldownActive(action)
            || !_actions.CanAffordActions(uid, cost))
        {
            return false;
        }

        BaseActionEvent ev;
        if (HasComp<CFGoblinWarSongComponent>(ability))
        {
            if (_tactics.WarSongTarget(uid, ability) is not { } foe)
                return false;
            ev = new CFActivityTargetEvent { Target = foe };
        }
        else
            ev = new CFActivityInstantEvent();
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

    /// <summary>The ranged loop stops between bursts, and before any part that is not a shot.</summary>
    private void StopShooting(EntityUid uid)
    {
        if (HasComp<CFGOAPRangedComponent>(uid))
            RemCompDeferred<CFGOAPRangedComponent>(uid);
    }

    /// <summary>A bow is wielded before it shoots. Tried each tick, since its use delay can refuse the first try.</summary>
    private void Wield(EntityUid uid)
    {
        if (_gun.TryGetGun(uid, out var gun)
            && TryComp(gun, out WieldableComponent? wieldable)
            && !wieldable.Wielded)
            _wieldable.TryWield((gun, wieldable), uid);
    }

    /// <summary>A Shoot part is done once the shot leaves.</summary>
    [SubscribeLocalEvent]
    private void OnShot(Entity<CFGOAPTurnComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        var turn = ent.Comp;
        if (turn.PartStarted && turn.Index < turn.Parts.Count && turn.Parts[turn.Index].Part == CFGOAPTurnPart.Shoot)
            turn.Paid = true;
    }

    private void Next(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        turn.Index++;
        turn.PartStarted = false;
        turn.Continuing = true;
        if (turn.Index >= turn.Parts.Count || turn.Parts[turn.Index].Part != CFGOAPTurnPart.Shoot)
            StopShooting(uid);
    }

    /// <summary>The rest of the burst is dropped; the next is planned once the pool is full again.</summary>
    private void Drop(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        StopShooting(uid);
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
