using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Shared.CF.Companions;

/// <summary>A companion whose summoner can ride it using the ordinary buckle controls.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFMountComponent : Component;

/// <summary>
/// RMC-14's vehicle driver seat inspired the admission check. The stock StrapVehicle handles the
/// operator and movement relay. Keeping the rider parented to the mount avoids position corrections.
/// </summary>
public sealed partial class CFMountSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnTryRide(Entity<CFMountComponent> ent, ref StrapAttemptEvent args)
    {
        var rider = args.Buckle.Owner;
        if (args.Cancelled)
            return;

        if (args.User == rider && TryComp(ent, out CFCompanionComponent? companion)
            && companion.Summoner == rider && !HasComp<ActorComponent>(ent)
            && _mobs.IsAlive(ent) && _mobs.IsAlive(rider)
            && !HasComp<RelayInputMoverComponent>(rider) && !HasComp<VehicleOperatorComponent>(rider)
            && !_vehicles.HasOperator(ent.Owner) && _vehicles.CanOperate(ent.Owner, rider))
            return;

        args.Cancelled = true;
        if (args.Popup && args.User is { } user)
            _popup.PopupClient(Loc.GetString("cf-mount-denied"), ent, user);
    }
}
