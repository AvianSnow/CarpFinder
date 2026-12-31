using System.Numerics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Gravity;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// What happens to a creature whose centre comes over an opening with a level below it.
/// <para>
/// A hole in a floor, with floor on the level straight below, is a hazard: it rolls a Reflex save against
/// <see cref="HoleDc"/> at once. On a success it is put back on the last floor tile it stood on and is steady there for
/// <see cref="SteadySeconds"/>, held at the edge with no new roll; on a failure it falls a level.
/// </para>
/// <para>
/// Open air, with nothing on the level straight below (an island's edge over the sky, a ship's deck in flight), is not
/// a hole in a floor: for <see cref="Grace"/> it stays at floor height and can step back or get across, then it spends
/// its reaction on Grab an Edge, a Reflex save against <see cref="GrabDc"/>, and failing that it falls.
/// </para>
/// <para>
/// No roll for a creature in the air (leaping, thrown), which rolls where it comes down if that is still over the
/// opening. A creature that cannot act falls. So does one that means to: <see cref="CFDropOnPurposeComponent"/> for the
/// AI, <see cref="MeanToDrop"/> (the Drop down verb) for a player. Whoever steps into the wall side of the opening over
/// a ladder takes hold of the ladder. A creature with the Flying trait never falls through an opening while it can
/// act. Items fall at once. The void, under a map with no level below, is <see cref="CFVoidSystem"/>'s.
/// </para>
/// </summary>
/// <remarks>
/// Until 16 December 2026 every opening gave the second's grace and Grab an Edge, which let anyone walk across a hole
/// one or two tiles wide. The user asked for the save at holes in its place.
/// </remarks>
public sealed partial class CFLedgeGraceSystem : EntitySystem
{
    /// <summary>The Reflex DC to catch yourself at the edge of a hole in a floor.</summary>
    public const int HoleDc = 15;

    /// <summary>The Reflex DC of Grab an Edge, over open air.</summary>
    public const int GrabDc = 10;

    /// <summary>How long a creature hangs over open air before Grab an Edge. The user's choice, 12 December 2026.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a creature that caught itself is held at the edge with no new roll. Without it a held move key walks it
    /// back onto the hole a fifth of a second later, and one success is only a roll every step until one fails.
    /// </summary>
    public const float SteadySeconds = 2f;

    /// <summary>How long the choice to drop (<see cref="MeanToDrop"/>) waits for its hole.</summary>
    public const float DropSeconds = 8f;

    /// <summary>How far, in feet, floor is looked for when the last floor tile stood on is not known or is gone.</summary>
    public const float LedgeFeet = 10;

    /// <summary>A last floor tile further off than this, in tiles, is not where the creature just came from.</summary>
    private const float LastFloorReach = 3f;

    /// <summary>Ground this far below the level's floor, in levels, is an opening. Above it is rounding.</summary>
    private const float OpeningDepth = -0.01f;

    /// <summary>A ramp no further below than this, in levels, is stepped down onto.</summary>
    private const float RampStep = -0.6f;

    /// <summary>
    /// A body whose centre is no further than this from the middle of a ladder's tile, away from the wall, touches the
    /// ladder's grip strip (0.1 to 0.5 on the wall side) and takes hold. Further out it is out of the ladder's reach.
    /// </summary>
    private const float GripSide = -0.2f;

    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private CFCreatureFlightSystem _flight = default!;
    [Dependency] private CFWallClimbSystem _climb = default!;

    [Dependency] private IGameTiming _timing = default!;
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
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysicsQuery = default!;
    [Dependency] private EntityQuery<CFLedgeGraceComponent> _graceQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<CFLadderComponent> _ladderQuery = default!;
    [Dependency] private EntityQuery<CFZLevelHighGroundComponent> _highGroundQuery = default!;

    /// <summary>What lies on the level straight below a body that is over an opening.</summary>
    private enum Under : byte
    {
        /// <summary>No floor: open air.</summary>
        Nothing,

