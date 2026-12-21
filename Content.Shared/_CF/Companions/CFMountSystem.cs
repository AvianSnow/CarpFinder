using Content.Shared.Buckle.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Shared.CF.Companions;

/// <summary>A companion whose summoner can ride it using the ordinary buckle controls.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFMountComponent : Component
{
    [DataField]
    public bool RequiresRoughRider;
}

/// <summary>Kept by the Champion so it applies to the steed even if the feat runs before the pet spawns.</summary>
[RegisterComponent]
public sealed partial class CFAcclimatedMountComponent : Component
{
    public CFTerrainCause[] Causes = Array.Empty<CFTerrainCause>();

    public void Choose(string? pick)
    {
        Causes = Enum.TryParse<CFFavoredTerrain>(pick, out var terrain)
            ? CFFavoredTerrains.Causes(terrain)
            : Array.Empty<CFTerrainCause>();
    }
}

/// <summary>
/// RMC-14's vehicle driver seat inspired the admission check. The stock StrapVehicle handles the
/// operator and movement relay. Keeping the rider parented to the mount avoids position corrections.
/// </summary>
public sealed partial class CFMountSystem : EntitySystem
{
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnGallopSpeed(Entity<CFGallopComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!ent.Comp.Active || !TryComp(ent, out CFCombatantComponent? combat) || combat.SpeedFeet <= 0)
            return;

        var multiplier = 1f + CFGallopComponent.SpeedBonus / (float) combat.SpeedFeet;
        args.ModifySpeed(multiplier, multiplier);
    }

    [SubscribeLocalEvent]
    private void OnGallopState(Entity<CFGallopComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        EntityManager.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnTrainedSpeed(Entity<CFTrainedMountComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Waiting)
            args.ModifySpeed(0f, 0f);
    }

    [SubscribeLocalEvent]
    private void OnTrainedState(Entity<CFTrainedMountComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        EntityManager.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnTryRide(Entity<CFMountComponent> ent, ref StrapAttemptEvent args)
    {
        var rider = args.Buckle.Owner;
        if (args.Cancelled)
            return;

        if (args.User == rider && TryComp(ent, out CFCompanionComponent? companion)
            && (companion.Summoner == rider || !companion.Summoner.IsValid() && HasComp<CFTrainedMountComponent>(ent))
            && (!ent.Comp.RequiresRoughRider || CompOrNull<CFCombatOptionsComponent>(rider)?.RoughRider == true)
            && !HasComp<ActorComponent>(ent) && !HasComp<KnockedDownComponent>(ent)
            && _mobs.IsAlive(ent) && _mobs.IsAlive(rider)
            && !HasComp<RelayInputMoverComponent>(rider) && !HasComp<VehicleOperatorComponent>(rider)
            && !_vehicles.HasOperator(ent.Owner) && _vehicles.CanOperate(ent.Owner, rider))
        {
            if (CFPetMath.CanCarry(_sizes.Size(ent), _sizes.Size(rider)))
                return;

            args.Cancelled = true;
            if (args.Popup)
                _popup.PopupEntity(Loc.GetString("cf-mount-too-small"), ent, rider);
            return;
        }

        args.Cancelled = true;
        if (args.Popup && args.User is { } user)
            _popup.PopupEntity(Loc.GetString("cf-mount-denied"), ent, user);
    }
}
