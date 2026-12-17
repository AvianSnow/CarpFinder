namespace Content.Shared.CF.Gathering;

/// <summary>
/// On a grid whose floor someone has begun to break with a tool: the swings each tile has taken so far
/// (<see cref="CFFloorWorkSystem"/>). A tile that changes for any reason starts over. The server's, and runtime state
/// only: it is not saved with a map.
/// </summary>
[RegisterComponent]
public sealed partial class CFFloorWorkComponent : Component
{
    /// <summary>Swings taken so far, by tile. A tile is taken out when it breaks or changes.</summary>
    [ViewVariables]
    public Dictionary<Vector2i, int> Progress = new();
}
