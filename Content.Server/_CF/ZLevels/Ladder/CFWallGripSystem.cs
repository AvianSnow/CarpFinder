using System.Numerics;
using Content.Shared.CF.Items;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.CF.ZLevels.Ladder;

/// <summary>Lays the grips a wall climber holds on to, and takes them up again. See <see cref="CFWallClimberComponent"/>.</summary>
public sealed partial class CFWallGripSystem : EntitySystem
{
    private const float CheckEvery = 0.1f;

    /// <summary>The highest wall that can be climbed, in levels.</summary>
    private const int MostLevels = 6;

    /// <summary>How far toward the wall from the middle of its tile a creature has to be, in tiles.</summary>
    private const float AgainstWall = 0.05f;

    /// <summary>A grip is taken up once its climber is this far from it, in tiles.</summary>
    private const float LeftBehind = 1.3f;

    private static readonly TimeSpan Warning = TimeSpan.FromSeconds(6);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFLadderSystem _ladders = default!;
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private CFWallClimbSystem _climb = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TurfSystem _turf = default!;

    private readonly List<EntityUid> _ending = new();
    private float _accumulator;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < CheckEvery)
            return;

        _accumulator = 0f;
        var now = _timing.CurTime;
        _ending.Clear();
        var query = EntityQueryEnumerator<CFWallClimberComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var climber, out var xform))
        {
            if (now >= climber.Until || !CFWornMagicComponent.StillWorn(EntityManager, climber.Item, uid))
            {
                _ending.Add(uid);
                continue;
            }

            if (!climber.Warned && climber.Until - now <= Warning)
            {
                climber.Warned = true;
                _popup.PopupEntity(Loc.GetString("cf-wall-climb-soon"), uid, uid, PopupType.LargeCaution);
            }

            if (climber.Grips.Count > 0 && Left(uid, climber))
                TakeUp(climber);

            if (climber.Grips.Count == 0)
                TryLay(uid, climber, xform);
        }

        foreach (var uid in _ending)
        {
            RemComp<CFWallClimberComponent>(uid);
            _popup.PopupEntity(Loc.GetString("cf-wall-climb-ends"), uid, uid);
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFWallClimberComponent> ent, ref ComponentShutdown args)
    {
        TakeUp(ent.Comp);
    }

    private void TakeUp(CFWallClimberComponent climber)
    {
        foreach (var grip in climber.Grips)
        {
            QueueDel(grip);
        }

        climber.Grips.Clear();
    }

    /// <summary>Whether the climber has left the column its grips are in. They stand one over another.</summary>
    private bool Left(EntityUid uid, CFWallClimberComponent climber)
    {
        var grip = climber.Grips[0];
        return TerminatingOrDeleted(grip)
            || (_transform.GetWorldPosition(grip) - _transform.GetWorldPosition(uid)).Length() > LeftBehind;
    }

    /// <summary>Lays grips up the wall a creature on the ground is pushing into, if it can be climbed. Public for tests.</summary>
    public bool TryLay(EntityUid uid, CFWallClimberComponent climber, TransformComponent xform)
    {
        if (!_climb.IsClimbing(uid)
            || _standing.IsDown(uid)
            || !TryComp(uid, out InputMoverComponent? mover)
            || xform.GridUid is not { } gridUid
            || !TryComp(gridUid, out MapGridComponent? grid)
            || xform.MapUid is not { } map)
        {
            return false;
        }

        var push = _ladders.GetInputDirection(uid, mover);
        if (push == Vector2.Zero)
            return false;

        push = (-_transform.GetWorldRotation(gridUid)).RotateVec(push);
        var here = Vector2.Transform(_transform.GetWorldPosition(uid), _transform.GetInvWorldMatrix(gridUid));
        var tile = _maps.LocalToTile(gridUid, grid, new EntityCoordinates(gridUid, here));
        var off = here - _maps.GridTileToLocal(gridUid, grid, tile).Position;
        foreach (var side in new[] { new Vector2i(Math.Sign(push.X), 0), new Vector2i(0, Math.Sign(push.Y)) })
        {
            var way = (Vector2) side;
            if (side == Vector2i.Zero
                || Vector2.Dot(push, way) < 0.3f
                || Vector2.Dot(off, way) < AgainstWall
                || !_climb.HasWall(gridUid, grid, tile + side))
            {
                continue;
            }

            var levels = Height((gridUid, grid), map, tile, tile + side);
            if (levels == 0)
                continue;

            Lay(climber, map, levels, _maps.GridTileToWorldPos(gridUid, grid, tile), _transform.GetWorldRotation(gridUid) + (-way).ToWorldAngle());
            return true;
        }

        return false;
    }

    /// <summary>
    /// How many levels up the top of a wall is: 0 when it cannot be climbed, for something over the climber's head,
    /// or no floor to step onto.
    /// </summary>
    private int Height(Entity<MapGridComponent> grid, EntityUid map, Vector2i tile, Vector2i wall)
    {
        // Under a roof that is no floor of a level, such as a cave's.
        if (TryComp(grid, out RoofComponent? roof) && _roofs.IsRooved((grid, grid.Comp, roof), tile))
            return 0;

        var from = _maps.GridTileToWorldPos(grid, grid.Comp, tile);
        var top = _maps.GridTileToWorldPos(grid, grid.Comp, wall);
        for (var up = 1; up <= MostLevels; up++)
        {
            if (!_levels.TryMapOffset((map, null), up, out var level) || HasFloor(level, from))
                return 0;

            // Nothing on top of the wall to stand on.
            if (!_maps.TryFindGridAt(level, top, out var aboveUid, out var above))
                return 0;

            var at = _maps.WorldToTile(aboveUid, above, top);
            if (!_maps.TryGetTileRef(aboveUid, above, at, out var floor) || floor.Tile.IsEmpty)
                return 0;

            // The wall goes on.
            if (_climb.HasWall(aboveUid, above, at))
                continue;

            return _turf.IsTileBlocked(floor, CollisionGroup.Impassable) ? 0 : up;
        }

        return 0;
    }

    private bool HasFloor(EntityUid map, Vector2 world)
    {
        return _maps.TryFindGridAt(map, world, out var gridUid, out var grid)
            && _maps.TryGetTileRef(gridUid, grid, _maps.WorldToTile(gridUid, grid, world), out var tile)
            && !tile.Tile.IsEmpty;
    }

    private void Lay(CFWallClimberComponent climber, EntityUid map, int levels, Vector2 at, Angle rotation)
    {
        for (var up = 0; up < levels; up++)
        {
            var level = map;
            if (up > 0)
            {
                if (!_levels.TryMapOffset((map, null), up, out var above))
                    return;

                level = above;
            }

            climber.Grips.Add(Spawn(climber.Grip, new MapCoordinates(at, Comp<MapComponent>(level).MapId), rotation: rotation));
        }
    }
}
