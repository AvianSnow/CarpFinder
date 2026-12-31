using Content.Shared.CF.Adventure;
/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using System.Numerics;
using Content.Server.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server.CF.ZLevels.Core;

/// <summary>Keeps connector-linked grids in one relative layout as a group moves between maps.</summary>
public sealed partial class CFZGridSyncSystem : VirtualController
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private CFZLevelsSystem _levels = default!;

    private bool _syncing;

    private bool _solving;

    [SubscribeLocalEvent]
    private void OnGridAdded(Entity<CFZGridComponent> ent, ref CFZGridAddedToNetworkEvent args)
    {
        Rebase(args.Network.Comp, ChooseAnchor(args.Network.Comp));
    }

    [SubscribeLocalEvent]
    private void OnGridRemoved(Entity<CFZGridComponent> ent, ref CFZGridRemovedFromNetworkEvent args)
    {
        var network = args.Network.Comp;
        if (network.Grids.Count != 0)
            Rebase(network, ChooseAnchor(network));
    }

    [SubscribeLocalEvent]
    private void OnBodyTypeChanged(Entity<CFZGridComponent> ent, ref PhysicsBodyTypeChangedEvent args)
    {
        if (_levels.TryGetGridNetwork(ent.Owner, out var network))
            Rebase(network.Comp, ChooseAnchor(network.Comp));
    }

    [SubscribeLocalEvent]
    private void OnGridMoved(Entity<CFZGridComponent> ent, ref MoveEvent args)
    {
        // Reparenting is a separate operation. Each deck has its own destination map.
        if (_syncing || _solving || args.ParentChanged ||
            !_levels.TryGetGridNetwork(ent.Owner, out var network) || network.Comp.Grids.Count < 2)
            return;

        Align(network.Comp, network.Comp.HasStaticAnchor ? network.Comp.AnchorGrid : ent.Owner);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        if (prediction)
            return;

        _solving = true;
        var networks = EntityQueryEnumerator<CFZGridNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.Grids.Count >= 2)
                ShareMomentum(network);
        }
    }

    public override void UpdateAfterSolve(bool prediction, float frameTime)
    {
        if (prediction)
            return;

        _solving = false;
        var networks = EntityQueryEnumerator<CFZGridNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.Grids.Count < 2)
                continue;

            // Read the impulses from every deck before correcting solver drift.
            ShareMomentum(network);
            Align(network, network.AnchorGrid);
        }
    }

    private void ShareMomentum(CFZGridNetworkComponent network)
    {
        var velocity = Vector2.Zero;
        var spin = 0f;
        if (!network.HasStaticAnchor)
        {
            var mass = 0f;
            var inertia = 0f;
            foreach (var grid in network.Grids)
            {
                if (!TryComp(grid, out PhysicsComponent? body) || !IsMoveable(body))
                    continue;

                velocity += body.LinearVelocity * body.Mass;
                mass += body.Mass;
                spin += body.AngularVelocity * body.Inertia;
                inertia += body.Inertia;
            }

            if (mass <= 0f)
                return;

            velocity /= mass;
            spin = inertia > 0f ? spin / inertia : 0f;
        }

        foreach (var grid in network.Grids)
        {
            if (TryComp(grid, out PhysicsComponent? body) && IsMoveable(body))
                SetMotion(grid, body, velocity, spin);
        }
    }

    private void SetMotion(EntityUid grid, PhysicsComponent body, Vector2 velocity, float spin)
    {
        if ((velocity - body.LinearVelocity).LengthSquared() > 1e-10f)
            _physics.SetLinearVelocity(grid, velocity, body: body);
        if (Math.Abs(spin - body.AngularVelocity) > 1e-5f)
            _physics.SetAngularVelocity(grid, spin, body: body);
    }

    private void Align(CFZGridNetworkComponent network, EntityUid driver)
    {
        if (TerminatingOrDeleted(driver) || !TryComp(driver, out CFZGridComponent? driverGrid))
            return;

        var (driverPosition, driverRotation) = GridPose(driver);
        var anchorRotation = driverRotation - driverGrid.NetworkRotation;
        var anchorPosition = driverPosition - anchorRotation.RotateVec(driverGrid.NetworkOffset);

        _syncing = true;
        try
        {
            foreach (var grid in network.Grids)
            {
                if (grid == driver || TerminatingOrDeleted(grid) || HasComp<MapComponent>(grid) ||
                    !TryComp(grid, out CFZGridComponent? member) || Transform(grid).MapUid == null)
                    continue;

                var position = anchorPosition + anchorRotation.RotateVec(member.NetworkOffset);
                var rotation = anchorRotation + member.NetworkRotation;
                var (current, angle) = GridPose(grid);
                if (Vector2.DistanceSquared(current, position) < 1e-9f &&
                    Math.Abs((rotation - angle).Reduced().Theta) < 1e-6)
                    continue;

                TryComp(grid, out PhysicsComponent? body);
                var velocity = body?.LinearVelocity ?? Vector2.Zero;
                var spin = body?.AngularVelocity ?? 0f;
                _transform.SetWorldPositionRotation(grid, position, rotation);
                if (body != null && IsMoveable(body) && !network.HasStaticAnchor)
                    SetMotion(grid, body, velocity, spin);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void Rebase(CFZGridNetworkComponent network, EntityUid anchor)
    {
        if (!network.Grids.Contains(anchor) || TerminatingOrDeleted(anchor))
            return;

        network.AnchorGrid = anchor;
        network.HasStaticAnchor = IsStaticAnchor(anchor);
        var (anchorPosition, anchorRotation) = GridPose(anchor);
        foreach (var grid in network.Grids)
        {
            if (!TryComp(grid, out CFZGridComponent? member))
                continue;

            if (grid == anchor)
            {
                member.NetworkOffset = Vector2.Zero;
                member.NetworkRotation = Angle.Zero;
                continue;
            }

            var (position, rotation) = GridPose(grid);
            member.NetworkOffset = new Angle(-anchorRotation.Theta).RotateVec(position - anchorPosition);
            member.NetworkRotation = rotation - anchorRotation;
        }
    }

    private EntityUid ChooseAnchor(CFZGridNetworkComponent network)
    {
        var best = EntityUid.Invalid;
        var bestStatic = false;
        foreach (var grid in network.Grids)
        {
            if (TerminatingOrDeleted(grid))
                continue;

            var isStatic = IsStaticAnchor(grid);
            if (!best.IsValid() || isStatic && !bestStatic || isStatic == bestStatic && grid.Id < best.Id)
            {
                best = grid;
                bestStatic = isStatic;
            }
        }

        return best;
    }

    private bool IsStaticAnchor(EntityUid grid)
    {
        return HasComp<CFAnchoredGridComponent>(grid) || HasComp<MapComponent>(grid) ||
               TryComp(grid, out PhysicsComponent? physics) && physics.BodyType == BodyType.Static;
    }

    private static bool IsMoveable(PhysicsComponent physics)
    {
        return (physics.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) != 0;
    }

    private (Vector2 Position, Angle Rotation) GridPose(EntityUid grid)
    {
        return _transform.GetWorldPositionRotation(grid);
    }
}
