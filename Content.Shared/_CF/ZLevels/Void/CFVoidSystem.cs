using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Chasm;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Flight.Components;
using Content.Shared.Gravity;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Void;

/// <summary>
/// The void under the open sky (<see cref="CFVoidComponent"/> on the map). A body with vertical physics that comes over
/// a spot with no floor on any grid, and with no level below to fall to, falls out of the world. An item goes at once.
/// A creature slips: it catches itself and can walk back for the map's grace, then spends its reaction on Grab an Edge,
/// a Reflex save, to be pulled onto floor within reach. If it fails, has no reaction, cannot act, or has no floor in
/// reach, it falls and is gone, with everything it carried. Something thrown, shot, leaping or flying is left alone
/// until it comes down. Roadmap 2.7, as decided on 15 November 2026.
/// </summary>
public sealed partial class CFVoidSystem : EntitySystem
{
    private static readonly SoundPathSpecifier FallingSound = new("/Audio/Effects/falling.ogg");

    /// <summary>How long the body takes to fall out of sight before it is deleted: stock's chasm animation.</summary>
    private static readonly TimeSpan FallTime = TimeSpan.FromSeconds(1.8);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CFChasmEdgeSystem _chasmEdge = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<CFVoidComponent> _voidQuery = default!;
    [Dependency] private EntityQuery<CFZMapComponent> _zMapQuery = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysicsQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    /// <summary>Scratch for grid lookups. Holds nothing between calls.</summary>
    private List<Entity<MapGridComponent>> _grids = new();

    [SubscribeLocalEvent]
    private void OnTileEntered(Entity<CFZPhysicsComponent> ent, ref CFZTileEnteredEvent args)
    {
        if (_net.IsServer)
            Check(ent);
    }

    /// <summary>A floor taken up under something: it may now be over the void.</summary>
    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (!_net.IsServer)
            return;

