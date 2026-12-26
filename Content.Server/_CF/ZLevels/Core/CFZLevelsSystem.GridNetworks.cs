/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using System.Linq;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using JetBrains.Annotations;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.ZLevels.Core;

public sealed partial class CFZLevelsSystem
{
    /// <summary>Creates a runtime manager for a connected set of map grids.</summary>
    [PublicAPI]
    public Entity<CFZGridNetworkComponent> CreateGridNetwork()
    {
        var uid = Spawn();
        var network = EnsureComp<CFZGridNetworkComponent>(uid);
        network.NetworkId = Guid.NewGuid().ToString("N");
        // Like the map network, this manager lives in nullspace. Players in the game are sent it.
        _sending.ShareNetwork(uid);
        Dirty(uid, network);
        return (uid, network);
    }

    /// <summary>Adds a map grid to a runtime z-grid network.</summary>
    [PublicAPI]
    public bool TryAddGridToNetwork(Entity<CFZGridNetworkComponent> network, EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(network.Owner) ||
            !_mapGridQuery.HasComp(grid) || TryGetGridNetwork(grid, out _))
            return false;

        network.Comp.Grids.Add(grid);
        var member = EnsureComp<CFZGridComponent>(grid);
        member.NetworkId = network.Comp.NetworkId;
        member.Network = network.Owner;
        Dirty(grid, member);
        Dirty(network);

        var added = new CFZGridAddedToNetworkEvent(network);
        RaiseLocalEvent(grid, ref added);
        RaiseLocalEvent(network, new CFZGridNetworkUpdatedEvent());
        return true;
    }

    /// <summary>Removes a grid from its runtime z-grid network.</summary>
    [PublicAPI]
    public bool TryRemoveGridFromNetwork(EntityUid grid)
    {
        if (!TryGetGridNetwork(grid, out var network))
            return false;

        RemComp<CFZGridComponent>(grid);
        return true;
    }

    // Direct grid deletion also stops the component. Drop its UID while the manager is still reachable.
    [SubscribeLocalEvent]
    private void OnGridMemberShutdown(Entity<CFZGridComponent> grid, ref ComponentShutdown args)
    {
        if (!TryComp(grid.Comp.Network, out CFZGridNetworkComponent? manager) ||
            !manager.Grids.Remove(grid.Owner))
            return;

        Entity<CFZGridNetworkComponent> network = (grid.Comp.Network, manager);
        var removed = new CFZGridRemovedFromNetworkEvent(network);
        RaiseLocalEvent(grid.Owner, ref removed);

        if (TerminatingOrDeleted(network.Owner))
            return;

        Dirty(network);
        if (manager.Grids.Count == 0)
            QueueDel(network.Owner);
        else
            RaiseLocalEvent(network.Owner, new CFZGridNetworkUpdatedEvent());
    }

    /// <summary>Removes all members and deletes a runtime z-grid network.</summary>
    [PublicAPI]
    public void DeleteGridNetwork(Entity<CFZGridNetworkComponent> network)
    {
        foreach (var grid in network.Comp.Grids.ToArray())
        {
            TryRemoveGridFromNetwork(grid);
        }

        if (!TerminatingOrDeleted(network.Owner))
            QueueDel(network.Owner);
    }

    [SubscribeLocalEvent]
    private void OnGridNetworkShutdown(Entity<CFZGridNetworkComponent> network, ref ComponentShutdown args)
    {
        var members = network.Comp.Grids.ToArray();
        network.Comp.Grids.Clear();
        foreach (var grid in members)
        {
            if (TryComp(grid, out CFZGridComponent? member) && member.Network == network.Owner)
            {
                var removed = new CFZGridRemovedFromNetworkEvent(network);
                RaiseLocalEvent(grid, ref removed);
                RemComp<CFZGridComponent>(grid);
            }
        }
    }
}
