using Content.Server.CF.Adventure;
using Content.Server.Shuttles.Systems;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server.CF.Airship;

/// <summary>
/// Makes an anchored airship wing (<see cref="CFAirshipWingComponent"/>) push its ship in all four directions and turn
/// it. Stock's shuttle movement only reads the totals on <see cref="ShuttleComponent"/>, so the wing adds to those
/// directly, without a stock thruster: one of those pushes one way only, needs power, and burns what is behind it.
/// Nothing is drawn or heard while it pushes.
/// </summary>
public sealed partial class CFAirshipWingSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFAirshipWingComponent> ent, ref ComponentStartup args)
    {
        Attach(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFAirshipWingComponent> ent, ref ComponentShutdown args)
    {
        Detach(ent);
    }

    [SubscribeLocalEvent]
    private void OnAnchorChanged(Entity<CFAirshipWingComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            Attach(ent);
        else
            Detach(ent);
    }

    /// <summary>A grid that splits takes its anchored wings along: they then push the new grid.</summary>
    [SubscribeLocalEvent]
    private void OnMove(Entity<CFAirshipWingComponent> ent, ref MoveEvent args)
    {
        if (!args.ParentChanged)
            return;

        Detach(ent);
        Attach(ent);
    }

    /// <summary>Stock works the ship's turning force out again from its gyroscopes alone. Put the wings' back.</summary>
    [SubscribeLocalEvent(after: [typeof(ThrusterSystem)])]
    private void OnMassChanged(Entity<CFWingedShipComponent> ent, ref MassDataChangedEvent args)
    {
        if (!TryComp<ShuttleComponent>(ent, out var shuttle))
            return;

        foreach (var wingUid in ent.Comp.Wings)
        {
            if (!TryComp<CFAirshipWingComponent>(wingUid, out var wing))
                continue;

            wing.AppliedAngular = AngularFor(wing, ent);
            shuttle.AngularThrust += wing.AppliedAngular;
        }
    }

    private void Attach(Entity<CFAirshipWingComponent> ent)
    {
        if (ent.Comp.Ship != null || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } ship || !TryComp<ShuttleComponent>(ship, out var shuttle))
            return;

        for (var i = 0; i < shuttle.LinearThrust.Length; i++)
        {
            shuttle.LinearThrust[i] += ent.Comp.Thrust;
        }

        ent.Comp.AppliedAngular = AngularFor(ent.Comp, ship);
        shuttle.AngularThrust += ent.Comp.AppliedAngular;
        ent.Comp.Ship = ship;
        EnsureComp<CFWingedShipComponent>(ship).Wings.Add(ent);
    }

    private void Detach(Entity<CFAirshipWingComponent> ent)
    {
        if (ent.Comp.Ship is not { } ship)
            return;

        ent.Comp.Ship = null;

        if (TryComp<CFWingedShipComponent>(ship, out var winged))
            winged.Wings.Remove(ent);

        if (!TryComp<ShuttleComponent>(ship, out var shuttle))
            return;

        for (var i = 0; i < shuttle.LinearThrust.Length; i++)
        {
            shuttle.LinearThrust[i] = MathF.Max(0f, shuttle.LinearThrust[i] - ent.Comp.Thrust);
        }

        shuttle.AngularThrust = MathF.Max(0f, shuttle.AngularThrust - ent.Comp.AppliedAngular);
        ent.Comp.AppliedAngular = 0f;
    }

    /// <summary>The wing's turning force on this ship, scaled down on a light ship as a stock gyroscope's is.</summary>
    private float AngularFor(CFAirshipWingComponent wing, EntityUid ship)
    {
        if (!TryComp<PhysicsComponent>(ship, out var body))
            return wing.AngularThrust;

        var most = MathF.Max(body.Inertia, wing.InertiaThreshold);
        return most > 0f ? wing.AngularThrust * body.Inertia / most : wing.AngularThrust;
    }
}
