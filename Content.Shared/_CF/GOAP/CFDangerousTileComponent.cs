using Robust.Shared.GameStates;

namespace Content.Shared.CF.GOAP;

/// <summary>
/// A square an advanced NPC must not step on, such as lava or a chasm. It steers away from these and paths
/// around them. Simple mobs on stock AI ignore this.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFDangerousTileComponent : Component
{
    /// <summary>
    /// A danger that comes and goes, such as fire. A creature too dim to fear it (Intelligence -4 or less) walks straight
    /// through. Lava, chasms and the void never are.
    /// </summary>
    [DataField]
    public bool Temporary;
}
