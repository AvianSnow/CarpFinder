using System.Numerics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// An opening in a floor is a hazard. A creature whose centre comes over one with a level below it rolls a Reflex save
/// against <see cref="HoleDc"/> at once: on a success it catches itself and is put back on the last floor tile it stood
/// on, and on a failure it falls a level. No save for a creature in the air (leaping, thrown), which rolls where it
/// comes down if that is still over the opening; none for one that means to drop
/// (<see cref="CFDropOnPurposeComponent"/>) or cannot act, which fall; none over a ladder, which whoever steps in
/// takes hold of; and a creature with the Flying trait never falls through an opening. Items fall at once. The void under the open sky keeps its own grace and Grab an Edge
/// (<see cref="CFVoidSystem"/>): it is not a hole in a floor.
/// </summary>
/// <remarks>
/// Until 16 December 2026 a creature hung over an opening for a second and then tried Grab an Edge, which let anyone
/// walk across a hole one or two tiles wide. The user asked for the save in its place.
/// </remarks>
public sealed partial class CFLedgeGraceSystem : EntitySystem
{
    /// <summary>The Reflex DC to catch yourself at the edge of an opening.</summary>
    public const int HoleDc = 15;

    /// <summary>How far, in feet, floor is looked for when the last floor tile stood on is not known or is gone.</summary>
    public const float LeapFeet = 10;

    /// <summary>A last floor tile further off than this, in tiles, is not where the creature just came from.</summary>
    private const float LastFloorReach = 3f;

    private static readonly ProtoId<CFTraitPrototype> Flying = "Flying";

    [Dependency] private INetManager _net = default!;
    [Dependency] private CFChasmEdgeSystem _chasmEdge = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private CFVoidSystem _void = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysicsQuery = default!;
    [Dependency] private EntityQuery<CFLedgeGraceComponent> _graceQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<CFLadderComponent> _ladderQuery = default!;

    [SubscribeLocalEvent]
    private void OnTileEntered(Entity<MobStateComponent> ent, ref CFZTileEnteredEvent args)
    {
        if (!_zPhysicsQuery.TryComp(ent, out var z))
            return;

        // A client only predicts its own bodies; the server's state brings the marker for the rest.
        if (_net.IsClient && (!_physicsQuery.TryComp(ent, out var physics) || !physics.Predict))
            return;

        if (!OverOpening(z))
        {
            if (_graceQuery.HasComp(ent))
                Release(ent);

            RememberFloor(ent, z);
            return;
        }

        if (_graceQuery.HasComp(ent) || _mobState.IsIncapacitated(ent, ent.Comp))
            return;

        // CarpFinder: a companion dropping down a hole after its master means to fall, so it makes no save.
        if (HasComp<CFDropOnPurposeComponent>(ent))
            return;
        // CarpFinder end

        // The opening over a ladder is the way onto it: whoever steps in takes hold on the way down.
        var flying = TryComp<CFTraitComponent>(ent, out var traits) && traits.HasTrait(Flying);
        if (!flying && OverLadder(ent))
            return;

        // The marker holds it at floor height until the save is rolled, which the server does on its next update, or
        // for as long as it is in the air. A client only sees it held until the server's word comes.
        var grace = EnsureComp<CFLedgeGraceComponent>(ent);
        grace.Forever = flying;
        Dirty(ent, grace);
        _zLevels.UpdateGravityState((ent, z));
    }

    [SubscribeLocalEvent]
    private void OnCheckGravity(Entity<CFLedgeGraceComponent> ent, ref CFCheckGravityEvent args)
    {
        if (!ent.Comp.Expired)
            args.Gravity = 0f;
    }

    /// <summary>Whether a body is over an opening with floor a level or more below it: what it would fall into.</summary>
    private static bool OverOpening(CFZPhysicsComponent z)
    {
        return z is { Fallable: true, VelocityGravity: true } && z.CachedGroundHeight < -0.01f;
    }

