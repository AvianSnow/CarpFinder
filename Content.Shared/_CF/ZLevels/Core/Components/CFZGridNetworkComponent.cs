/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// Runtime manager for grids physically linked across adjacent z-levels.
/// The connector system reconstructs this membership; it is not persisted.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class CFZGridNetworkComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public string NetworkId = string.Empty;

    [ViewVariables, AutoNetworkedField]
    public readonly HashSet<EntityUid> Grids = new();

    /// <summary>The authoritative grid against which member poses are stored.</summary>
    [ViewVariables]
    public EntityUid AnchorGrid = EntityUid.Invalid;

    /// <summary>Whether a static grid anchors this network in place.</summary>
    [ViewVariables]
    public bool HasStaticAnchor;
}
