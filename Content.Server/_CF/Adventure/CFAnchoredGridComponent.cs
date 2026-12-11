namespace Content.Server.CF.Adventure;

/// <summary>
/// A grid that is part of the world and never moves: an island, a castle level, a sky ruin. Its body is static,
/// so an airship that rams it stops against it instead of shoving it away. Airships never have this.
/// </summary>
[RegisterComponent]
public sealed partial class CFAnchoredGridComponent : Component;
