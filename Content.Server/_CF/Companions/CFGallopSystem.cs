using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.Buckle.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Companions;

/// <summary>A mounted horse's advanced maneuver. The rider chooses the route over two Strides.</summary>
public sealed partial class CFGallopSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly EntProtoId Gallop = "CFActGallop";

    [SubscribeLocalEvent]
    private void OnDriver(Entity<CFGallopComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if (args.OldOperator != null)
            Clear(ent);

        if (args.NewOperator is { } rider)
            Grant(ent, rider);
    }

    /// <summary>A horse can gain the maneuver while already mounted.</summary>
    public void Refresh(EntityUid uid)
    {
        if (!TryComp(uid, out CFGallopComponent? gallop))
            return;

        if (CompOrNull<CFCompanionComponent>(uid)?.Advanced != true)
            Clear((uid, gallop));
        else if (_vehicles.TryGetOperator(uid, out var rider))
            Grant((uid, gallop), rider.Value.Owner);
    }

    private void Grant(Entity<CFGallopComponent> ent, EntityUid rider)
    {
        if (Exists(ent.Comp.Action) || CompOrNull<CFCompanionComponent>(ent)?.Advanced != true)
            return;

        _actions.AddAction(rider, ref ent.Comp.Action, Gallop);
    }

    private void Clear(Entity<CFGallopComponent> ent)
    {
        Stop(ent);
        _actions.RemoveAction(ent.Comp.Action);
        ent.Comp.Action = null;
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFGallopActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled || CompOrNull<BuckleComponent>(args.Performer)?.BuckledTo is not { } horse
            || !TryComp(horse, out CFGallopComponent? gallop) || gallop.Action != ent.Owner
            || gallop.ReadyAt > _timing.CurTime || !TryComp(horse, out CFCombatantComponent? combat)
            || CompOrNull<CFCompanionComponent>(horse)?.Advanced != true
            || !EntityManager.System<CFActionPoolSystem>().TrySpendActions(horse, 2))
            return;

        gallop.Active = true;
        gallop.RemainingFeet = 2 * (combat.SpeedFeet + CFGallopComponent.SpeedBonus);
        gallop.ReadyAt = _timing.CurTime + TimeSpan.FromSeconds(6);
        Dirty(horse, gallop);
        _movement.RefreshMovementSpeedModifiers(horse);
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFGallopComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Active || args.OnlyRotation)
            return;

        if (!args.ParentChanged)
            ent.Comp.RemainingFeet -= (args.NewPosition.Position - args.OldPosition.Position).Length() * CFMelee.FeetPerTile;
        if (args.ParentChanged || ent.Comp.RemainingFeet <= 0f)
            Stop(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CFGallopComponent>();
        while (query.MoveNext(out var uid, out var gallop))
        {
            if (gallop.Active && _timing.CurTime >= gallop.ReadyAt)
                Stop((uid, gallop));
        }
    }

    private void Stop(Entity<CFGallopComponent> ent)
    {
        if (!ent.Comp.Active || TerminatingOrDeleted(ent))
            return;

        ent.Comp.Active = false;
        ent.Comp.RemainingFeet = 0f;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }
}
