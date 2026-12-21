using System.Numerics;
using Content.Server.Hands.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Timing;

namespace Content.Server.CF.Companions;

public sealed partial class CFGallopingLaunchSystem : EntitySystem
{
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFMountComponent> ent, ref MoveEvent args)
    {
        if (args.OnlyRotation || args.ParentChanged || !_vehicles.TryGetOperator(ent.Owner, out var rider)
            || !TryComp(rider.Value.Owner, out CFCombatOptionsComponent? style)
            || style.Prey is not { } prey || !TryComp(prey, out TransformComponent? target)
            || target.MapID != Transform(ent).MapID)
            return;

        // Compare both mount positions to the same prey position. A foe walking closer cannot prime the throw.
        var position = _transform.GetWorldPosition(target);
        var from = _transform.ToMapCoordinates(args.OldPosition).Position;
        var to = _transform.ToMapCoordinates(args.NewPosition).Position;
        if (Vector2.DistanceSquared(from, to) > 2.25f
            || Vector2.DistanceSquared(from, position) <= Vector2.DistanceSquared(to, position))
            return;

        style.ApproachedPrey = prey;
        style.ApproachingMount = ent.Owner;
        style.ApproachExpires = _timing.CurTime + TimeSpan.FromSeconds(6);
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFGallopingLaunchComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !_factions.CanHarm(user, args.Target))
            return;

        if (!TryComp(user, out CFCombatOptionsComponent? style) || style.Prey is not { } prey
            || prey != style.ApproachedPrey || !Exists(prey) || style.ApproachExpires <= _timing.CurTime
            || CompOrNull<BuckleComponent>(user)?.BuckledTo is not { } mount
            || style.ApproachingMount != mount || !HasComp<CFMountComponent>(mount))
        {
            _popup.PopupEntity(Loc.GetString("cf-act-launch-ride"), user, user);
            return;
        }

        if (!_hands.TryGetActiveItem(user, out var held) || !TryComp(held, out CFWeaponComponent? weapon)
            || _weapons.ThrownIncrement(held.Value) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-act-launch-weapon"), user, user);
            return;
        }

        // Scope the extra distance to this call. OnThrown snapshots it for the eventual Strike.
        var speed = CompOrNull<CFCombatantComponent>(mount)?.SpeedFeet ?? 0;
        if (CompOrNull<CFGallopComponent>(mount)?.Active == true)
            speed += CFGallopComponent.SpeedBonus;
        weapon.PendingLaunchFeet = speed >= 40 ? 20 : 15;
        try
        {
            var target = Transform(args.Target);
            var distance = Vector2.Distance(_transform.GetWorldPosition(user), _transform.GetWorldPosition(target));
            if (target.MapID != Transform(user).MapID || distance > _weapons.ThrowRange(held.Value, 0f))
            {
                _popup.PopupEntity(Loc.GetString("cf-act-launch-range"), user, user);
                return;
            }

            args.Handled = _hands.ThrowHeldItem(user, target.Coordinates)
                && CompOrNull<ThrownItemComponent>(held)?.Thrower == user;
        }
        finally
        {
            weapon.PendingLaunchFeet = 0;
        }
    }
}
