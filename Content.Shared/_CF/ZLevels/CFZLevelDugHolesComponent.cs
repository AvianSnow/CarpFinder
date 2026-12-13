using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels;

/// <summary>
/// On a planet's map: the tiles a site dug through its ground on purpose, the holes over its basement stairs and
/// ladders, in the map grid's tile indices. On a map with a biome only these empty tiles are a way down; any other empty
/// tile, such as one the biome emptied as it let a chunk go, holds a body up as ground would
/// (<c>CFSharedZLevelsSystem.ComputeGroundHeightInternal</c>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFZLevelDugHolesComponent : Component
{
    [DataField, AutoNetworkedField]
    public HashSet<Vector2i> Holes = new();
}
