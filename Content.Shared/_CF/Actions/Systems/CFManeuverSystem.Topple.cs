using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Actions;

public sealed partial class CFManeuverSystem
{
    private const int ToppleFeet = 10;

    private bool ToppleCoolingDown(EntityUid user)
        => TryComp(user, out CFToppleCooldownComponent? cooldown) && _timing.CurTime < cooldown.Until;

    /// <summary>Called after a standalone Trip took its action and actually knocked a larger foe prone.</summary>
    public void RecordTopple(EntityUid user, EntityUid target, int d20, int total)
    {
        if (!_net.IsServer || d20 is < 1 or > 20 || _sizes.Size(target) <= _sizes.Size(user)
            || !_conditions.IsProne(target) || ToppleCoolingDown(user))
            return;

        foreach (var action in _flurryActions.GetActions(user))
        {
            if (!HasComp<CFToppleTheTitansComponent>(action.Owner) || action.Comp.AttachedEntity != user)
                continue;

            var pending = EnsureComp<CFTopplePendingComponent>(user);
            pending.Action = action.Owner;
            pending.Target = target;
            pending.Center = _transform.GetMapCoordinates(target);
            pending.D20 = d20;
            pending.Total = total;
            pending.Expires = _timing.CurTime + CFBonusSystem.Round;
            _popup.PopupEntity(Loc.GetString("cf-topple-ready"), user, user);
            return;
        }
    }

    [SubscribeLocalEvent]
    private void OnToppleSpent(Entity<CFTopplePendingComponent> ent, ref CFActionsSpentEvent args)
    {
        if (args.Actions > 0)
            RemComp<CFTopplePendingComponent>(ent.Owner);
    }

    private bool CurrentTopple(EntityUid user, CFTopplePendingComponent pending)
    {
        return _timing.CurTime < pending.Expires && _mobState.IsAlive(user)
            && !TerminatingOrDeleted(pending.Action)
            && CompOrNull<ActionComponent>(pending.Action)?.AttachedEntity == user
            && _transform.GetMapCoordinates(user).MapId == pending.Center.MapId;
    }

    private void UpdateTopples()
    {
        var query = EntityQueryEnumerator<CFTopplePendingComponent>();
        while (query.MoveNext(out var user, out var pending))
        {
            if (!CurrentTopple(user, pending))
                RemComp<CFTopplePendingComponent>(user);
        }
    }

    private bool CanTopple(EntityUid user, EntityUid action)
    {
        return TryComp(user, out CFTopplePendingComponent? pending)
            && pending.Action == action && CurrentTopple(user, pending) && !ToppleCoolingDown(user)
            && HasComp<CFActionPoolComponent>(user) && _actions.CanAffordActions(user, 1)
            && !_conditions.Incapacitated(user) && !_conditions.CannotActHostile(user)
            && !_conditions.IsConfused(user) && !_conditions.Has(user, CFConditionKind.Restrained);
    }

    [SubscribeLocalEvent]
    private void OnToppleAttempt(Entity<CFToppleTheTitansComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && !CanTopple(args.User, ent.Owner))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-topple-invalid");
        }
    }

    [SubscribeLocalEvent]
    private void OnTopple(Entity<CFToppleTheTitansComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        if (!CanTopple(user, ent.Owner))
            return;

        // Consume before damage triggers reactions. The radial action pays the single action.
        var pending = Comp<CFTopplePendingComponent>(user);
        args.Handled = true;
        RemComp<CFTopplePendingComponent>(user);
        EnsureComp<CFToppleCooldownComponent>(user).Until = _timing.CurTime + TimeSpan.FromMinutes(1);

        // Measure the emanation and line of effect from the original fall, including diagonal tiles.
        var targets = _effects.CollectArea(user, CFAreaShape.Emanation, ToppleFeet, pending.Center, pending.Center,
            atPoint: true, includeCenter: true, selfAllowed: false, CFTargetFilter.Enemies, lineOfEffect: true);
        foreach (var target in targets)
        {
            if (target == pending.Target || !HasComp<CFCombatantComponent>(target) || !_mobState.IsAlive(target))
                continue;

            if (_conditions.IsCharmedAgainst(user, target) || !_sizes.CanManeuver(user, target)
                || _conditions.IsProne(target) || _conditions.IsImmune(target, CFConditionKind.Prone))
                continue;

            // Keep the original natural die for degree shifts. No new roll, MAP, or failure backlash.
            var dc = _conditions.HoldsFast(target, 10 + _conditions.DefenseModifier(target, CFDefenseType.Reflex)
                + _bonuses.Total(target, CFBonusStat.ManeuverDc));
            var degree = CFDegrees.DegreeOfSuccess(pending.D20, pending.Total - pending.D20, dc);
            if (degree.IsSuccess())
                ResolveTrip(user, target, degree);
        }
    }
}
