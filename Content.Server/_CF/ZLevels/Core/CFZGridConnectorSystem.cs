/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.ZLevels.Core;

/// <summary>Rebuilds connected grid membership from anchored connectors across adjacent z-levels.</summary>
public sealed partial class CFZGridConnectorSystem : EntitySystem
{
    [Dependency] private CFZLevelsSystem _levels = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<CFZMapComponent> _zMapQuery = default!;
    [Dependency] private EntityQuery<CFZTransitMapComponent> _transitQuery = default!;

    private bool _dirty;
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _adjacent = new();
    private readonly List<HashSet<EntityUid>> _components = new();
    private readonly HashSet<EntityUid> _visited = new();
    private readonly Queue<EntityUid> _pending = new();
    private readonly Dictionary<EntityUid, EntityUid> _targets = new();
    private readonly HashSet<EntityUid> _claimedNetworks = new();
    private readonly Dictionary<EntityUid, int> _overlap = new();
    private readonly List<EntityUid> _remove = new();

    [SubscribeLocalEvent]
    private void OnConnectorStartup(Entity<CFZGridConnectorComponent> ent, ref ComponentStartup args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnConnectorShutdown(Entity<CFZGridConnectorComponent> ent, ref ComponentShutdown args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnConnectorAnchorChanged(Entity<CFZGridConnectorComponent> ent, ref AnchorStateChangedEvent args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnConnectorParentChanged(Entity<CFZGridConnectorComponent> ent, ref EntParentChangedMessage args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnConnectorMapChanged(Entity<CFZGridConnectorComponent> ent, ref MapUidChangedEvent args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnGridTerminating(Entity<CFZGridComponent> ent, ref EntityTerminatingEvent args) => MarkDirty();

    // CFZLevelsSystem clears memberships on shutdown. Rebuild once the manager is removed.
    [SubscribeLocalEvent]
    private void OnNetworkRemoved(Entity<CFZGridNetworkComponent> ent, ref ComponentRemove args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnGridSplit(ref GridSplitEvent args) => MarkDirty();

    [SubscribeLocalEvent]
    private void OnMapNetworkUpdated(CFZLevelMapNetworkUpdatedEvent args) => MarkDirty();

    public void MarkDirty()
    {
        _dirty = true;
    }

    public override void Update(float frameTime)
    {
        if (!_dirty)
            return;

        _dirty = false;
        Recalculate();
    }

    private void Recalculate()
    {
        BuildComponents();
        _claimedNetworks.Clear();
        _targets.Clear();

        // A split gives the old identity to the largest surviving piece first.
        _components.Sort((a, b) => b.Count != a.Count
            ? b.Count.CompareTo(a.Count)
            : LowestId(a).CompareTo(LowestId(b)));

        foreach (var component in _components)
        {
            var target = FindSurvivor(component);
            if (!target.IsValid())
                target = _levels.CreateGridNetwork().Owner;

            _claimedNetworks.Add(target);
            foreach (var grid in component)
            {
                _targets[grid] = target;
            }
        }

        _remove.Clear();
        var networks = AllEntityQuery<CFZGridNetworkComponent>();
        while (networks.MoveNext(out var networkUid, out var network))
        {
            foreach (var grid in network.Grids)
            {
                if (!_targets.TryGetValue(grid, out var target) || target != networkUid)
                    _remove.Add(grid);
            }
        }

        foreach (var grid in _remove)
        {
            _levels.TryRemoveGridFromNetwork(grid);
        }

        foreach (var (grid, target) in _targets)
        {
            if (TryComp(target, out CFZGridNetworkComponent? network) && !network.Grids.Contains(grid))
                _levels.TryAddGridToNetwork((target, network), grid);
        }

        _components.Clear();
    }

    private static int LowestId(HashSet<EntityUid> grids)
    {
        var min = int.MaxValue;
        foreach (var grid in grids)
            min = Math.Min(min, grid.Id);
        return min;
    }

    private EntityUid FindSurvivor(HashSet<EntityUid> component)
    {
        _overlap.Clear();
        var best = EntityUid.Invalid;
        var bestOverlap = 0;
        foreach (var grid in component)
        {
            if (!_levels.TryGetGridNetwork(grid, out var network) || _claimedNetworks.Contains(network.Owner))
                continue;

            var uid = network.Owner;
            var count = _overlap[uid] = _overlap.GetValueOrDefault(uid) + 1;
            if (count > bestOverlap || count == bestOverlap && uid.Id < best.Id)
            {
                best = uid;
                bestOverlap = count;
            }
        }

        return best;
    }

    private void BuildComponents()
    {
        _adjacent.Clear();
        var connectors = AllEntityQuery<CFZGridConnectorComponent, TransformComponent>();
        while (connectors.MoveNext(out var connector, out var component, out var xform))
        {
            var above = EntityUid.Invalid;
            var below = EntityUid.Invalid;
            if (xform.Anchored && xform.GridUid is { } grid && xform.MapUid is { } map &&
                !TerminatingOrDeleted(grid) && grid != map)
            {
                var position = _transform.GetWorldPosition(connector);
                above = Link(grid, map, position, 1, component.LinkedGridAbove);
                if (component.AnchorBelow)
                    below = Link(grid, map, position, -1, component.LinkedGridBelow);
            }

            if (component.LinkedGridAbove == above && component.LinkedGridBelow == below)
                continue;

            component.LinkedGridAbove = above;
            component.LinkedGridBelow = below;
            Dirty(connector, component);
        }

        _visited.Clear();
        foreach (var start in _adjacent.Keys)
        {
            if (!_visited.Add(start))
                continue;

            var component = new HashSet<EntityUid>();
            _pending.Clear();
            _pending.Enqueue(start);
            while (_pending.TryDequeue(out var current))
            {
                component.Add(current);
                foreach (var neighbor in _adjacent[current])
                {
                    if (_visited.Add(neighbor))
                        _pending.Enqueue(neighbor);
                }
            }

            _components.Add(component);
        }
    }

    private void AddEdge(EntityUid first, EntityUid second)
    {
        if (!_adjacent.TryGetValue(first, out var firstEdges))
            _adjacent[first] = firstEdges = new HashSet<EntityUid>();
        if (!_adjacent.TryGetValue(second, out var secondEdges))
            _adjacent[second] = secondEdges = new HashSet<EntityUid>();

        firstEdges.Add(second);
        secondEdges.Add(first);
    }

    private EntityUid Link(EntityUid grid, EntityUid map, System.Numerics.Vector2 position, int step, EntityUid cached)
    {
        EntityUid other;
        MapGridComponent? otherGrid;
        if (_transitQuery.TryComp(map, out var transit))
        {
            // A passing island must never become part of the ship. Only keep an existing link
            // when its decks are still in neighbouring gaps on the same live map stack.
            if (!cached.IsValid() || TerminatingOrDeleted(cached) ||
                Transform(cached).MapUid is not { } adjacent || !_transitQuery.TryComp(adjacent, out var next) ||
                (step > 0 ? transit.UpperMap != next.LowerMap : transit.LowerMap != next.UpperMap) ||
                !_levels.TryGetZLevelOffset(transit.LowerMap, next.LowerMap, out var offset) || offset != step ||
                !_levels.TryGetZLevelOffset(transit.UpperMap, next.UpperMap, out offset) || offset != step ||
                !TryComp(cached, out otherGrid))
                return EntityUid.Invalid;

            other = cached;
        }
        else
        {
            if (!_zMapQuery.TryComp(map, out var zMap) ||
                !_levels.TryMapOffset((map, zMap), step, out var neighbor) ||
                !_map.TryFindGridAt(neighbor.Owner, position, out other, out otherGrid))
                return EntityUid.Invalid;
        }

        if (grid == other || TerminatingOrDeleted(other) ||
            !_map.TryGetTileRef(other, otherGrid, position, out var tile) || tile.Tile.IsEmpty)
            return EntityUid.Invalid;

        AddEdge(grid, other);
        return other;
    }
}