        /// <summary>Floor, or stairs: the opening is a hole in a floor.</summary>
        Floor,

        /// <summary>A ladder the body is in reach of, and would take hold of.</summary>
        Ladder,
    }

    [SubscribeLocalEvent]
    private void OnTileEntered(Entity<MobStateComponent> ent, ref CFZTileEnteredEvent args)
    {
        if (!_zPhysicsQuery.TryComp(ent, out var zPhysics))
            return;

        // A client only predicts its own bodies; the server's state brings the marker for the rest.
        if (_net.IsClient && (!_physicsQuery.TryComp(ent, out var physics) || !physics.Predict))
            return;

        if (!OverOpening(zPhysics))
        {
            if (_graceQuery.HasComp(ent))
                Release(ent);

            RememberFloor(ent, zPhysics);
            return;
        }

        if (_graceQuery.HasComp(ent) || _mobState.IsIncapacitated(ent, ent.Comp))
            return;

        // The AI crossing a level by a hole means to fall, so it neither rolls nor is held.
        if (HasComp<CFDropOnPurposeComponent>(ent) || CompOrNull<CFTerrainWalkerComponent>(ent)?.DiveUntil > _timing.CurTime
            || CompOrNull<CFGlidingComponent>(ent)?.Until > _timing.CurTime)
            return;

        // Someone who climbs walls runs down the one beside the opening.
        if (_climb.RunsDown(ent))
            return;

        var flying = _flight.CanFly(ent);
        var under = WhatIsUnder(ent);
        if (!flying)
        {
            // The opening over a ladder is the way onto it: whoever steps in on its side takes hold on the way down.
            if (under == Under.Ladder)
                return;

            // The Drop down verb: this is the hole it chose.
            if (under == Under.Floor && TakeDropChoice(ent))
                return;
        }

        // The marker holds it at floor height until the roll, which the server makes in its update, and for as long as
        // it is in the air. A client only sees it held until the server's word comes.
        var grace = EnsureComp<CFLedgeGraceComponent>(ent);
        SetFlying((ent.Owner, grace), flying);
        grace.OpenAir = under == Under.Nothing;
        grace.Ends = _timing.CurTime + (grace.OpenAir ? Grace : TimeSpan.Zero);
        Dirty(ent, grace);
        _zLevels.UpdateGravityState((ent, zPhysics));

        if (_net.IsServer && grace.OpenAir && !flying)
            _popup.PopupEntity(Loc.GetString("cf-ledge-teeter"), ent, ent, PopupType.LargeCaution);
    }

    // The z-level simulation marks a hovering creature InAir. Stock movement otherwise
    // ignores its input over a hole, and open sky would leave it drifting weightless.
    private void SetFlying(Entity<CFLedgeGraceComponent> ent, bool flying)
    {
        if (ent.Comp.Forever == flying)
            return;

        ent.Comp.Forever = flying;
        if (HasComp<GravityAffectedComponent>(ent))
            _gravity.RefreshWeightless(ent.Owner);

        if (!_net.IsServer)
            return;

        if (flying && !HasComp<CanMoveInAirComponent>(ent))
        {
            EnsureComp<CanMoveInAirComponent>(ent);
            ent.Comp.GaveAirMovement = true;
        }
        else if (!flying && ent.Comp.GaveAirMovement)
        {
            RemComp<CanMoveInAirComponent>(ent);
            ent.Comp.GaveAirMovement = false;
        }
    }

    [SubscribeLocalEvent]
    private void OnWeightless(Entity<CFLedgeGraceComponent> ent, ref IsWeightlessEvent args)
    {
        if (ent.Comp.Forever && !ent.Comp.Expired)
        {
            args.IsWeightless = false;
            args.Handled = true;
        }
    }

    [SubscribeLocalEvent]
    private void OnCheckGravity(Entity<CFLedgeGraceComponent> ent, ref CFCheckGravityEvent args)
    {
        if (!ent.Comp.Expired)
            args.Gravity = 0f;
    }

