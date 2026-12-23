using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Actions;

public sealed partial class CFManeuverSystem
{
    private enum FlurryMode : byte
    {
        Strike = 1,
        Grapple,
        Reposition,
        Shove,
        Trip,
    }

    private static readonly EntProtoId FlurryFollowup = "CFActFlurryFollowup";
    private static readonly EntProtoId ManeuverOnly = "CFActFlurryFollowupManeuverOnly";
    [Dependency] private SharedActionsSystem _flurryActions = default!;
    private (EntityUid User, EntityUid Target)? _flurryPull;

    private bool KnowsFlurry(EntityUid user)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.Flurry == true
            && EntityManager.System<CFCharacterFeatureSystem>().HasFeat(user, "CFFlurryofManeuvers");
    }

    private bool CurrentFlurry(EntityUid user, CFFlurryPendingComponent pending)
    {
        return _timing.CurTime < pending.Expires && _mobState.IsAlive(user) && KnowsFlurry(user)
            && CompOrNull<ActionComponent>(pending.Source)?.AttachedEntity == user
            && CompOrNull<ActionComponent>(pending.Followup)?.AttachedEntity == user;
    }

    private void UpdateFlurries()
    {
        var query = EntityQueryEnumerator<CFFlurryPendingComponent>();
        while (query.MoveNext(out var user, out var pending))
        {
            if (!CurrentFlurry(user, pending))
                CancelFlurry(user);
        }
    }

    public void CancelFlurry(EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (TryComp(user, out CFFlurryPendingComponent? pending))
        {
            RemComp<CFFlurryPendingComponent>(user);
            _flurryActions.RemoveAction(pending.Followup);
        }

        var ev = new CFFlurryContinueEvent();
        RaiseLocalEvent(user, ref ev);
    }

    private bool CanFlurry(Entity<CFFlurryManeuversComponent> action, EntityUid user, EntityUid target, out FlurryMode mode)
    {
        mode = (FlurryMode) Comp<CFModeChoiceComponent>(action).Chosen;
        if (CompOrNull<ActionComponent>(action)?.AttachedEntity != user || !KnowsFlurry(user)
            || !HasStats(user) || !HasStats(target) || !HasComp<CFActionPoolComponent>(user)
            || user == target || !_mobState.IsAlive(user) || !IsEnemy(user, target) || _conditions.CannotActHostile(user)
            || _conditions.Incapacitated(user) || _conditions.IsConfused(user)
            || _conditions.IsCharmedAgainst(user, target) || _conditions.Has(user, CFConditionKind.Restrained))
            return false;

        if (action.Comp.Followup)
        {
            if (!TryComp(user, out CFFlurryPendingComponent? pending) || pending.Followup != action.Owner
                || !CurrentFlurry(user, pending) || mode == FlurryMode.Strike && pending.FirstWasStrike)
                return false;
        }
        else if (!_actions.CanFlourish(user) || !_actions.CanAffordActions(user, 1))
            return false;

        var reach = CFFlanking.DefaultReachFeet;
        if (mode == FlurryMode.Strike)
        {
            reach = Math.Max(reach, _strikes.UnarmedStats(user, target).Traits.Reach);
        }
        else
        {
            if (!_sizes.CanManeuver(user, target))
                return false;
            var free = _hands.CountFreeHands(user) > 0;
            switch (mode)
            {
                case FlurryMode.Grapple:
                    if (!_conditions.IsGrabbing(user, target)
                        && (!free || !HasComp<PullableComponent>(target) || _pulling.GetPulling(user) != null
                            || _pulling.GetPuller(target) != null || !_pulling.CanPull(user, target)))
                        return false;
                    break;
                case FlurryMode.Reposition:
                    if (!free && !_conditions.IsGrabbing(user, target)
                        || CompOrNull<BuckleComponent>(target)?.Buckled == true
                        || !TryComp(target, out PhysicsComponent? body) || body.BodyType == BodyType.Static)
                        return false;
                    break;
                case FlurryMode.Shove:
                case FlurryMode.Trip:
                    if (mode == FlurryMode.Trip && !CanTrip(user, target))
                        return false;
                    if (_hands.TryGetActiveItem(user, out var held) && _activities.CanUseManeuverWeapon(held.Value)
                        && (mode == FlurryMode.Trip ? _weapons.Traits(held.Value).Trip : _weapons.Traits(held.Value).Shove))
                        reach = _weapons.ReachFeet(held.Value);
                    else if (!free)
                        return false;
                    break;
                default:
                    return false;
            }
        }

        return InReach(user, target, reach)
            && _interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f);
    }

    [SubscribeLocalEvent]
    private void OnFlurryAttempt(Entity<CFFlurryManeuversComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && args.Target is { } target && !CanFlurry(ent, args.User, target, out _))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-flurry-invalid");
        }
    }

    [SubscribeLocalEvent]
    private void OnFlurry(Entity<CFFlurryManeuversComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (!CanFlurry(ent, user, target, out var mode))
            return;

        var source = ent.Owner;
        var pool = Comp<CFActionPoolComponent>(user);
        if (ent.Comp.Followup)
        {
            var pending = Comp<CFFlurryPendingComponent>(user);
            source = pending.Source;
            // Stamina may regenerate while aiming. Both attacks still belong to the same Flurry.
            pool.MapAttacks = Math.Max(pool.MapAttacks, pending.Attacks);
            Dirty(user, pool);
        }

        // Consume before any roll or reaction. A Reposition from this attack gets a fresh placement.
        CancelFlurry(user);
        args.Handled = true;
        switch (mode)
        {
            case FlurryMode.Strike:
                _strikes.PerformStrike(user, target, _strikes.UnarmedStats(user, target), user, melee: true);
                break;
            case FlurryMode.Grapple:
                FlurryGrapple(user, target);
                break;
            case FlurryMode.Reposition:
                if (ResolveReposition(user, target, out var feet))
                {
                    var move = new CFFlurryRepositionEvent(target, source, feet);
                    RaiseLocalEvent(user, ref move);
                }
                break;
            case FlurryMode.Shove:
                Shove(user, target);
                break;
            case FlurryMode.Trip:
                Trip(user, target);
                break;
        }

        if (ent.Comp.Followup || !_mobState.IsAlive(user) || !KnowsFlurry(user)
            || CompOrNull<ActionComponent>(source)?.AttachedEntity != user)
            return;

        var strike = mode == FlurryMode.Strike;
        if (_flurryActions.AddAction(user, strike ? ManeuverOnly : FlurryFollowup) is not { } followup)
            return;
        var offer = EnsureComp<CFFlurryPendingComponent>(user);
        offer.Source = source;
        offer.Followup = followup;
        offer.FirstWasStrike = strike;
        offer.Attacks = pool.MapAttacks;
        offer.Expires = _timing.CurTime + CFBonusSystem.Round;
        _popup.PopupEntity(Loc.GetString("cf-flurry-followup"), user, user);
    }

    private void FlurryGrapple(EntityUid user, EntityUid target)
    {
        // Stock skips PullAttemptEvent for an existing pull. Refresh the hold with a new check.
        if (_conditions.IsGrabbing(user, target))
        {
            if (!ResolveGrapple(user, target))
                _conditions.ReleaseGrab(target);
            return;
        }

        _flurryPull = (user, target);
        try
        {
            _pulling.TryStartPull(user, target);
        }
        finally
        {
            _flurryPull = null;
        }
    }
}
