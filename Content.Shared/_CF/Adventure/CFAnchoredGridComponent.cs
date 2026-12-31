using Robust.Shared.GameStates;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// A grid that is part of the world and never moves: an island, a castle level, a sky ruin. Its body is static,
/// so an airship that rams it stops against it instead of shoving it away. Airships never have this.
/// The client is told of it, so it gives no island a ship's hull. A landed airship is static as well, so that would not do.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAnchoredGridComponent : Component
{
    /// <summary>
    /// Grids that split off this one, such as the islands of a cave stock's dungeon job cut loose as it finished. They
    /// belong to it: <c>CFAnchoredGridSystem.DeleteWithPieces</c> deletes them with it. Only the server knows them.
    /// </summary>
    [ViewVariables]
    public readonly List<EntityUid> Pieces = new();
}