    /// <summary>Whether a body is over an opening with a level below it: what it would fall into.</summary>
    internal static bool OverOpening(CFZPhysicsComponent zPhysics)
    {
        // A ramp's slope close below is a step down, not a hole: one that crosses from tile to tile as it starts down a
        // row of ramps is on a new tile while still on the level above.
        var depth = zPhysics.CachedOnRamp ? RampStep : OpeningDepth;
        return zPhysics is { Fallable: true, VelocityGravity: true } && zPhysics.CachedGroundHeight < depth;
    }

    /// <summary>
    /// A player's choice to go down the next hole (the Drop down verb): for <see cref="DropSeconds"/> the first hole in
    /// a floor it steps into drops it with no save. Not open air: nobody is asked to mean a fall off an island.
    /// </summary>
    public void MeanToDrop(EntityUid uid)
    {
        if (!_net.IsServer)
            return;

        EnsureComp<CFLastFloorComponent>(uid).DropUntil = _timing.CurTime + TimeSpan.FromSeconds(DropSeconds);
        _popup.PopupEntity(Loc.GetString("cf-ledge-ready-drop"), uid, uid);
    }

    /// <summary>Whether a hole in a floor, with floor on the level below, is on one of the nine tiles round a creature.</summary>
    public bool HoleNear(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } map || !_zLevels.TryMapDown((map, null), out var below))
            return false;

        var here = _transform.GetWorldPosition(xform);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var world = here + new Vector2(x, y);
                if (!_void.HasFloor(xform.MapID, world) && FloorAt(below.Owner, world))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Spends the choice to drop, if the creature made one and it has not run out.</summary>
    private bool TakeDropChoice(EntityUid uid)
    {
        if (!_net.IsServer || !TryComp(uid, out CFLastFloorComponent? last) || _timing.CurTime >= last.DropUntil)
            return false;

        last.DropUntil = TimeSpan.Zero;
        _popup.PopupEntity(Loc.GetString("cf-ledge-drop"), uid, uid);
        return true;
    }

    /// <summary>What a body over an opening has on the level straight below it.</summary>
    private Under WhatIsUnder(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } map || !_zLevels.TryMapDown((map, null), out var below))
            return Under.Nothing;

        var world = _transform.GetWorldPosition(xform);
        if (!_maps.TryFindGridAt(below.Owner, world, out var gridUid, out var grid))
            return Under.Nothing;

        // A grid is found wherever its chunks reach, floor or not.
        var tile = _maps.WorldToTile(gridUid, grid, world);
        var floor = !_maps.GetTileRef(gridUid, grid, tile).Tile.IsEmpty;
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (_ladderQuery.HasComp(other) && InLaddersReach(uid, other.Value, world))
                return Under.Ladder;

            if (_highGroundQuery.HasComp(other))
                floor = true;
        }

        return floor ? Under.Floor : Under.Nothing;
    }

    /// <summary>
    /// Whether a body coming down at a point would take hold of a ladder: it is on its feet, and over the wall side
    /// of the ladder's tile, where the grip is. The ladder's own north is its wall.
    /// </summary>
    private bool InLaddersReach(EntityUid uid, EntityUid ladder, Vector2 world)
    {
        if (_standing.IsDown(uid))
            return false;

        var local = Vector2.Transform(world, _transform.GetInvWorldMatrix(ladder));
        return local.Y >= GripSide;
    }

    /// <summary>Whether a map has floor at a point: a floor tile on any grid there.</summary>
    private bool FloorAt(EntityUid map, Vector2 world)
    {
        return _maps.TryFindGridAt(map, world, out var gridUid, out var grid) &&
               !_maps.GetTileRef(gridUid, grid, _maps.WorldToTile(gridUid, grid, world)).Tile.IsEmpty;
    }

    /// <summary>
    /// Notes the floor tile a creature stands on, for when it next catches itself. The server's alone. This runs for
    /// every creature on every tile it enters, so it only asks whether there is a tile: whether that tile is still
    /// floor to stand on is asked when it is needed (<see cref="Footing"/>).
    /// </summary>
    private void RememberFloor(EntityUid uid, CFZPhysicsComponent zPhysics)
    {
        // In the air it stands on nothing: where a leap passes over is not where it stood.
        if (!_net.IsServer || zPhysics.Disabled)
            return;

        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var tile = _maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        if (_maps.GetTileRef(gridUid, grid, tile).Tile.IsEmpty)
            return;

        EnsureComp<CFLastFloorComponent>(uid).Floor = _maps.GridTileToLocal(gridUid, grid, tile);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Rolls are the server's: the client hears the result through the networked fields.
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFLedgeGraceComponent, CFZPhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grace, out var zPhysics, out var xform))
        {
            if (grace.Expired)
                continue;

            // Out cold it holds nothing and flies nowhere.
            if (_mobState.IsIncapacitated(uid))
            {
                Expire((uid, grace), zPhysics);
                continue;
            }

            // The trait may change while the creature is stationary. Give it the same chance as a walker.
            var flying = _flight.CanFly(uid);
            if (grace.Forever != flying)
            {
                SetFlying((uid, grace), flying);
                grace.Ends = now + (grace.OpenAir ? Grace : TimeSpan.Zero);
                Dirty(uid, grace);
            }

            // Flying, or thrown or leaping (it rolls where it comes down), or still in its second over open air.
            if (grace.Forever || zPhysics.Disabled || now < grace.Ends)
                continue;

            var held = grace.OpenAir ? GrabAnEdge((uid, grace), xform) : CatchItself((uid, grace), xform);
            if (!held)
                Expire((uid, grace), zPhysics);
        }
    }

    /// <summary>The Reflex save at the edge of a hole: on a success it is back on the floor it came from.</summary>
    private bool CatchItself(Entity<CFLedgeGraceComponent> ent, TransformComponent xform)
    {
        var uid = ent.Owner;
        var last = EnsureComp<CFLastFloorComponent>(uid);
        var now = _timing.CurTime;

        // It caught itself a moment ago and is still steadying: back from the edge, with no new roll and no word.
        if (now < last.SteadyUntil && Footing(uid, xform) is { } back)
        {
            PutBack(uid, back);
            return true;
        }

        var degree = _conditions.RollDefense(uid, CFDefenseType.Reflex, HoleDc, out var total);
        if (degree < CFDegree.Success)
        {
            _popup.PopupEntity(Loc.GetString("cf-ledge-slip", ("total", total), ("dc", HoleDc)), uid, uid, PopupType.LargeCaution);
            return false;
        }

        // In the middle of a wide gap, after a leap that fell short: quick enough, with nothing to be quick onto.
        if (Footing(uid, xform) is not { } floor)
        {
            _popup.PopupEntity(Loc.GetString("cf-ledge-no-hold"), uid, uid, PopupType.LargeCaution);
            return false;
        }

        last.SteadyUntil = now + TimeSpan.FromSeconds(SteadySeconds);
        PutBack(uid, floor);
        _popup.PopupEntity(
            Loc.GetString("cf-ledge-catch", ("total", total), ("dc", HoleDc)),
            Loc.GetString("cf-ledge-catch-others", ("name", Identity.Entity(uid, EntityManager))),
            uid,
            uid,
            PopupType.Medium);
        return true;
    }

    /// <summary>Grab an Edge, over open air: its reaction and a Reflex save, onto floor within reach.</summary>
    private bool GrabAnEdge(Entity<CFLedgeGraceComponent> ent, TransformComponent xform)
    {
        var uid = ent.Owner;
        var feet = LedgeFeet + (CompOrNull<CFSafeFallComponent>(uid)?.GlideFeet ?? 0);
        if (_void.FindLedge(uid, xform, feet) is not { } ledge)
            return false;

        if (!_void.TrySpendReaction(uid))
        {
            _popup.PopupEntity(Loc.GetString("cf-chasm-no-reaction"), uid, uid, PopupType.MediumCaution);
            return false;
        }

        var degree = _conditions.RollDefense(uid, CFDefenseType.Reflex, GrabDc, out var total);
        if (degree < CFDegree.Success)
        {
            _popup.PopupEntity(Loc.GetString("cf-chasm-grab-failed", ("total", total), ("dc", GrabDc)), uid, uid,
                PopupType.MediumCaution);
            return false;
        }

        PutBack(uid, ledge);
        _popup.PopupEntity(
            Loc.GetString("cf-chasm-grab", ("total", total), ("dc", GrabDc)),
            Loc.GetString("cf-chasm-grab-others", ("name", Identity.Entity(uid, EntityManager))),
            uid,
            uid,
            PopupType.Medium);
        return true;
    }

    /// <summary>Sets a creature on floor, standing still, and takes the marker off.</summary>
    private void PutBack(EntityUid uid, EntityCoordinates floor)
    {
        _transform.SetCoordinates(uid, floor);
        if (_physicsQuery.TryComp(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        Release(uid);
    }

    /// <summary>
    /// Where a creature that catches itself is put: the last floor tile it stood on, when that is on its map, near and
    /// still floor; otherwise the nearest floor in reach. Null when there is none.
    /// </summary>
    private EntityCoordinates? Footing(EntityUid uid, TransformComponent xform)
    {
        if (LastFloorNear(uid, xform) is { } last)
            return last;

        return _void.FindLedge(uid, xform, LedgeFeet + (CompOrNull<CFSafeFallComponent>(uid)?.GlideFeet ?? 0));
    }

    /// <summary>The last floor tile a creature stood on, if it is still one it could have just stepped off.</summary>
    private EntityCoordinates? LastFloorNear(EntityUid uid, TransformComponent xform)
    {
        if (!TryComp(uid, out CFLastFloorComponent? last) || !last.Floor.IsValid(EntityManager))
            return null;

        var gridUid = last.Floor.EntityId;
        if (!TryComp(gridUid, out MapGridComponent? grid) || _transform.GetMapId(last.Floor) != xform.MapID)
            return null;

        if (!CanStandOn(gridUid, grid, _maps.CoordinatesToTile(gridUid, grid, last.Floor)))
            return null;

        var away = (_transform.ToMapCoordinates(last.Floor).Position - _transform.GetWorldPosition(xform)).Length();
        return away <= LastFloorReach ? last.Floor : null;
    }

    /// <summary>A tile with floor that is not a chasm, lava or a wall: one a creature can be set down on.</summary>
    private bool CanStandOn(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return !_maps.GetTileRef(gridUid, grid, tile).Tile.IsEmpty && _chasmEdge.Solid(gridUid, grid, tile);
    }

    /// <summary>It was not held: gravity comes back and it falls. The marker stays until it is over floor.</summary>
    private void Expire(Entity<CFLedgeGraceComponent> ent, CFZPhysicsComponent zPhysics)
    {
        SetFlying(ent, false);
        ent.Comp.Expired = true;
        Dirty(ent);
        _zLevels.UpdateGravityState((ent, zPhysics));
    }

    /// <summary>Over floor again: the marker goes and gravity is as it was.</summary>
    internal void ReleaseForGlide(EntityUid uid) => Release(uid);

    private void Release(EntityUid uid)
    {
        if (!_graceQuery.TryComp(uid, out var grace))
            return;

        // The gravity check below still sees the component until the removal is done, so it has to read as over.
        SetFlying((uid, grace), false);
        grace.Expired = true;
        RemComp<CFLedgeGraceComponent>(uid);
        _zLevels.UpdateGravityState(uid);
    }
}
