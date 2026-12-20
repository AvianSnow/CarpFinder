/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// Runtime marker for a grid participating in a physical z-grid network.
/// Membership is reconstructed from active connectors and is not saved with maps.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class CFZGridComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public string NetworkId = string.Empty;

    /// <summary>Runtime reference to the manager entity for this grid network.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Network = EntityUid.Invalid;

    /// <summary>Offset in the anchor grid's frame, measured without snapping.</summary>
    [ViewVariables]
    public Vector2 NetworkOffset = Vector2.Zero;

    /// <summary>Rotation relative to the network anchor grid.</summary>
    [ViewVariables]
    public Angle NetworkRotation = Angle.Zero;
}
