// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using System.Diagnostics.CodeAnalysis;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Chasm;
using JetBrains.Annotations;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem
{
    /// <summary>
    /// Checks whether the map is in the zLevels network. If so, returns true and the current depth + Entity of the current zLevels network.
    /// </summary>
    [PublicAPI]
    public bool TryGetMapNetwork(EntityUid mapUid, out Entity<CFZMapNetworkComponent> zLevel)
    {
        zLevel = default;
        if (!_zMapQuery.TryComp(mapUid, out var zMap))
            return false;

        var networkUid = zMap.NetworkUid;
        // A loaded station map can already have its depth before the stack is assembled.
        if (!networkUid.IsValid())
            return false;

        if (TerminatingOrDeleted(networkUid))
        {
            Log.Warning($"Trying access to terminated z-network, map: {mapUid}, outdated network uid: {networkUid}");
            return false;
        }

        if (!_zNetworkQuery.TryComp(networkUid, out var zNetworkComponent))
        {
            Log.Warning($"Trying access to z-network without component??? WHY?! map: {mapUid}, network uid: {networkUid}");
            return false;
        }

        zLevel = (networkUid, zNetworkComponent);
        return true;
    }

    [PublicAPI]
    public bool TryMapOffset(Entity<CFZMapComponent?> entity, int offset, out Entity<CFZMapComponent> output)
    {
        return TryMapOffset(entity, offset, out output, out _);
    }

    [PublicAPI]
    public bool TryMapOffset(Entity<CFZMapComponent?> entity, int offset, out Entity<CFZMapComponent> output, [NotNullWhen(true)] out MapComponent? mapComponent)
    {
        output = default;
        mapComponent = null;

        if (MapOffset(entity, offset) is not { } result)
            return false;

        if (!TryComp(result, out mapComponent))
            return false;

        output = result;
        return true;
    }

    [PublicAPI]
    public bool TryMapUp(Entity<CFZMapComponent?> inputMapUid, out Entity<CFZMapComponent> aboveMapUid) =>
        TryMapOffset(inputMapUid, 1, out aboveMapUid);

    [PublicAPI]
    public bool TryMapDown(Entity<CFZMapComponent?> inputMapUid, out Entity<CFZMapComponent> belowMapUid) =>
        TryMapOffset(inputMapUid, -1, out belowMapUid);

    /// <summary>
    /// Returns how many z-levels apart two maps in the same z-network are (positive if <paramref name="mapB"/>
    /// is above <paramref name="mapA"/>, negative if below). O(1) via <see cref="CFZMapComponent.Depth"/>,
    /// unlike walking <see cref="TryMapOffset"/> level by level.
    /// </summary>
    [PublicAPI]
    public bool TryGetZLevelOffset(Entity<CFZMapComponent?> mapA, Entity<CFZMapComponent?> mapB, out int offset)
    {
        offset = 0;

        if (mapA.Owner == mapB.Owner)
            return true;

        if (!Resolve(mapA, ref mapA.Comp, false) || !Resolve(mapB, ref mapB.Comp, false))
            return false;

        // Two unassigned maps both have UID zero. Also reject stale references during removal
        // and replication until the manager and both maps agree on membership.
        var uid = mapA.Comp.NetworkUid;
        if (!uid.IsValid() || uid != mapB.Comp.NetworkUid || TerminatingOrDeleted(uid) ||
            !_zNetworkQuery.TryComp(uid, out var network) ||
            !network.ZLevels.TryGetValue(mapA.Comp.Depth, out var first) || first != mapA.Owner ||
            !network.ZLevels.TryGetValue(mapB.Comp.Depth, out var second) || second != mapB.Owner)
            return false;

        offset = mapB.Comp.Depth - mapA.Comp.Depth;
        return true;
    }

    /// <summary>
    /// CarpFinder: the lowest and highest depth that hold a map. False for a network with no maps.
    /// </summary>
    [PublicAPI]
    public bool TryGetLevelBounds(Entity<CFZMapNetworkComponent?> network, out int min, out int max)
    {
        min = 0;
        max = 0;

        if (!Resolve(network, ref network.Comp, false) || network.Comp.ZLevels.Count == 0)
            return false;

        min = int.MaxValue;
        max = int.MinValue;
        foreach (var depth in network.Comp.ZLevels.Keys)
        {
            min = Math.Min(min, depth);
            max = Math.Max(max, depth);
        }

        return true;
    }

    /// <summary>
    /// Returns every map above the specified map, the closest first, up to the first depth with no map.
    /// </summary>
    [PublicAPI]
    public List<EntityUid> GetAllMapsAbove(Entity<CFZMapComponent> entity)
    {
        var result = new List<EntityUid>();
        GetAllMapsAbove(entity, result);
        return result;
    }

    /// <inheritdoc cref="GetAllMapsAbove(Entity{CFZMapComponent})"/>
    [PublicAPI]
    public void GetAllMapsAbove(Entity<CFZMapComponent> entity, List<EntityUid> result)
    {
        result.Clear();
        CollectMaps(entity, 1, result);
    }

    /// <summary>
    /// Returns every map below the specified map, the closest first, down to the first depth with no map.
    /// </summary>
    [PublicAPI]
    public List<EntityUid> GetAllMapsBelow(Entity<CFZMapComponent> entity)
    {
        var result = new List<EntityUid>();
        CollectMaps(entity, -1, result);
        return result;
    }

    private void CollectMaps(Entity<CFZMapComponent> entity, int step, List<EntityUid> result)
    {
        if (!_zNetworkQuery.TryComp(entity.Comp.NetworkUid, out var network))
            return;

        for (var depth = entity.Comp.Depth + step; network.ZLevels.TryGetValue(depth, out var map); depth += step)
        {
            if (_zMapQuery.HasComp(map))
                result.Add(map);
        }
    }

    private Entity<CFZMapComponent>? MapOffset(Entity<CFZMapComponent?> entity, int offset)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return null;

        if (!_zNetworkQuery.TryComp(entity.Comp.NetworkUid, out var network))
            return null;

        if (!network.ZLevels.TryGetValue(entity.Comp.Depth + offset, out var targetId))
            return null;

        return _zMapQuery.TryComp(targetId, out var comp)
            ? (targetId, comp)
            : null;
    }
}