    /// <summary>Whether a ladder hangs on the level below, right under a body: the opening it is over is the ladder's.</summary>
    private bool OverLadder(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } map || !_zLevels.TryMapDown((map, null), out var below))
            return false;

        var world = _transform.GetWorldPosition(xform);
        if (!_maps.TryFindGridAt(below.Owner, world, out var gridUid, out var grid))
            return false;

        var anchored = _maps.GetAnchoredEntities(gridUid, grid, _maps.WorldToTile(gridUid, grid, world));
        while (anchored.MoveNext(out var other))
        {
            if (_ladderQuery.HasComp(other))
                return true;
        }

        return false;
    }

    /// <summary>Notes the floor tile a creature stands on, for when it next catches itself. The server's alone.</summary>
    private void RememberFloor(EntityUid uid, CFZPhysicsComponent z)
    {
        // In the air it stands on nothing: where a leap passes over is not where it stood.
        if (!_net.IsServer || z.Disabled)
            return;

        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var tile = _maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        if (!IsFloor(gridUid, grid, tile))
            return;

        EnsureComp<CFLastFloorComponent>(uid).Floor = _maps.GridTileToLocal(gridUid, grid, tile);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Rolls are the server's: the client hears the result through the networked fields.
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFLedgeGraceComponent, CFZPhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grace, out var z, out var xform))
        {
            if (grace.Expired || grace.Forever)
                continue;

            if (_mobState.IsIncapacitated(uid))
            {
                Expire((uid, grace), z);
                continue;
            }

            // Thrown or leaping: it rolls where it comes down.
            if (z.Disabled)
                continue;

            if (!CatchItself((uid, grace), xform))
                Expire((uid, grace), z);
        }
    }

    /// <summary>The Reflex save at the edge of an opening: on a success it is back on the floor it came from.</summary>
    private bool CatchItself(Entity<CFLedgeGraceComponent> ent, TransformComponent xform)
    {
        var uid = ent.Owner;
        var degree = _conditions.RollDefense(uid, CFDefenseType.Reflex, HoleDc, out var total);
        if (degree < CFDegree.Success || Footing(uid, xform) is not { } floor)
        {
            _popup.PopupEntity(Loc.GetString("cf-ledge-slip", ("total", total), ("dc", HoleDc)), uid, uid, PopupType.LargeCaution);
            return false;
        }

        _transform.SetCoordinates(uid, floor);
        if (_physicsQuery.TryComp(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        _popup.PopupEntity(
            Loc.GetString("cf-ledge-catch", ("total", total), ("dc", HoleDc)),
            Loc.GetString("cf-ledge-catch-others", ("name", Identity.Entity(uid, EntityManager))),
            uid,
            uid,
            PopupType.Medium);
        Release(uid);
        return true;
    }

    /// <summary>
    /// Where a creature that catches itself is put: the last floor tile it stood on, when that is on its map, near and
    /// still floor; otherwise the nearest floor in reach. Null when there is none.
    /// </summary>
    private EntityCoordinates? Footing(EntityUid uid, TransformComponent xform)
    {
        if (TryComp(uid, out CFLastFloorComponent? last) && last.Floor.IsValid(EntityManager) &&
            _transform.GetMapId(last.Floor) == xform.MapID &&
            last.Floor.EntityId is var gridUid && TryComp(gridUid, out MapGridComponent? grid) &&
            IsFloor(gridUid, grid, _maps.CoordinatesToTile(gridUid, grid, last.Floor)) &&
            (_transform.ToMapCoordinates(last.Floor).Position - _transform.GetWorldPosition(xform)).Length() <= LastFloorReach)
        {
            return last.Floor;
        }

        return _void.FindLedge(uid, xform, LeapFeet + (CompOrNull<CFSafeFallComponent>(uid)?.GlideFeet ?? 0));
    }

    /// <summary>A tile with floor that a creature can stand on.</summary>
    private bool IsFloor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return !_maps.GetTileRef(gridUid, grid, tile).Tile.IsEmpty && _chasmEdge.Solid(gridUid, grid, tile);
    }

    /// <summary>No save, or a failed one: gravity comes back and it falls.</summary>
    private void Expire(Entity<CFLedgeGraceComponent> ent, CFZPhysicsComponent z)
    {
        ent.Comp.Expired = true;
        Dirty(ent);
        _zLevels.UpdateGravityState((ent, z));
    }

    /// <summary>Over floor again: the marker goes and gravity is as it was.</summary>
    private void Release(EntityUid uid)
    {
        if (!_graceQuery.TryComp(uid, out var grace))
            return;

        grace.Expired = true;
        RemComp<CFLedgeGraceComponent>(uid);
        _zLevels.UpdateGravityState(uid);
    }
}
