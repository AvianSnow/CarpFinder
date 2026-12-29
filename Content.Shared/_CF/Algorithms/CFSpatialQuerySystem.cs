using System.Numerics;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.Climbing.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.CF.Algorithms;

/// <summary>
/// Which creatures stand in a circle, a cone, a line or a set of tiles. Only the physics trees around the place asked
/// about are read. The engine's <c>GetEntitiesInRange&lt;T&gt;</c> goes through every <c>T</c> on the server, on every map,
/// whenever there are fewer of them than the area has square tiles, and builds a new set each time.
/// <para>
/// A creature is where its centre is: not its body's edge, and not its flanking sensor. The answer fills the caller's list
/// (cleared first), in the order of entity ids, so the same fight gives the same order. Use <see cref="CFBufferPool{T}"/>
/// for the list where the loop over it can lead back to the same code.
/// </para>
/// </summary>
public sealed partial class CFSpatialQuerySystem : EntitySystem
{
    /// <summary>What an ordinary creature's body adds to a range measured to its edge.</summary>
    public const float BodyRadius = 0.35f;

    private const int CoverMask = (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable | CollisionGroup.MidImpassable);

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<BroadphaseComponent> _broadphases = default!;
    [Dependency] private EntityQuery<TransformComponent> _transforms = default!;
    [Dependency] private EntityQuery<ClimbableComponent> _climbables = default!;
    [Dependency] private EntityQuery<PlaceableSurfaceComponent> _surfaces = default!;

    private List<Entity<MapGridComponent>> _grids = new();
    private readonly HashSet<Vector2i> _tiles = new();

    #region Creatures

    /// <summary>
    /// Every creature with a <typeparamref name="T"/> whose centre is within <paramref name="radius"/> tiles, the dead and
    /// those inside a container included. <typeparamref name="T"/> is something only creatures have, such as
    /// <see cref="MobStateComponent"/>.
    /// </summary>
    public void GetEntitiesInRadius<T>(MapCoordinates center, float radius, List<Entity<T>> found) where T : IComponent
    {
        Gather(center, radius, found);
        var keep = 0;
        for (var i = 0; i < found.Count; i++)
        {
            if ((_transform.GetWorldPosition(found[i].Owner) - center.Position).LengthSquared() <= radius * radius)
                found[keep++] = found[i];
        }

        found.RemoveRange(keep, found.Count - keep);
    }

    /// <summary>Every creature with a <typeparamref name="T"/> whose centre is on one of these tiles of the grid.</summary>
    public void GetEntitiesInTiles<T>(Entity<MapGridComponent> grid, IReadOnlyCollection<Vector2i> tiles, List<Entity<T>> found)
        where T : IComponent
    {
        found.Clear();
        if (tiles.Count == 0)
            return;

        // The hash set is what area code already has. Its own enumerator costs nothing, the interface's is a new object.
        var set = tiles as HashSet<Vector2i>;
        if (set == null)
        {
            _tiles.Clear();
            _tiles.UnionWith(tiles);
            set = _tiles;
        }

        var min = new Vector2i(int.MaxValue, int.MaxValue);
        var max = new Vector2i(int.MinValue, int.MinValue);
        foreach (var tile in set)
        {
            min = Vector2i.ComponentMin(min, tile);
            max = Vector2i.ComponentMax(max, tile);
        }

        var size = grid.Comp.TileSize;
        var half = (Vector2) (max - min + Vector2i.One) * size / 2f;
        var center = _transform.ToMapCoordinates(new EntityCoordinates(grid, (Vector2) min * size + half));
        Gather(center, half.Length(), found);

        var keep = 0;
        for (var i = 0; i < found.Count; i++)
        {
            var uid = found[i].Owner;
            if (_transforms.GetComponent(uid).GridUid != grid.Owner)
                continue;

            var local = _maps.WorldToLocal(grid, grid.Comp, _transform.GetWorldPosition(uid));
            if (set.Contains(CFAreaGrid.ToTile(local, size)))
                found[keep++] = found[i];
        }

        found.RemoveRange(keep, found.Count - keep);
    }

    /// <summary>Every creature with a <typeparamref name="T"/> in a cone's tiles, as spells and breaths count them.</summary>
    public void GetEntitiesInCone<T>(MapCoordinates origin, MapCoordinates aim, int feet, List<Entity<T>> found) where T : IComponent
    {
        GetEntitiesInShape(CFAreaShape.Cone, origin, aim, feet, found);
    }

    /// <summary>Every creature with a <typeparamref name="T"/> in the tiles of a 5-foot-wide line.</summary>
    public void GetEntitiesInLine<T>(MapCoordinates origin, MapCoordinates aim, int feet, List<Entity<T>> found) where T : IComponent
    {
        GetEntitiesInShape(CFAreaShape.Line, origin, aim, feet, found);
    }

