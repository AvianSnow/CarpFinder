// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using System.Numerics;
using Robust.Shared.Analyzers;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem
{
    /// <summary>Bodies that moved since the last step. Holds nothing between steps.</summary>
    private readonly HashSet<EntityUid> _dirtyMovementBodies = new();

    private readonly List<EntityUid> _dirtyScratch = new();

    /// <summary>
    /// Returns the last cached distance to the floor.
    /// </summary>
    /// <param name="target">The entity, the distance to the floor which we calculate</param>
    /// <returns></returns>
    [PublicAPI]
    public float DistanceToGround(Entity<CFZPhysicsComponent?> target)
    {
        if (!Resolve(target, ref target.Comp, false))
            return 0;

        return target.Comp.LocalPosition - target.Comp.CachedGroundHeight;
    }

    /// <summary>Scratch for <see cref="OnTileChanged"/>. Holds nothing between calls.</summary>
    private readonly HashSet<EntityUid> _onChangedTile = new();

    /// <summary>
    /// CarpFinder: a broadcast, because a level that is a map holding grids changes its tiles on a grid, never on the
    /// map. Only a tile that became floor or stopped being floor changes the ground. Each body on it has its ground
    /// worked out again and hears <see cref="CFZTileEnteredEvent"/>, which is how the void learns of a floor taken
    /// up under something.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        var grid = args.Entity;

        // Stock's dungeon job keeps writing tiles to a planet grid while the planet is being deleted.
        if (TerminatingOrDeleted(grid.Owner) || !TryComp(grid.Owner, out TransformComponent? gridXform))
            return;

        var mapId = gridXform.MapID;
        if (mapId == MapId.Nullspace)
            return;

        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty == change.OldTile.IsEmpty)
                continue;

            // A map-wide box: what stood on a tile that was taken up is no longer in the grid's own lookup.
            _onChangedTile.Clear();
            var centre = _map.GridTileToWorldPos(grid.Owner, grid.Comp, change.GridIndices);
            var box = Box2.CenteredAround(centre, grid.Comp.TileSizeVector);
            _lookup.GetEntitiesIntersecting(mapId, box, _onChangedTile, LookupFlags.Uncontained);
            foreach (var uid in _onChangedTile)
            {
                if (!ZPhysicsQuery.TryComp(uid, out var zComp))
                    continue;

                RequestCacheMovement((uid, zComp), groundChanged: true);
                RefreshBody((uid, zComp));
            }
        }
    }

    /// <param name="groundChanged">
    /// CarpFinder: the floor under the body may be different although it is on the same tile: the tile was changed,
    /// the body changed level, or it has only just appeared.
    /// </param>
    private void RequestCacheMovement(Entity<CFZPhysicsComponent> entity, bool force = true, bool groundChanged = false)
    {
        var tile = _transform.GetGridOrMapTilePosition(entity);

        if (tile == entity.Comp.CachedTile && !force)
            return;

        var moved = tile != entity.Comp.CachedTile;
        entity.Comp.CachedTile = tile;
        entity.Comp.CachedGroundHeight = ComputeGroundHeightInternal((entity, entity), out var sticky);
        entity.Comp.CachedStickyGround = sticky;

        // CarpFinder: the void fall (CFVoidSystem) checks a body only when it comes over a new tile, not every tick.
        if (moved || groundChanged)
        {
            // Off its grid the map decides, and a level in the sky has no gravity of its own: see OnWeightless.
            if (Transform(entity).GridUid == null && _gravityQuery.HasComp(entity))
                _gravity.RefreshWeightless(entity.Owner);

            var ev = new CFZTileEnteredEvent();
            RaiseLocalEvent(entity, ref ev);
        }
    }

    /// <summary>
    /// CarpFinder: the open tile over the upper half of a ramp has no floor, so a body there is on no grid, and the map
    /// of a level in the sky has no gravity. It stands on the ramp all the same. Without this everyone at the top of
    /// a stair or a dirt cliff was weightless for half a tile: no grip, no steering, and the floating animation.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnWeightless(Entity<CFZPhysicsComponent> ent, ref IsWeightlessEvent args)
    {
        if (args.Handled || !ent.Comp.VelocityGravity || Transform(ent).GridUid != null)
            return;

        if (!HighGroundStraightBelow(ent))
            return;

        args.IsWeightless = false;
        args.Handled = true;
    }

    /// <summary>
    /// CarpFinder: whether a ramp stands on the level straight below a body. Looked up afresh: gravity is asked about as
    /// the parent changes, before the ground is cached again, and the cached height is 0 where no level lies below.
    /// </summary>
    private bool HighGroundStraightBelow(EntityUid uid)
    {
        if (Transform(uid).MapUid is not { } map || !TryMapDown((map, null), out var below))
            return false;

        var worldPos = _transform.GetWorldPosition(uid);
        if (!_map.TryFindGridAt(below.Owner, worldPos, out var gridUid, out var grid))
            return false;

        var anchored = _map.GetAnchoredEntities(gridUid, grid, _map.WorldToTile(gridUid, grid, worldPos));
        while (anchored.MoveNext(out var other))
        {
            if (_zHighGroundQuery.HasComp(other))
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnMoveEvent(Entity<CFZPhysicsComponent> entity, ref MoveEvent args)
    {
        _dirtyMovementBodies.Add(entity);

        // CarpFinder: the client's own body was put back where the server last had it, to be predicted forward again.
        // Its tile goes back with it. Otherwise the first step of the replay came over a "new" tile halfway down a
        // ramp, which from the level above looks like a hole stepped into from the side, and it hung there.
        if (_timing.ApplyingState && Simulated(entity))
            entity.Comp.CachedTile = _transform.GetGridOrMapTilePosition(entity);
    }

    [SubscribeLocalEvent]
    private void OnZLevelMapMove(Entity<CFZPhysicsComponent> ent, ref CFZLevelMapMoveEvent args)
    {
        RequestCacheMovement(ent, groundChanged: true);
    }

    /// <summary>
    /// Computes the "ground height" relative to the entity's current Z-level.
    /// Returns values where 0 means ground on the same level, -1 means ground one level below,
    /// and intermediate values are possible for high ground entities (stairs).
    /// </summary>
    private float ComputeGroundHeightInternal(Entity<CFZPhysicsComponent?> target, out bool stickyGround, int maxFloors = 1)
    {
        stickyGround = false;

        if (!Resolve(target, ref target.Comp, false))
            return 0;

        var xform = Transform(target);
        if (!_zMapQuery.TryComp(xform.MapUid, out var zMapComp))
            return 0;

        var worldPos = _transform.GetWorldPosition(target);

        //Select current map by default
        Entity<CFZMapComponent> checkingMap = (xform.MapUid.Value, zMapComp);

        for (var floor = 0; floor <= maxFloors; floor++)
        {
            if (floor != 0) //Select map below
            {
                // CarpFinder: a planet's ground (a map with a biome) empties tiles of its own wherever a chunk far from
                // players is unloaded, and the earth round a village's basements lies under the whole planet. On such
                // a map an empty tile is a way down only where the site dug a hole on purpose, over a basement's stair
                // or ladder; anywhere else the body stands at this level's height, as on ground.
                if (_biomeQuery.HasComp(checkingMap) && !IsDugHole(checkingMap, worldPos))
                    return -(floor - 1);

                // CarpFinder: with no level below, the body stands at this level's height. What happens over
                // nothing is the void's business (CFVoidSystem), not a fall that is tried every tick.
                if (!TryMapOffset((checkingMap.Owner, checkingMap.Comp), -floor, out var tempCheckingMap))
                    return -(floor - 1);

                checkingMap = tempCheckingMap;
            }

            //Find whichever grid (structure or planet) provides the floor here.
            if (!_map.TryFindGridAt(checkingMap, worldPos, out var gridUid, out var grid))
                continue;

            var gridTile = _map.WorldToTile(gridUid, grid, worldPos);

            // CarpFinder: the highest piece of high ground on the tile counts, not whichever is found first.
            var gridLocal = _map.WorldToLocal(gridUid, grid, worldPos) / grid.TileSize;
            var local = new Vector2((gridLocal.X % 1 + 1) % 1, (gridLocal.Y % 1 + 1) % 1);
            float? best = null;
            var bestSticky = false;

            var query = _map.GetAnchoredEntities(gridUid, grid, gridTile);
            while (query.MoveNext(out var uid))
            {
                if (!_zHighGroundQuery.TryComp(uid, out var heightComp) || heightComp.HeightCurve.Count == 0)
                    continue;

                var height = HighGroundHeight(heightComp, Transform(uid.Value).LocalRotation.GetCardinalDir(), local);
                if (best != null && height <= best)
                    continue;

                best = height;
                bestSticky = heightComp.Stick && target.Comp.Velocity < 0 && target.Comp.Velocity > -2f;
            }

            if (best is { } ground)
            {
                stickyGround = bestSticky;
                return -floor + ground;
            }

            //No ZEntities found, check floor tiles
            if (_map.TryGetTileRef(gridUid, grid, gridTile, out var tileRef) &&
                !tileRef.Tile.IsEmpty)
                return -floor; // tile ground has groundY == 0 -> -floor
        }

        // CarpFinder: a hole dug through a planet's ground with nothing under it holds the body at this level's height.
        if (_biomeQuery.HasComp(xform.MapUid))
            return 0;

        return -maxFloors;
    }

    /// <summary>CarpFinder: whether a site dug the tile of <paramref name="map"/> at a point on purpose, as a way down.</summary>
    private bool IsDugHole(EntityUid map, Vector2 worldPos)
    {
        if (!_dugHolesQuery.TryComp(map, out var dug) || dug.Holes.Count == 0 || !_gridQuery.TryComp(map, out var grid))
            return false;

        return dug.Holes.Contains(_map.WorldToTile(map, grid, worldPos));
    }

    /// <summary>The height of a piece of high ground (stairs, a ramp) at a point inside its tile, 0 to 1 each way.</summary>
    private static float HighGroundHeight(CFZLevelHighGroundComponent heightComp, Direction dir, Vector2 local)
    {
        var curve = heightComp.HeightCurve;
        if (curve.Count == 1)
            return curve[0];

        var t = dir switch
        {
            Direction.East => heightComp.Corner ? (local.X + 1f - local.Y) / 2f : local.X,
            Direction.West => heightComp.Corner ? (1f - local.X + local.Y) / 2f : 1f - local.X,
            Direction.North => heightComp.Corner ? (local.X + local.Y) / 2f : local.Y,
            Direction.South => heightComp.Corner ? (1f - local.X + 1f - local.Y) / 2f : 1f - local.Y,
            _ => 0.5f,
        };

        t = float.Clamp(t, 0f, 1f);

        var step = 1f / (curve.Count - 1);
        var index = (int)(t / step);
        var frac = (t - index * step) / step;

        var y0 = curve[Math.Clamp(index, 0, curve.Count - 1)];
        var y1 = curve[Math.Clamp(index + 1, 0, curve.Count - 1)];

        return MathHelper.Lerp(y0, y1, frac);
    }

    /// <summary>
    /// Checks whether there is a ceiling above the specified entity (tiles on the layer above).
    /// If there are no Z-levels above, false will be returned.
    /// </summary>
    [PublicAPI]
    public bool HasTileAbove(EntityUid ent, Entity<CFZMapComponent?>? currentMapUid = null)
    {
        currentMapUid ??= Transform(ent).MapUid;

        if (currentMapUid is null)
            return false;

        if (!TryMapUp(currentMapUid.Value, out var mapAboveUid))
            return false;

        var worldPos = _transform.GetWorldPosition(ent);
        if (!_map.TryFindGridAt(mapAboveUid, worldPos, out var gridUid, out var grid))
            return false;

        if (_map.TryGetTileRef(gridUid, grid, worldPos, out var tileRef) &&
            !tileRef.Tile.IsEmpty)
            return true;

        return false;
    }

    /// <summary>
    /// Checks whether any grid on the map above has a non-empty tile at the given world position.
    /// World-position overload of <see cref="HasTileAbove(EntityUid, Entity{CFZMapComponent?}?)"/>.
    /// </summary>
    [PublicAPI]
    public bool HasTileAbove(Vector2 worldPos, Entity<CFZMapComponent?> currentMap)
    {
        if (!TryMapUp(currentMap, out var mapAboveUid))
            return false;

        if (!_map.TryFindGridAt(mapAboveUid, worldPos, out var gridUid, out var grid))
            return false;

        return _map.TryGetTileRef(gridUid, grid, worldPos, out var tileRef) && !tileRef.Tile.IsEmpty;
    }

    [PublicAPI]
    public void SetZPosition(Entity<CFZPhysicsComponent?> ent, float newPosition)
    {
        if (!Resolve(ent.Owner, ref ent.Comp))
            return;

        ent.Comp.LocalPosition = newPosition;
        DirtyField(ent, ent.Comp, nameof(CFZPhysicsComponent.LocalPosition));
        WakeBody(ent);
    }

    [PublicAPI]
    public void UpdateGravityState(Entity<CFZPhysicsComponent?> ent)
    {
        if (!Resolve(ent.Owner, ref ent.Comp))
            return;

        var ev = new CFCheckGravityEvent();
        RaiseLocalEvent(ent.Owner, ev);

        SetZGravity(ent, ev.Gravity);
    }

    /// <summary>
    /// Recomputes <see cref="CFZPhysicsComponent.VelocityRaiseEvent"/> by asking subscribers of
    /// <see cref="CFRefreshVelocityRaiseEvent"/> whether they need <see cref="CFGetZVelocityEvent"/>.
    /// Call it whenever such a subscriber may have started or stopped needing it.
    /// </summary>
    [PublicAPI]
    public void RefreshVelocityRaiseEvent(Entity<CFZPhysicsComponent?> ent)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return;

        var ev = new CFRefreshVelocityRaiseEvent();
        RaiseLocalEvent(ent.Owner, ref ev);

        if (ent.Comp.VelocityRaiseEvent == ev.Raise)
            return;

        ent.Comp.VelocityRaiseEvent = ev.Raise;
        DirtyField(ent, ent.Comp, nameof(CFZPhysicsComponent.VelocityRaiseEvent));
        WakeBody(ent);
    }

    private void SetZGravity(Entity<CFZPhysicsComponent?> ent, float newGravityMultiplier)
    {
        if (!Resolve(ent.Owner, ref ent.Comp))
            return;

        ent.Comp.GravityMultiplier = newGravityMultiplier;
        DirtyField(ent, ent.Comp, nameof(CFZPhysicsComponent.GravityMultiplier));
        WakeBody(ent);
    }

    /// <summary>
    /// Sets the vertical velocity for the entity. Positive values make the entity fly upward. Negative values make it fly downward.
    /// </summary>
    [PublicAPI]
    public void SetZVelocity(Entity<CFZPhysicsComponent?> ent, float newVelocity)
    {
        if (!Resolve(ent.Owner, ref ent.Comp))
            return;

        ent.Comp.Velocity = newVelocity;
        DirtyField(ent, ent.Comp, nameof(CFZPhysicsComponent.Velocity));
        WakeBody(ent);
    }

    /// <summary>
    /// Add the vertical velocity for the entity. Positive values make the entity fly upward. Negative values make it fly downward.
    /// </summary>
    [PublicAPI]
    public void AddZVelocity(Entity<CFZPhysicsComponent?> ent, float newVelocity)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return;

        ent.Comp.Velocity += newVelocity;
        DirtyField(ent, ent.Comp, nameof(CFZPhysicsComponent.Velocity));
        WakeBody(ent);
    }

    [PublicAPI]
    public bool TryMove(EntityUid ent, int offset, Entity<CFZMapComponent?>? map = null)
    {
        var xform = Transform(ent);

        // Nested entities (containers, buckled, vehicles) travel with their parent
        if (!IsLoose(xform))
            return false;

        map ??= xform.MapUid;

        if (map is null)
            return false;

        if (!TryMapOffset(map.Value, offset, out var targetMap))
            return false;

        if (!_mapQuery.TryComp(targetMap, out var targetMapComp))
            return false;

        var worldRot = _transform.GetWorldRotation(ent);

        var beforeEv = new CFZLevelBeforeMapMoveEvent(offset, targetMap.Comp.Depth);
        RaiseLocalEvent(ent, ref beforeEv);

        _transform.SetMapCoordinates(ent, new MapCoordinates(_transform.GetWorldPosition(ent), targetMapComp.MapId));
        _transform.SetWorldRotation(ent, worldRot);

        var ev = new CFZLevelMapMoveEvent(offset, targetMap.Comp.Depth);
        RaiseLocalEvent(ent, ref ev);

        return true;
    }

    [PublicAPI]
    public bool TryMoveUp(EntityUid ent) => TryMove(ent, 1);

    [PublicAPI]
    public bool TryMoveDown(EntityUid ent)
    {
        return TryMove(ent, -1);
    }

    private void UpdateDirtyMovement()
    {
        // Copied first: what the tile-entered event sets off may move a body, which would add to the set.
        _dirtyScratch.Clear();
        _dirtyScratch.AddRange(_dirtyMovementBodies);
        _dirtyMovementBodies.Clear();

        foreach (var uid in _dirtyScratch)
        {
            if (!Simulated(uid) || !ZPhysicsQuery.TryComp(uid, out var component))
                continue;

            var entity = (uid, component);
            RequestCacheMovement(entity);
            RefreshBody(entity);
        }

        _dirtyScratch.Clear();
    }
}

