namespace Content.Shared.CF.Gathering;

/// <summary>
/// On a grid whose floor someone has begun to break with a tool: the swings each tile has taken so far
/// (<see cref="CFFloorWorkSystem"/>). A tile that changes for any reason starts over. Server only.
/// </summary>
[RegisterComponent]
public sealed partial class CFFloorWorkComponent : Component
{
    [DataField]
    public Dictionary<Vector2i, int> Progress = new();
}