    /// <summary>
    /// Every creature with a <typeparamref name="T"/> in the tiles of a shape, on the grid it starts on. None when it
    /// starts over no grid. Walls do not count here: ask <see cref="CFSightLineSystem"/> about each.
    /// </summary>
    public void GetEntitiesInShape<T>(
        CFAreaShape shape,
        MapCoordinates origin,
        MapCoordinates aim,
        int feet,
        List<Entity<T>> found,
        bool includeCenter = false)
        where T : IComponent
    {
        found.Clear();
        if (origin.MapId != aim.MapId || !_maps.TryFindGridAt(origin, out var grid, out var comp))
            return;

        CFAreaGrid.Collect(
            _tiles,
            shape,
            feet,
            _maps.WorldToLocal(grid, comp, origin.Position),
            _maps.WorldToLocal(grid, comp, aim.Position),
            comp.TileSize,
            includeCenter);
        GetEntitiesInTiles((grid, comp), _tiles, found);
    }

    /// <summary>Everything that could be inside, by its place in the trees. The caller checks each centre.</summary>
    private void Gather<T>(MapCoordinates center, float radius, List<Entity<T>> found) where T : IComponent
    {
        found.Clear();
        if (center.MapId == MapId.Nullspace || !_maps.TryGetMap(center.MapId, out var map))
            return;

        var query = GetEntityQuery<T>();
        var box = Box2.CenteredAround(center.Position, new Vector2(radius * 2f, radius * 2f));
        Search(map.Value, box, query, found);

        _grids.Clear();
        _maps.FindGridsIntersecting(center.MapId, box, ref _grids, approx: true, includeMap: false);
        foreach (var grid in _grids)
        {
            Search(grid, box, query, found);
        }

        var contained = AllEntityQuery<CFContainedCreatureComponent, TransformComponent>();
        while (contained.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == center.MapId && query.TryGetComponent(uid, out var comp))
                found.Add((uid, comp));
        }

        // A creature is in the trees once for each of its fixtures.
        found.Sort(ById<T>.Order);
        var keep = 0;
        for (var i = 0; i < found.Count; i++)
        {
            if (keep == 0 || found[keep - 1].Owner != found[i].Owner)
                found[keep++] = found[i];
        }

        found.RemoveRange(keep, found.Count - keep);
    }

    private void Search<T>(EntityUid holder, Box2 box, EntityQuery<T> query, List<Entity<T>> found) where T : IComponent
    {
        if (!_broadphases.TryGetComponent(holder, out var broadphase))
            return;

        var local = _transform.GetInvWorldMatrix(holder).TransformBox(box);
        var state = (query, found);
        broadphase.DynamicTree.QueryAabb(ref state, ById<T>.Body, local, true);
        broadphase.StaticTree.QueryAabb(ref state, ById<T>.Body, local, true);
        broadphase.SundriesTree.QueryAabb(ref state, ById<T>.Loose, local, true);
        broadphase.StaticSundriesTree.QueryAabb(ref state, ById<T>.Loose, local, true);
    }

    /// <summary>The delegates, made once for each component.</summary>
    private static class ById<T> where T : IComponent
    {
        public static readonly Comparison<Entity<T>> Order = static (a, b) => a.Owner.CompareTo(b.Owner);

        public static readonly DynamicTree<FixtureProxy>.QueryCallbackDelegate<(EntityQuery<T> Query, List<Entity<T>> Found)> Body =
            static (ref (EntityQuery<T> Query, List<Entity<T>> Found) state, in FixtureProxy proxy) =>
            {
                if (state.Query.TryGetComponent(proxy.Entity, out var comp))
                    state.Found.Add((proxy.Entity, comp));
                return true;
            };

        public static readonly DynamicTree<EntityUid>.QueryCallbackDelegate<(EntityQuery<T> Query, List<Entity<T>> Found)> Loose =
            static (ref (EntityQuery<T> Query, List<Entity<T>> Found) state, in EntityUid uid) =>
            {
                if (state.Query.TryGetComponent(uid, out var comp))
                    state.Found.Add((uid, comp));
                return true;
            };
    }

    [SubscribeLocalEvent]
    private void OnInserted(Entity<MobStateComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        EnsureComp<CFContainedCreatureComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<MobStateComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        RemComp<CFContainedCreatureComponent>(ent);
    }

    #endregion

    #region Cover

    /// <summary>
    /// What a creature could take cover behind where it stands: the solid things on the eight tiles around its own. A
    /// table is one, a creature is not. Whether it covers from anyone is for <see cref="CFSightLineSystem"/> to say.
    /// </summary>
    public void GetAdjacentCoverSources(EntityUid uid, List<EntityUid> found)
    {
        found.Clear();
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var here = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var anchored = _maps.GetAnchoredEntities(gridUid, grid, here + new Vector2i(x, y));
                while (anchored.MoveNext(out var other))
                {
                    if (TryComp(other, out PhysicsComponent? body) && body is { CanCollide: true, Hard: true }
                        && ((body.CollisionLayer & CoverMask) != 0 || IsTable(other.Value)))
                        found.Add(other.Value);
                }
            }
        }
    }

    /// <summary>A table protects the lower body: standard cover, and a shot still goes over it.</summary>
    public bool IsTable(EntityUid uid)
    {
        return _climbables.HasComponent(uid) && _surfaces.HasComponent(uid);
    }

    #endregion
}