/// <summary>
/// Is called on an entity right before it moves between z-levels.
/// </summary>
/// <param name="offset">How many levels were crossed. If negative, it means there was a downward movement. If positive, it means an upward movement.</param>
[ByRefEvent]
public struct CFZLevelBeforeMapMoveEvent(int offset, int level)
{
    /// <summary>
    /// How many levels were crossed. If negative, it means there was a downward movement. If positive, it means an upward movement.
    /// </summary>
    public int Offset = offset;

    /// <summary>The level being moved to.</summary>
    public int CurrentZLevel = level;
}

/// <summary>
/// Is called on an entity when it moves between z-levels.
/// </summary>
/// <param name="offset">How many levels were crossed. If negative, it means there was a downward movement. If positive, it means an upward movement.</param>
[ByRefEvent]
public struct CFZLevelMapMoveEvent(int offset, int level)
{
    /// <summary>
    /// How many levels were crossed. If negative, it means there was a downward movement. If positive, it means an upward movement.
    /// </summary>
    public int Offset = offset;

    public int CurrentZLevel = level;
}

/// <summary>
/// CarpFinder: raised on a body with <see cref="CFZPhysicsComponent"/> when it comes over a new tile, or when the floor
/// under it may have changed (the tile was changed, it moved level, it was just spawned). Raised wherever vertical
/// physics runs, which is the server unless client simulation is on.
/// </summary>
[ByRefEvent]
public struct CFZTileEnteredEvent;

