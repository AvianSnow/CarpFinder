using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Wall;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Items;

/// <summary>Magic that makes a way where there was none: a climbing rope, a ladder out of a pocket, a door in a wall.</summary>
public sealed partial class CFRaisedWaysSystem : EntitySystem
{
    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private CFSpatialQuerySystem _near = default!;
    [Dependency] private CFWallClimbSystem _walls = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private readonly List<Entity<MobStateComponent>> _there = new();

    #region Ladders

    [SubscribeLocalEvent]
    private void OnRaise(Entity<CFRaiseLadderActionComponent> action, ref CFRaiseLadderEvent args)
    {
        if (args.Handled || CFWornMagicComponent.ItemOf(EntityManager, action) is not { } rope)
            return;

        if (TryRaise(args.Performer, args.Target, action.Comp.Ladder, action.Comp.Levels) is not { } raised)
        {
            _popup.PopupEntity(Loc.GetString("cf-raise-ladder-nowhere"), args.Performer, args.Performer);
            return;
        }

        args.Handled = true;
        var comp = EnsureComp<CFClimbingRopeComponent>(rope);
        foreach (var old in comp.Raised)
        {
            QueueDel(old);
        }

        comp.Raised = raised;
        _audio.PlayPvs(action.Comp.Sound, args.Performer);
    }

    [SubscribeLocalEvent]
    private void OnLadderUnfolds(Entity<CFUnfoldsLadderComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var ahead = Transform(args.User).Coordinates.Offset(Transform(args.User).LocalRotation.ToWorldVec());
        if (!_actions.CanAffordActions(args.User, 1))
        {
            _actions.TrySpendActions(args.User, 1);
            return;
        }

        if (TryRaise(args.User, ahead, ent.Comp.Ladder, ent.Comp.Levels) == null)
        {
            _popup.PopupEntity(Loc.GetString("cf-raise-ladder-nowhere"), args.User, args.User);
            return;
        }

        _actions.TrySpendActions(args.User, 1);
        _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Effects/box_deploy.ogg"), args.User);
        QueueDel(ent);
    }

    [SubscribeLocalEvent]
    private void OnFreeLadder(Entity<CFFreeLadderComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.EdgeEntity = Spawn(ent.Comp.Edge, _transform.GetMapCoordinates(ent), rotation: _transform.GetWorldRotation(ent));
    }

