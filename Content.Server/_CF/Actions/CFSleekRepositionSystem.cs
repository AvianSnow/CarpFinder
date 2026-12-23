using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.ZLevels;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Actions;

/// <summary>One optional destination after a hit. It cannot be saved for another weapon, position or turn.</summary>
[RegisterComponent]
public sealed partial class CFSleekOfferComponent : Component
{
    public EntityUid Action;
    public EntityUid Source;
    public EntityUid Target;
    public EntityUid Weapon;
    public MapCoordinates Origin;
    public MapCoordinates Start;
    public int Feet;
    public TimeSpan Expires;
}

public sealed partial class CFSleekRepositionSystem : EntitySystem
{
    private static readonly EntProtoId Destination = "CFActSleekDestination";
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private bool CanStrike(EntityUid user, EntityUid target, out CFStrikeWeaponStats stats, out EntityUid weapon)
    {
        if (!_strikes.TryMeleeWeapon(user, out stats, out weapon) || weapon == user || stats.Ranged
            || !TryComp(weapon, out CFWeaponComponent? held) || !stats.Finesse && held.Group != CFWeaponGroup.Polearm
            || (held.Hands == CFWeaponHands.Two || HasComp<MeleeRequiresWieldComponent>(weapon))
            && CompOrNull<WieldableComponent>(weapon)?.Wielded != true
            || !HasComp<CFAbilityScoreComponent>(user) || !HasComp<CFCombatantComponent>(target)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || !_factions.CanHarm(user, target)
            || _conditions.CannotActHostile(user) || _conditions.IsCharmedAgainst(user, target)
            || _conditions.IsConfused(user) || HasComp<CFBattleFormComponent>(user)
            || EntityManager.System<CFStanceSystem>().Current(user)?.OnlyStanceStrikes == true)
            return false;

        var reach = _weapons.ReachFeet(weapon);
        return _sizes.InReach(user, target, reach)
               && _interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFSleekRepositionComponent> ent, ref ActionAttemptEvent args)
    {
        if (args.Target is not { } target)
            return;

        var press = CompOrNull<CFActionPoolComponent>(args.User) is { MapAttacks: > 0 };
        if (press && CanStrike(args.User, target, out _, out _))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString(press ? "cf-sleek-needs-weapon" : "cf-strike-action-needs-press");
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFSleekRepositionComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || CompOrNull<CFActionPoolComponent>(user) is not { MapAttacks: > 0 }
            || !_pool.CanAffordActions(user, 1) || !CanStrike(user, target, out var stats, out var weapon))
            return;