/// <summary>
/// Is triggered when an entity falls to the lower z-levels under the force of gravity
/// </summary>
[ByRefEvent]
public struct CFZLevelFallMapEvent;

/// <summary>
/// It is called on an entity when it lands on the floor with force.
/// </summary>
/// <param name="impactPower">The speed at the moment of impact. Always positive</param>
[ByRefEvent]
public struct CFZLevelHitEvent(float impactPower)
{
    /// <summary>
    /// The speed at the moment of impact. Always positive
    /// </summary>
    public float ImpactPower = impactPower;
}

/// <summary>
/// CarpFinder: raised on an entity that rises into a ceiling with force. Unlike <see cref="CFZLevelHitEvent"/> it is
/// not a fall, so nothing deals fall damage for it.
/// </summary>
/// <param name="impactPower">The speed at the moment of impact. Always positive</param>
[ByRefEvent]
public struct CFZLevelCeilingHitEvent(float impactPower)
{
    public float ImpactPower = impactPower;
}

/// <summary>
/// Is called every frame to calculate the current vertical velocity of the active zphysics entities.
/// </summary>
[ByRefEvent]
public struct CFGetZVelocityEvent(Entity<CFZPhysicsComponent> target, float frameTime) : IInventoryRelayEvent
{
    public SlotFlags TargetSlots => SlotFlags.All;

    public Entity<CFZPhysicsComponent> Target = target;

    public float FrameTime = frameTime;

    public float VelocityDelta = 0;
}

/// <summary>
/// Raised by <see cref="CFSharedZLevelsSystem.RefreshVelocityRaiseEvent"/>. Set <see cref="Raise"/> to true if this
/// entity currently needs <see cref="CFGetZVelocityEvent"/> every z-physics step.
/// </summary>
[ByRefEvent]
public struct CFRefreshVelocityRaiseEvent : IInventoryRelayEvent
{
    public SlotFlags TargetSlots => SlotFlags.All;

    public bool Raise;
}

/// <summary>
/// Called when UpdateGravityState is used to update the current strength of the active z-level gravity. Various systems can subscribe to this to disable gravity.
/// </summary>
public sealed class CFCheckGravityEvent : EntityEventArgs
{
    public float Gravity = 1f;
}
