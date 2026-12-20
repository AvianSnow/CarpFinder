/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from CrystallEdge z-level grid-network code in Monolith's eris-pzn2 branch.
 */

using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// When anchored, links its parent grid to a grid at the same world position on the
/// adjacent z-level above, if a non-empty tile exists there.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFZGridConnectorComponent : Component
{
    /// <summary>Also link to the adjacent z-level below.</summary>
    [DataField, AutoNetworkedField]
    public bool AnchorBelow;

    /// <summary>Deck above, retained only across adjacent transit gaps.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid LinkedGridAbove = EntityUid.Invalid;

    /// <summary>Deck below, retained only across adjacent transit gaps.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid LinkedGridBelow = EntityUid.Invalid;
}