    [SubscribeLocalEvent]
    private void OnFreeLadderGone(Entity<CFFreeLadderComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.EdgeEntity is { } edge && !TerminatingOrDeleted(edge))
            QueueDel(edge);
    }

    /// <summary>
    /// Sets a ladder on an open spot, one stretch for each level: up to the nearest floor beside it when there is floor under
    /// the spot, down to the first floor below when there is none.
    /// </summary>
    /// <returns>The stretches, or null when it would lead nowhere.</returns>
    public List<EntityUid>? TryRaise(EntityUid user, EntityCoordinates at, EntProtoId ladder, int levels)
    {
        var aimed = _transform.ToMapCoordinates(at);
        if (Transform(user).MapUid is not { } map || aimed.MapId != Transform(user).MapID)
            return null;

        // The middle of the tile, on the grid the user stands on: there may be none under a spot that is open. Levels lie
        // one over another, so the same spot counts on each.
        if (Transform(user).GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return null;

        var spot = _maps.GridTileToWorldPos(gridUid, grid, _maps.WorldToTile(gridUid, grid, aimed.Position));
        var turn = _transform.GetWorldRotation(gridUid);
        var from = _transform.GetWorldPosition(user);
        if (HasFloor(map, spot, out var blocked))
        {
            if (blocked)
                return null;

            for (var up = 1; up <= levels; up++)
            {
                if (!_levels.TryMapOffset((map, null), up, out var above) || HasFloor(above, spot, out _))
                    return null;

                if (Edge(map, above, spot, turn, from, near: false) is { } side)
                    return Lay(ladder, map, 0, up, spot, side);
            }

            return null;
        }

        if (Edge(null, map, spot, turn, from, near: true) is not { } over)
            return null;

        for (var down = 1; down <= levels; down++)
        {
            if (!_levels.TryMapOffset((map, null), -down, out var below))
                return null;

            if (HasFloor(below, spot, out var full))
                return full ? null : Lay(ladder, map, -down, 0, spot, over);
        }

        return null;
    }

    /// <summary>
    /// Which side of the spot has floor to climb out onto, on a level. The wall under a ledge comes first, then the side
    /// nearest the user when it is on that level, or farthest away when it stands below.
    /// </summary>
    private Vector2? Edge(EntityUid? under, EntityUid level, Vector2 spot, Angle turn, Vector2 user, bool near)
    {
        Vector2? best = null;
        var score = float.MinValue;
        foreach (var side in Sides)
        {
            var way = turn.RotateVec(side);
            if (!HasFloor(level, spot + way, out var blocked) || blocked)
                continue;

            var distance = (spot + way - user).Length();
            var worth = near ? -distance : distance;
            if (under is { } low
                && _maps.TryFindGridAt(low, spot + way, out var gridUid, out var grid)
                && _walls.HasWall(gridUid, grid, _maps.WorldToTile(gridUid, grid, spot + way)))
            {
                worth += 100f;
            }

            if (worth <= score)
                continue;

            score = worth;
            best = way;
        }

        return best;
    }

    private bool HasFloor(EntityUid map, Vector2 world, out bool blocked)
    {
        blocked = false;
        if (!_maps.TryFindGridAt(map, world, out var gridUid, out var grid)
            || !_maps.TryGetTileRef(gridUid, grid, _maps.WorldToTile(gridUid, grid, world), out var tile)
            || tile.Tile.IsEmpty)
        {
            return false;
        }

        blocked = _turf.IsTileBlocked(tile, CollisionGroup.Impassable);
        return true;
    }

    private List<EntityUid> Lay(EntProtoId ladder, EntityUid map, int from, int to, Vector2 spot, Vector2 way)
    {
        var laid = new List<EntityUid>();
        for (var level = from; level < to; level++)
        {
            var on = map;
            if (level != 0)
            {
                if (!_levels.TryMapOffset((map, null), level, out var other))
                    break;

                on = other;
            }

            // The side to climb out on is to a ladder's north, as a wall is.
            laid.Add(Spawn(ladder, new MapCoordinates(spot, Comp<MapComponent>(on).MapId), rotation: (-way).ToWorldAngle()));
        }

        return laid;
    }

    #endregion

    #region Insistent Door Knocker

    [SubscribeLocalEvent]
    private void OnKnock(Entity<CFKnockDoorActionComponent> action, ref CFKnockDoorEvent args)
    {
        if (args.Handled || CFWornMagicComponent.ItemOf(EntityManager, action) is not { } knocker)
            return;

        if (TryKnock(args.Performer, knocker, args.Target, action.Comp.Door) is not { } door)
        {
            _popup.PopupEntity(Loc.GetString("cf-knocker-cannot"), args.Performer, args.Performer);
            return;
        }

        args.Handled = true;
        _audio.PlayPvs(action.Comp.Sound, door);
    }

    /// <summary>Turns a wall one tile thick beside the user into a door. Null when that wall will not do.</summary>
    public EntityUid? TryKnock(EntityUid user, EntityUid knocker, EntityCoordinates at, EntProtoId door)
    {
        if (Transform(user).GridUid is not { } gridUid
            || !TryComp(gridUid, out MapGridComponent? grid)
            || !_maps.TryFindGridAt(_transform.ToMapCoordinates(at), out var aimed, out _)
            || aimed != gridUid)
        {
            return null;
        }

        var tile = _maps.CoordinatesToTile(gridUid, grid, at);
        var side = tile - _maps.CoordinatesToTile(gridUid, grid, Transform(user).Coordinates);
        if (Math.Abs(side.X) + Math.Abs(side.Y) != 1
            || !_walls.HasWall(gridUid, grid, tile)
            || !_maps.TryGetTileRef(gridUid, grid, tile + side, out var beyond)
            || beyond.Tile.IsEmpty
            || _turf.IsTileBlocked(beyond, CollisionGroup.Impassable))
        {
            return null;
        }

        EntityUid? wall = null;
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WallComponent>(uid) && MetaData(uid.Value).EntityPrototype != null)
                wall = uid;
        }

        if (wall is not { } solid)
            return null;

        var prototype = MetaData(solid).EntityPrototype!.ID;
        var rotation = Transform(solid).LocalRotation;
        Del(solid);
        var made = Spawn(door, _maps.GridTileToLocal(gridUid, grid, tile));
        _transform.SetLocalRotation(made, side.X == 0 ? Angle.Zero : Angle.FromDegrees(90));
        var comp = EnsureComp<CFKnockedDoorComponent>(made);
        comp.Wall = prototype;
        comp.WallRotation = rotation;
        var place = _containers.EnsureContainer<ContainerSlot>(made, CFKnockedDoorComponent.Container);
        if (!_hands.TryDropIntoContainer(user, knocker, place, checkActionBlocker: false))
            _containers.Insert(knocker, place, force: true);

        return made;
    }

    [SubscribeLocalEvent]
    private void OnDoorVerbs(Entity<CFKnockedDoorComponent> door, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-knocker-verb-take"),
            Message = Loc.GetString("cf-knocker-verb-take-desc"),
            Act = () => TryRelease(door, user),
        });
    }

    /// <summary>Takes the knocker off, and the wall is a wall again. Not while anyone stands in the way.</summary>
    public bool TryRelease(Entity<CFKnockedDoorComponent> door, EntityUid user)
    {
        if (TerminatingOrDeleted(door))
            return false;

        _there.Clear();
        _near.GetEntitiesInRadius(_transform.GetMapCoordinates(door), 0.5f + CFSpatialQuerySystem.BodyRadius, _there);
        foreach (var other in _there)
        {
            // Beside the door is fine, in the doorway is not.
            var off = _transform.GetWorldPosition(other) - _transform.GetWorldPosition(door);
            if (MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Y)) >= 0.75f)
                continue;

            _popup.PopupEntity(Loc.GetString("cf-knocker-someone"), door, user);
            return false;
        }

        if (!_actions.TrySpendActions(user, 1))
            return false;

        var where = Transform(door).Coordinates;
        if (_containers.TryGetContainer(door, CFKnockedDoorComponent.Container, out var place))
        {
            foreach (var knocker in _containers.EmptyContainer(place, force: true, destination: Transform(user).Coordinates))
            {
                _hands.TryPickupAnyHand(user, knocker);
            }
        }

        var wall = door.Comp.Wall;
        var rotation = door.Comp.WallRotation;
        Del(door);
        if (wall is { } solid)
            _transform.SetLocalRotation(SpawnAttachedTo(solid, where), rotation);

        _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg"), where);
        return true;
    }

    #endregion
}
