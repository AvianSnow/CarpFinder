// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// Allows entity to see through Z-levels
/// </summary>
[UnsavedComponent]
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
[Access(typeof(CFSharedZLevelsSystem))]
public sealed partial class CFZLevelViewerComponent : Component
{
    // CarpFinder: the eyes keyed by how many levels away they are (-1 is the level below), and the map they were made
    // for. The server checks them against where the viewer stands and mends them, so a missed event cannot leave a
    // player who climbed a level with no eye on the level under them.
    public Dictionary<int, EntityUid> Eyes = new();

    public EntityUid? EyesMap;

    /// <summary>CarpFinder: set when the viewer's map changes; the eyes are mended on the next tick.</summary>
    public bool EyesDirty = true;
    // CarpFinder end

    /// <summary>
    /// We can look at 1 z-level up.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool LookUp;

    #region Actions

    [DataField]
    public EntProtoId ActionId = "CFActionToggleLookUp";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    #endregion
}
