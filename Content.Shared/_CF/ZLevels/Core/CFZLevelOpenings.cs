// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: only the tile test is kept. CrystallEdge's chunked opening cache around it had no user here.

using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.ZLevels.Core;

/// <summary>
/// Whether a tile lets you see or fall through to the level below: an empty tile, or a transparent one.
/// </summary>
public static class CFZLevelOpenings
{
    public static bool IsOpeningTile(Tile tile, ITileDefinitionManager tileDefinition)
    {
        if (tile.IsEmpty)
            return true;

        return ((ContentTileDefinition) tileDefinition[tile.TypeId]).Transparent;
    }

    /// <summary>A tile outside the grid's chunks is open.</summary>
    public static bool IsOpeningTile(
        Entity<MapGridComponent> grid,
        Vector2i tile,
        SharedMapSystem map,
        ITileDefinitionManager tileDefinition)
    {
        if (!map.TryGetTileRef(grid.Owner, grid.Comp, tile, out var tileRef))
            return true;

        return IsOpeningTile(tileRef.Tile, tileDefinition);
    }
}
