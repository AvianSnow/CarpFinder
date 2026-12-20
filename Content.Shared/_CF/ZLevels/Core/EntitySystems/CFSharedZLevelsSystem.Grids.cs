/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using Content.Shared.CF.ZLevels.Core.Components;
using JetBrains.Annotations;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem
{
    [Dependency] private EntityQuery<CFZGridComponent> _zGridQuery = default!;
    [Dependency] private EntityQuery<CFZGridNetworkComponent> _zGridNetworkQuery = default!;

    /// <summary>Returns the runtime network that currently contains a grid.</summary>
    [PublicAPI]
    public bool TryGetGridNetwork(EntityUid grid, out Entity<CFZGridNetworkComponent> network)
    {
        network = default;
        if (!_zGridQuery.TryComp(grid, out var member) || !member.Network.IsValid() ||
            !_zGridNetworkQuery.TryComp(member.Network, out var component) || !component.Grids.Contains(grid))
        {
            return false;
        }

        network = (member.Network, component);
        return true;
    }
}

/// <summary>Raised on a z-grid network after its membership changes.</summary>
public sealed class CFZGridNetworkUpdatedEvent : EntityEventArgs;

/// <summary>Raised on a grid after it joins a z-grid network.</summary>
[ByRefEvent]
public readonly struct CFZGridAddedToNetworkEvent(Entity<CFZGridNetworkComponent> network)
{
    public readonly Entity<CFZGridNetworkComponent> Network = network;
}

/// <summary>Raised on a grid after it leaves a z-grid network.</summary>
[ByRefEvent]
public readonly struct CFZGridRemovedFromNetworkEvent(Entity<CFZGridNetworkComponent> network)
{
    public readonly Entity<CFZGridNetworkComponent> Network = network;
}
