using Content.Shared.Actions.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

/// <summary>A successful Flurry Reposition already paid its action and attack penalty.</summary>
[RegisterComponent]
public sealed partial class CFFlurryPlacementComponent : Component
{
    public EntityUid Action;
    public EntityUid Source;
    public EntityUid Target;
    public MapCoordinates Origin;
    public MapCoordinates Start;
    public int Feet;
    public TimeSpan Expires;
}

public sealed partial class CFSleekRepositionSystem
{
    private static readonly EntProtoId FlurryDestination = "CFActFlurryDestination";

    [SubscribeLocalEvent]
    private void OnFlurryReposition(Entity<CFCombatantComponent> ent, ref CFFlurryRepositionEvent args)
    {
        var user = ent.Owner;
        if (TryComp(user, out CFFlurryPlacementComponent? previous))
            CloseFlurryPlacement(user, previous);

        if (args.Feet is not (5 or 10) || CompOrNull<ActionComponent>(args.Source)?.AttachedEntity != user
            || MetaData(args.Source).EntityPrototype?.ID != "CFActFlurryManeuvers"
            || !CanPlaceFlurry(user, args.Target) || _actions.AddAction(user, FlurryDestination) is not { } action)
            return;

        var offer = EnsureComp<CFFlurryPlacementComponent>(user);
        offer.Action = action;
        offer.Source = args.Source;
        offer.Target = args.Target;
        offer.Origin = _transform.GetMapCoordinates(user);
        offer.Start = _transform.GetMapCoordinates(args.Target);
        offer.Feet = args.Feet;
        // Real-time stamina can refill sooner than a round. This optional placement keeps its full window.
        offer.Expires = _timing.CurTime + CFBonusSystem.Round;
        _popup.PopupEntity(Loc.GetString("cf-flurry-place-choose", ("feet", offer.Feet)), user, user);
    }

    [SubscribeLocalEvent]
    private void OnFlurryContinue(Entity<CFFlurryPlacementComponent> ent, ref CFFlurryContinueEvent args)
        => CloseFlurryPlacement(ent.Owner, ent.Comp);

    private bool CanPlaceFlurry(EntityUid user, EntityUid target)
    {
        return user != target && !TerminatingOrDeleted(target) && _mobs.IsAlive(user) && _mobs.IsAlive(target)
            && TryComp(target, out CFCombatantComponent? foe) && foe.CurrentHp > 0
            && _factions.CanHarm(user, target) && !_conditions.CannotActHostile(user)
            && !_conditions.IsCharmedAgainst(user, target) && !_conditions.IsConfused(user)
            && !_conditions.Incapacitated(user) && !_conditions.Has(user, CFConditionKind.Restrained)
            && _sizes.CanManeuver(user, target) && _sizes.InReach(user, target)
            && (_hands.CountFreeHands(user) > 0 || _conditions.IsGrabbing(user, target))
            && TryComp(target, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && CompOrNull<BuckleComponent>(target)?.Buckled != true
            && _interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target) + 0.1f);
    }

    private bool CurrentFlurryPlacement(EntityUid user, CFFlurryPlacementComponent offer)
    {
        return offer.Feet > 0 && _timing.CurTime < offer.Expires
            && !TerminatingOrDeleted(offer.Source) && CompOrNull<ActionComponent>(offer.Source)?.AttachedEntity == user
            && CompOrNull<ActionComponent>(offer.Action)?.AttachedEntity == user
            && !TerminatingOrDeleted(offer.Target)
            && offer.Origin.InRange(_transform.GetMapCoordinates(user), 0.2f)
            && offer.Start.InRange(_transform.GetMapCoordinates(offer.Target), 0.2f)
            && CanPlaceFlurry(user, offer.Target);
    }

    private void CloseFlurryPlacement(EntityUid user, CFFlurryPlacementComponent offer)
    {
        RemComp<CFFlurryPlacementComponent>(user);
        _actions.RemoveAction(offer.Action);
    }

    private void UpdateFlurryPlacements()
    {
        var query = EntityQueryEnumerator<CFFlurryPlacementComponent>();
        while (query.MoveNext(out var user, out var offer))
        {
            if (!CurrentFlurryPlacement(user, offer))
                CloseFlurryPlacement(user, offer);
        }
    }

    [SubscribeLocalEvent]
    private void OnFlurryPlace(Entity<CFFlurryDestinationComponent> ent, ref CFFlurryDestinationEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !TryComp(user, out CFFlurryPlacementComponent? offer) || offer.Action != ent.Owner
            || !CurrentFlurryPlacement(user, offer))
            return;

        var start = _transform.GetMapCoordinates(offer.Target);
        var aim = _transform.ToMapCoordinates(args.Target);
        if (start.MapId != aim.MapId || !float.IsFinite(aim.Position.LengthSquared()))
            return;

        var end = new MapCoordinates(CFRepositionSystem.Limit(start.Position, aim.Position, offer.Feet), start.MapId);
        if (!ClearPath(user, offer.Target, CFFlanking.DefaultReachFeet, start, end))
        {
            _popup.PopupEntity(Loc.GetString("cf-flurry-place-blocked"), user, user);
            return;
        }

        // Even a successful Blade Brake spends this place choice. Removal waits until the action event ends.
        args.Handled = true;
        var feet = offer.Feet;
        offer.Feet = 0;
        PlaceFoe(offer.Target, end, feet);
    }
}
