namespace Content.Server.CF.ZLevels.Roof;

/// <summary>
/// Tiles of this grid whose floor lets daylight through to the levels below, though the tile itself is not
/// transparent: the floor a tree's crown of leaves stands on. They still keep the rain off. Without it every tree
/// cast a roof on the ground under it, and a roof is sent to clients whole on every change: on a planet's ground that
/// was the largest thing sent (see "Game states have a size limit" in ss14rules.md).
/// </summary>
[RegisterComponent]
public sealed partial class CFZLevelLightThroughComponent : Component
{
    [DataField]
    public HashSet<Vector2i> Tiles = new();
}
