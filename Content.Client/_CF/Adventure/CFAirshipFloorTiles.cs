using Robust.Shared.Maths;

namespace Content.Client.CF.Adventure;

/// <summary>
/// The cells an airship's floor reaches as it is drawn, and its tiles' edge pieces, worked out by the engine's own rule
/// (<c>Clyde.GridRendering</c>): a tile with edge sprites draws one on each neighbour of another kind and a lower
/// priority, empty tiles included, so wood keeps its border round the ship. Kept apart from the overlay so it can be
/// tested: a headless client never draws.
/// </summary>
public static class CFAirshipFloorTiles
{
    /// <summary>What the edge rule needs of a tile kind.</summary>
    public readonly record struct TileEdgeInfo(int Priority, bool HasEdges);

    /// <summary>An edge piece: the sprite of <see cref="TileType"/> for <see cref="Direction"/>, drawn on <see cref="Cell"/>.</summary>
    public readonly record struct EdgePiece(Vector2i Cell, int TileType, Direction Direction);

    /// <summary>Fills <paramref name="cells"/> with every floor tile and every empty tile beside one.</summary>
    public static void Cells(IEnumerable<Vector2i> floor, Func<Vector2i, int> typeAt, HashSet<Vector2i> cells)
    {
        cells.Clear();
        foreach (var tile in floor)
        {
            cells.Add(tile);
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var near = tile + new Vector2i(x, y);
                    if (typeAt(near) == 0)
                        cells.Add(near);
                }
            }
        }
    }

    /// <summary>
    /// Fills <paramref name="pieces"/> with the edge pieces drawn on <paramref name="cells"/>. <paramref name="info"/>
    /// gives null for a tile kind with no definition, which the engine skips.
    /// </summary>
    public static void Edges(
        HashSet<Vector2i> cells,
        Func<Vector2i, int> typeAt,
        Func<int, TileEdgeInfo?> info,
        List<EdgePiece> pieces)
    {
        pieces.Clear();
        foreach (var cell in cells)
        {
            var type = typeAt(cell);
            if (info(type) is not { } own)
                continue;

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;

                    var neighbourType = typeAt(cell + new Vector2i(x, y));
                    if (neighbourType == type || info(neighbourType) is not { HasEdges: true } neighbour)
                        continue;

                    if (neighbour.Priority <= own.Priority)
                        continue;

                    pieces.Add(new EdgePiece(cell, neighbourType, new Vector2i(x, y).AsDirection().GetOpposite()));
                }
            }
        }
    }

    /// <summary>
    /// How far an edge piece's image is turned as it is drawn. Every edge image is drawn facing south (south-east for a
    /// corner), and the engine turns it into place as it loads the tile atlas (<c>ClydeTileDefinitionManager</c>);
    /// counterclockwise, as the world is seen.
    /// </summary>
    public static Angle EdgeRotation(Direction direction)
    {
        return direction switch
        {
            Direction.East or Direction.NorthEast => new Angle(MathF.PI / 2f),
            Direction.North or Direction.NorthWest => new Angle(MathF.PI),
            Direction.West or Direction.SouthWest => new Angle(MathF.PI * 1.5f),
            _ => Angle.Zero,
        };
    }
}
