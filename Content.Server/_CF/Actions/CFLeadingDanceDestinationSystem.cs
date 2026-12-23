using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Actions;

[RegisterComponent]
public sealed partial class CFLeadingDanceOfferComponent : Component
{
    public EntityUid Action;
    public EntityUid Source;
    public EntityUid Target;
    public MapCoordinates Origin;
    public MapCoordinates Start;
    public int Feet;
    public bool Paired;
    public TimeSpan Expires;
}

/// <summary>The Performance check paid for this move. Only its dancer chooses a destination.</summary>
public sealed partial class CFLeadingDanceDestinationSystem : EntitySystem
{
    private static readonly EntProtoId Destination = "CFActLeadingDanceDestination";
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFRepositionSystem _paths = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnResult(Entity<CFCombatantComponent> ent, ref CFLeadingDanceMoveEvent args)
    {
        var user = ent.Owner;
        if (TryComp(user, out CFLeadingDanceOfferComponent? old))
            Close(user, old);

        if (args.Feet is not (5 or 10) || TerminatingOrDeleted(args.Target) || !HasComp<CFLeadingDanceComponent>(args.Source)
            || CompOrNull<ActionComponent>(args.Source)?.AttachedEntity != user
            || !CanTravel(user, args.Target, args.Paired)
            || _actions.AddAction(user, Destination) is not { } action)
            return;

        var offer = EnsureComp<CFLeadingDanceOfferComponent>(user);
        offer.Source = args.Source;
        offer.Action = action;
        offer.Target = args.Target;
        offer.Paired = args.Paired;
        offer.Origin = _transform.GetMapCoordinates(user);
        offer.Start = _transform.GetMapCoordinates(args.Target);
        offer.Feet = args.Feet;
        offer.Expires = _timing.CurTime + CFBonusSystem.Round;
        _popup.PopupEntity(Loc.GetString("cf-leading-dance-choose", ("feet", offer.Feet)), user, user);
    }

    private bool CanTravel(EntityUid user, EntityUid target, bool paired)
    {
        if (!_mobs.IsAlive(user) || !_blocker.CanMove(user) || _conditions.IsProne(user)
            || CompOrNull<CFConditionComponent>(user)?.Grabbed == true
            || !TryComp(user, out PhysicsComponent? leader) || leader.BodyType == BodyType.Static
            || _conditions.Incapacitated(user) || _conditions.Has(user, CFConditionKind.Immobilized)
            || _conditions.Has(user, CFConditionKind.Restrained) || CompOrNull<BuckleComponent>(user)?.Buckled == true)
            return false;

        return !paired || user != target && !TerminatingOrDeleted(target) && _mobs.IsAlive(target)
            && _factions.CanHarm(user, target) && !_conditions.CannotActHostile(user)
            && !_conditions.IsCharmedAgainst(user, target) && !_conditions.IsConfused(user)
            && TryComp(target, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && CompOrNull<BuckleComponent>(target)?.Buckled != true
            && _interaction.InRangeUnobstructed(user, target, CFEffectSystem.AdjacentFeet / CFAreaGrid.FeetPerTile);
    }

    private bool Current(EntityUid user, CFLeadingDanceOfferComponent offer)
    {
        return _timing.CurTime < offer.Expires && !TerminatingOrDeleted(offer.Source)
            && CompOrNull<ActionComponent>(offer.Source) is { Enabled: true } action && action.AttachedEntity == user
            && CompOrNull<ActionComponent>(offer.Action)?.AttachedEntity == user
            && offer.Origin.InRange(_transform.GetMapCoordinates(user), 0.2f)
            && CanTravel(user, offer.Target, offer.Paired)
            && (!offer.Paired || offer.Start.InRange(_transform.GetMapCoordinates(offer.Target), 0.2f));
    }

    private void Close(EntityUid user, CFLeadingDanceOfferComponent offer)
    {
        RemComp<CFLeadingDanceOfferComponent>(user);
        _actions.RemoveAction(offer.Action);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CFLeadingDanceOfferComponent>();
        while (query.MoveNext(out var user, out var offer))
        {
            if (offer.Feet == 0 || !Current(user, offer))
                Close(user, offer);
        }
    }

    [SubscribeLocalEvent]
    private void OnDestination(Entity<CFLeadingDanceDestinationComponent> ent, ref CFLeadingDanceDestinationEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !TryComp(user, out CFLeadingDanceOfferComponent? offer) || offer.Action != ent.Owner
            || offer.Feet == 0 || !Current(user, offer) || Transform(user).GridUid is not { } grid
            || !TryComp(grid, out MapGridComponent? map))
            return;

        var origin = _transform.GetMapCoordinates(user);
        var aim = _transform.ToMapCoordinates(args.Target);
        if (origin.MapId != aim.MapId || !float.IsFinite(aim.Position.LengthSquared()))
            return;

        if (_maps.WorldToTile(grid, map, origin.Position) == _maps.WorldToTile(grid, map, aim.Position))
        {
            args.Handled = true;
            offer.Feet = 0;
            return;
        }

        var target = offer.Target;
        var start = offer.Paired ? _transform.GetMapCoordinates(target) : origin;
        var offset = CFRepositionSystem.Limit(origin.Position, aim.Position, offer.Feet) - origin.Position;
        bool Clear(Vector2 delta)
        {
            return _paths.ClearTravel(user, origin, new MapCoordinates(origin.Position + delta, origin.MapId),
                       offer.Paired ? target : null)
                && (!offer.Paired || _paths.ClearTravel(target, start,
                    new MapCoordinates(start.Position + delta, start.MapId), user));
        }

        // A critical success can stop at the first square when either second square is blocked.
        if (!Clear(offset))
        {
            if (offset.LengthSquared() <= 1f || !Clear(offset = Vector2.Normalize(offset)))
            {
                _popup.PopupEntity(Loc.GetString("cf-leading-dance-blocked"), user, user);
                return;
            }
        }

        // Consume before reactions. Remove the action after its event has returned.
        args.Handled = true;
        offer.Feet = 0;
        if (offer.Paired && EntityManager.System<CFBladeBrakeSystem>().Limit(target, offset.LengthSquared() > 1f ? 10 : 5) == 0)
            return;

        var end = new MapCoordinates(origin.Position + offset, origin.MapId);
        foreach (var (watcher, sensor) in _lookup.GetEntitiesInRange<CFFlankSensorComponent>(origin, 6f))
        {
            if (watcher == user || offer.Paired && watcher == target || !_sizes.InReach(watcher, user, sensor.ReachFeet)
                || Vector2.Distance(_transform.GetWorldPosition(watcher), end.Position) <= _sizes.ReachTo(watcher, user, sensor.ReachFeet))
                continue;

            _reactions.AnswerMovement(watcher, user);
            if (TerminatingOrDeleted(user) || !Current(user, offer)
                || !origin.InRange(_transform.GetMapCoordinates(user), 0.01f)
                || offer.Paired && !start.InRange(_transform.GetMapCoordinates(target), 0.01f)
                || !Clear(offset))
                return;
        }

        if (offer.Paired)
        {
            _conditions.Ensure(target).ForcedMovementUntil = _timing.CurTime + TimeSpan.FromSeconds(0.25);
            _transform.SetMapCoordinates(target, new MapCoordinates(start.Position + offset, start.MapId));
        }

        // The reach sensors can also fire on the physics tick following an explicit translation.
        _conditions.Ensure(user).MovementAnsweredUntil = _timing.CurTime + _timing.TickPeriod * 2;
        _transform.SetMapCoordinates(user, end);
    }
}