        var gridUid = args.Entity.Owner;
        var grid = args.Entity.Comp;
        var mapId = Transform(gridUid).MapID;
        foreach (var change in args.Changes)
        {
            if (!change.NewTile.IsEmpty)
                continue;

            var centre = _map.GridTileToWorldPos(gridUid, grid, change.GridIndices);
            var box = Box2.CenteredAround(centre, grid.TileSizeVector);
            foreach (var uid in _lookup.GetEntitiesIntersecting(mapId, box, LookupFlags.Uncontained))
            {
                if (_zPhysicsQuery.TryComp(uid, out var z))
                    Check((uid, z));
            }
        }
    }

    /// <summary>Starts watching a body that has come over the void.</summary>
    private void Check(Entity<CFZPhysicsComponent> ent)
    {
        if (HasComp<CFVoidSlipComponent>(ent) || NeverFalls(ent) || !OverVoid(ent, Transform(ent), out _))
            return;

        EnsureComp<CFVoidSlipComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnIsWeightless(Entity<CFVoidSlipComponent> ent, ref IsWeightlessEvent args)
    {
        if (!ent.Comp.Slipping || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        // A sky map has no gravity of its own, so off the island a creature would drift and could not steer. It has
        // caught itself at the edge, so it walks as on the ground and can step back.
        args.IsWeightless = false;
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnSlipState(Entity<CFVoidSlipComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _gravity.RefreshWeightless(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnSlipShutdown(Entity<CFVoidSlipComponent> ent, ref ComponentShutdown args)
    {
        _gravity.RefreshWeightless(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHoldsPlace(Entity<CFHoldsPlaceComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).Anchored || !_physicsQuery.TryComp(ent, out var body))
            return;

        _physics.SetBodyType(ent, BodyType.Static, body: body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var falling = EntityQueryEnumerator<CFVoidFallingComponent>();
        while (falling.MoveNext(out var uid, out var fall))
        {
            if (now >= fall.Gone)
                QueueDel(uid);
        }

        var query = EntityQueryEnumerator<CFVoidSlipComponent, CFZPhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var slip, out var z, out var xform))
        {
            if (HasComp<CFVoidFallingComponent>(uid) || HasComp<ChasmFallingComponent>(uid) || NeverFalls((uid, z)))
            {
                Release((uid, slip));
                continue;
            }

            if (!OverVoid(uid, xform, out var voidComp))
            {
                if (slip.Slipping)
                    _popup.PopupEntity(Loc.GetString("cf-void-footing"), uid, uid);

                Release((uid, slip));
                continue;
            }

            // It is thrown, shot, leaping or flying. It slips, or is lost, where it comes down.
            if (Floating(uid, z))
                continue;

            if (!HasComp<MobStateComponent>(uid))
            {
                Release((uid, slip));
                Fall(uid);
                continue;
            }

            if (!slip.Slipping)
            {
                StartSlipping((uid, slip), voidComp, now);
                continue;
            }

            if (now >= slip.SlipEnds)
                GrabAnEdge((uid, slip), xform);
        }
    }

    /// <summary>
    /// Whether a loose body is over the void: its map drops into it, no grid has floor under its centre, and no level
    /// below would catch it. A level below is vertical physics' business: it falls there, and may be over the void
    /// on that level.
    /// </summary>
    public bool OverVoid(EntityUid uid, TransformComponent xform, out CFVoidComponent voidComp)
    {
        voidComp = default!;
        if (xform.MapUid is not { } map
            || !_voidQuery.TryComp(map, out var found)
            || HasComp<BiomeComponent>(map)
            || xform.Anchored
            || !CFSharedZLevelsSystem.IsLoose(xform))
        {
            return false;
        }

        if (HasFloor(xform.MapID, _transform.GetWorldPosition(xform)))
            return false;

        if (_zMapQuery.TryComp(map, out var zMap) && _zLevels.TryMapDown((map, zMap), out _))
            return false;

        voidComp = found;
        return true;
    }

    /// <summary>Whether any grid on the map has a floor tile under the point. A lattice counts. A chasm is its own business.</summary>
    public bool HasFloor(MapId mapId, Vector2 position)
    {
        _grids.Clear();
        _map.FindGridsIntersecting(mapId, Box2.CenteredAround(position, new Vector2(0.02f)), ref _grids, approx: true, includeMap: true);
        foreach (var grid in _grids)
        {
            var tile = _map.WorldToTile(grid, grid.Comp, position);
            if (_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) && !tileRef.Tile.IsEmpty)
                return true;
        }

        return false;
    }

    /// <summary>A body that cannot fall at all: a ghost, or something that moves through the air on its own.</summary>
    private bool NeverFalls(Entity<CFZPhysicsComponent> ent)
    {
        return !ent.Comp.Fallable
               || !ent.Comp.VelocityGravity
               || HasComp<CanMoveInAirComponent>(ent)
               || HasComp<MovementIgnoreGravityComponent>(ent);
    }

    /// <summary>Up in the air for now: thrown, shot, leaping, flying or on a jetpack.</summary>
    private bool Floating(EntityUid uid, CFZPhysicsComponent z)
    {
        if (z.Disabled)
            return true;

        if (_physicsQuery.TryComp(uid, out var body) && body.BodyStatus == BodyStatus.InAir)
            return true;

        if (TryComp(uid, out CFZFlyerComponent? flyer) && flyer.Active)
            return true;

        return HasComp<ActiveJetpackComponent>(uid);
    }

    private void StartSlipping(Entity<CFVoidSlipComponent> ent, CFVoidComponent voidComp, TimeSpan now)
    {
        ent.Comp.SlipEnds = now + voidComp.Grace;
        ent.Comp.GrabDc = voidComp.GrabDc;
        ent.Comp.LeapFeet = voidComp.LeapFeet + (CompOrNull<CFSafeFallComponent>(ent)?.GlideFeet ?? 0);
        ent.Comp.Slipping = true;
        Dirty(ent);
        _gravity.RefreshWeightless(ent.Owner);

        // It catches itself, so it does not sail on over the edge with the speed it walked off at.
        if (_physicsQuery.TryComp(ent, out var body))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);

        _popup.PopupEntity(Loc.GetString("cf-void-slipping"), ent, ent, PopupType.LargeCaution);
    }

    /// <summary>Grab an Edge. It needs the creature able to act, with its reaction, and floor in reach.</summary>
    private void GrabAnEdge(Entity<CFVoidSlipComponent> ent, TransformComponent xform)
    {
        var uid = ent.Owner;
        var dc = ent.Comp.GrabDc;

        if (!_mobState.IsIncapacitated(uid) && FindLedge(uid, xform, ent.Comp.LeapFeet) is { } ledge)
        {
            if (TrySpendReaction(uid))
            {
                var degree = _conditions.RollDefense(uid, CFDefenseType.Reflex, dc, out var total);
                if (degree >= CFDegree.Success)
                {
                    _transform.SetCoordinates(uid, ledge);
                    if (_physicsQuery.TryComp(uid, out var body))
                        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

                    _popup.PopupEntity(
                        Loc.GetString("cf-chasm-grab", ("total", total), ("dc", dc)),
                        Loc.GetString("cf-chasm-grab-others", ("name", Identity.Entity(uid, EntityManager))),
                        uid,
                        uid,
                        PopupType.Medium);
                    Release(ent);
                    return;
                }

                _popup.PopupEntity(Loc.GetString("cf-chasm-grab-failed", ("total", total), ("dc", dc)), uid, uid, PopupType.MediumCaution);
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("cf-chasm-no-reaction"), uid, uid, PopupType.MediumCaution);
            }
        }

        Release(ent);
        Fall(uid);
    }

    /// <summary>
    /// Out of the world. Stock's chasm fall draws the body shrinking away and stops it moving; it is deleted here, since
    /// there is no chasm for stock to hand it to. A player's body going gives its job slot back.
    /// </summary>
    public void Fall(EntityUid uid)
    {
        if (HasComp<CFVoidFallingComponent>(uid) || HasComp<ChasmFallingComponent>(uid))
            return;

        var now = _timing.CurTime;
        EnsureComp<CFVoidFallingComponent>(uid).Gone = now + FallTime;

        var animation = EnsureComp<ChasmFallingComponent>(uid);
        animation.NextDeletionTime = now + TimeSpan.FromHours(1);
        Dirty(uid, animation);
        _blocker.UpdateCanMove(uid);

        _audio.PlayPvs(FallingSound, uid);
        if (HasComp<MobStateComponent>(uid))
        {
            _popup.PopupEntity(
                Loc.GetString("cf-void-fall"),
                Loc.GetString("cf-void-fall-others", ("name", Identity.Entity(uid, EntityManager))),
                uid,
                uid,
                PopupType.LargeCaution);
        }
    }

    /// <summary>Grab an Edge is a reaction. A creature that does not track reactions always has one.</summary>
    private bool TrySpendReaction(EntityUid uid)
    {
        return !HasComp<CFCombatOptionsComponent>(uid) || _conditions.TrySpendReaction(uid, CFReactions.Edge);
    }

    private void Release(Entity<CFVoidSlipComponent> ent)
    {
        if (ent.Comp.Slipping)
        {
            ent.Comp.Slipping = false;
            Dirty(ent);
            _gravity.RefreshWeightless(ent.Owner);
        }

        RemCompDeferred<CFVoidSlipComponent>(ent);
    }

    /// <summary>
    /// The nearest floor tile within <paramref name="feet"/>, on any grid of the map, that a creature can stand on and
    /// reach with nothing in the way.
    /// </summary>
    private EntityCoordinates? FindLedge(EntityUid uid, TransformComponent xform, float feet)
    {
        var origin = _transform.GetMapCoordinates(uid, xform);
        var range = feet / 5f;

        _grids.Clear();
        _map.FindGridsIntersecting(origin.MapId, Box2.CenteredAround(origin.Position, new Vector2(range * 2 + 2)),
            ref _grids, approx: true, includeMap: true);

        EntityCoordinates? best = null;
        var bestDistance = float.MaxValue;
        foreach (var grid in _grids)
        {
            var local = Vector2.Transform(origin.Position, _transform.GetInvWorldMatrix(grid));
            foreach (var tile in _map.GetLocalTilesIntersecting(grid, grid.Comp, new Circle(local, range + 0.5f)))
            {
                var centre = _map.GridTileToLocal(grid, grid.Comp, tile.GridIndices);
                var distance = (centre.Position - local).Length();
                if (distance > range + 0.5f || distance >= bestDistance || !_chasmEdge.Solid(grid, grid.Comp, tile.GridIndices))
                    continue;

                if (!_interaction.InRangeUnobstructed(origin, _transform.ToMapCoordinates(centre), range + 1f,
                        CollisionGroup.Impassable, e => e == uid))
                {
                    continue;
                }

                best = centre;
                bestDistance = distance;
            }
        }

        return best;
    }
}