        args.Handled = true;
        if (TryComp(user, out CFSleekOfferComponent? offer))
            Close(user, offer);
        _strikes.PerformStrike(user, target, stats, weapon, melee: true,
            resolved: (degree, _) => Resolve(user, target, weapon, ent.Owner, degree));
    }

    public void Resolve(EntityUid user, EntityUid target, EntityUid weapon, EntityUid source, CFDegree degree)
    {
        if (TerminatingOrDeleted(user) || TerminatingOrDeleted(target))
            return;

        // Like Disarming Twist, this affects all attackers but ends on the fighter's turn boundary.
        if (degree == CFDegree.Failure)
        {
            _conditions.Ensure(user).TwistTargets.Add(target);
            _conditions.Ensure(target).TwistUntil[user] = _timing.CurTime + CFBonusSystem.Round;
            return;
        }

        if (!degree.IsSuccess() || !CanMoveFoe(user, target, weapon)
            || CompOrNull<ActionComponent>(source)?.AttachedEntity != user)
            return;

        if (TryComp(user, out CFSleekOfferComponent? old))
            Close(user, old);
        if (_actions.AddAction(user, Destination) is not { } action)
            return;

        var offer = EnsureComp<CFSleekOfferComponent>(user);
        offer.Action = action;
        offer.Source = source;
        offer.Target = target;
        offer.Weapon = weapon;
        offer.Origin = _transform.GetMapCoordinates(user);
        offer.Start = _transform.GetMapCoordinates(target);
        offer.Feet = degree == CFDegree.CriticalSuccess ? 10 : 5;
        offer.Expires = _timing.CurTime + CFBonusSystem.Round;
        _popup.PopupEntity(Loc.GetString("cf-sleek-choose", ("feet", offer.Feet)), user, user);
    }

    private bool CanMoveFoe(EntityUid user, EntityUid target, EntityUid weapon)
    {
        return !TerminatingOrDeleted(target) && !TerminatingOrDeleted(weapon)
            && (int) _sizes.Size(target) <= (int) _sizes.Size(user) && _sizes.CanManeuver(user, target)
            && TryComp(target, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && CompOrNull<BuckleComponent>(target)?.Buckled != true
            && CanStrike(user, target, out _, out var current) && current == weapon
            && (Comp<CFWeaponComponent>(weapon).Group == CFWeaponGroup.Polearm
                || _hands.CountFreeHands(user) > 0 || _conditions.IsGrabbing(user, target));
    }

    [SubscribeLocalEvent]
    private void OnTurn(EntityUid uid, CFSleekOfferComponent offer, CFTurnRefilledEvent args) => Close(uid, offer);

    private void Close(EntityUid user, CFSleekOfferComponent offer)
    {
        _actions.RemoveAction(offer.Action);
        RemComp<CFSleekOfferComponent>(user);
    }

    private bool Current(EntityUid user, CFSleekOfferComponent offer)
    {
        return offer.Feet > 0 && _timing.CurTime < offer.Expires
            && CompOrNull<ActionComponent>(offer.Source)?.AttachedEntity == user
            && CompOrNull<ActionComponent>(offer.Action)?.AttachedEntity == user
            && !TerminatingOrDeleted(offer.Target)
            && offer.Origin.InRange(_transform.GetMapCoordinates(user), 0.2f)
            && offer.Start.InRange(_transform.GetMapCoordinates(offer.Target), 0.2f);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateFlurryPlacements();
        var query = EntityQueryEnumerator<CFSleekOfferComponent>();
        while (query.MoveNext(out var user, out var offer))
        {
            if (!Current(user, offer))
                Close(user, offer);
        }
    }

    [SubscribeLocalEvent]
    private void OnPlace(Entity<CFSleekDestinationComponent> ent, ref CFSleekDestinationEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !TryComp(user, out CFSleekOfferComponent? offer) || offer.Action != ent.Owner
            || !Current(user, offer) || !CanMoveFoe(user, offer.Target, offer.Weapon))
            return;

        var target = offer.Target;
        var start = _transform.GetMapCoordinates(target);
        var aim = _transform.ToMapCoordinates(args.Target);
        if (start.MapId != aim.MapId || !float.IsFinite(aim.Position.LengthSquared()))
            return;

        var end = new MapCoordinates(CFRepositionSystem.Limit(start.Position, aim.Position, offer.Feet), start.MapId);
        if (!ClearPath(user, target, _weapons.ReachFeet(offer.Weapon), start, end))
        {
            _popup.PopupEntity(Loc.GetString("cf-sleek-blocked"), user, user);
            return;
        }

        // Consume before reactions. Remove the action on the next update, after the action event completes.
        args.Handled = true;
        var feet = offer.Feet;
        offer.Feet = 0;
        PlaceFoe(target, end, feet);
    }

    private void PlaceFoe(EntityUid target, MapCoordinates end, int feet)
    {
        if (EntityManager.System<CFBladeBrakeSystem>().Limit(target, feet) == 0)
            return;

        _conditions.Ensure(target).ForcedMovementUntil = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        _transform.SetMapCoordinates(target, end);
    }

    private bool ClearPath(EntityUid user, EntityUid target, int reachFeet, MapCoordinates start, MapCoordinates end)
    {
        var distance = Vector2.Distance(start.Position, end.Position);
        var reach = _sizes.ReachTo(user, target, reachFeet);
        if (distance < 0.05f || Transform(target).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map)
            || !_transform.GetMapCoordinates(user).InRange(end, reach)
            || !_interaction.InRangeUnobstructed(user, end, reach + 0.1f)
            || !_interaction.InRangeUnobstructed(target, end, distance + 0.1f))
            return false;

        var edge = EntityManager.System<CFChasmEdgeSystem>();
        var steps = (int) MathF.Ceiling(distance * 5);
        for (var i = 1; i <= steps; i++)
        {
            var point = Vector2.Lerp(start.Position, end.Position, i / (float) steps);
            var tile = _maps.WorldToTile(grid, map, point);
            if (!_maps.TryGetTileRef(grid, map, tile, out var floor) || floor.Tile.IsEmpty
                || !edge.Solid(grid, map, tile) || _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, map))
                return false;

            foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(new MapCoordinates(point, end.MapId), 3f))
            {
                if (other != target && Vector2.Distance(_transform.GetWorldPosition(other), point)
                    < _sizes.SpaceRadius(other) + _sizes.SpaceRadius(target))
                    return false;
            }
        }

        return true;
    }
}
