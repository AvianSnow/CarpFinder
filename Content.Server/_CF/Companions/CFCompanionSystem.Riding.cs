using Content.Server.CF.GOAP;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.Mobs;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Player;

namespace Content.Server.CF.Companions;

public sealed partial class CFCompanionSystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private VehicleSystem _vehicles = default!;

    [SubscribeLocalEvent]
    private void OnRiderChanged(Entity<CFMountComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if ((args.NewOperator ?? args.OldOperator) is { } rider && !TerminatingOrDeleted(rider)
            && TryComp(rider, out CFEidolonLinkComponent? link) && link.Eidolon == ent.Owner)
        {
            link.Riding = args.NewOperator != null;
            if (!link.SteedForm && TryComp(rider, out CFActionPoolComponent? pool))
            {
                var before = pool.Stamina;
                EntityManager.System<CFConditionSystem>().RefreshMaxActions(rider);
                // Repeated dismounts must never refill actions.
                if (before >= 0f && pool.Stamina > before)
                {
                    pool.Stamina = before;
                    Dirty(rider, pool);
                }
            }
        }

        if (TerminatingOrDeleted(ent) || !TryComp(ent, out CFCompanionComponent? pet))
            return;

        if (args.NewOperator != null)
        {
            // Clear outstanding orders before giving movement to the rider.
            Follow(ent, pet);
            _steering.Stop(ent.Owner);
            _driver.Pause(ent.Owner);
        }
        else
        {
            _driver.Resume(ent.Owner);
            ThinkNow(ent);
        }
    }

    [SubscribeLocalEvent]
    private void OnMountedMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        Dismount(args.Target);
        if (HasComp<CFMountComponent>(args.Target) && _vehicles.TryGetOperator(args.Target, out var rider))
            Dismount(rider.Value.Owner);
    }

    [SubscribeLocalEvent]
    private void OnRiderDetached(PlayerDetachedEvent args)
    {
        Dismount(args.Entity);
    }

    private void Dismount(EntityUid rider)
    {
        if (TryComp(rider, out BuckleComponent? buckle) && buckle.BuckledTo is { } mount
            && HasComp<CFMountComponent>(mount))
            _buckle.Unbuckle((rider, buckle), null);
    }
}
