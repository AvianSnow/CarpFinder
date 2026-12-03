namespace Content.Shared.CF.Adventure.Generation;

/// <summary>Which of CP14's three dirt cliff pieces goes on a tile.</summary>
public enum CFCliffPiece : byte
{
    /// <summary>A straight face. Unturned, the high ground is to its north.</summary>
    Straight,

    /// <summary>An outer corner. Unturned, the high ground touches it only at its north-west corner.</summary>
    OuterCorner,

    /// <summary>An inner corner. Unturned, the high ground is to its south and east.</summary>
    InnerCorner,
}

/// <summary>
/// One cliff piece: anchored on the high tile <see cref="Host"/>, turned a quarter anticlockwise <see cref="Turns"/>
/// times. Its sprite is offset one tile out, onto the low tile it faces.
/// </summary>
public readonly record struct CFCliffPlacement(Vector2i Host, CFCliffPiece Piece, int Turns)
{
    public Angle Rotation => new(Turns * Math.PI / 2);
}

/// <summary>
/// Where to set a cliff face round high ground, so it looks raised above the low ground beside it: the rim of a
/// floating island above the sky (<c>CFIslandCliffsSystem</c>), or a patch of earth above a cave's stone floor
/// (<see cref="CFCaveShaper"/>). Pure: no game state.
/// </summary>
/// <remarks>
/// Every low tile beside the high ground gets a piece: an inner corner where the high ground is on two sides of it at
/// right angles, otherwise a straight face for each side it is on, and an outer corner where it only touches the tile
/// at a corner. A piece cannot always stand on the low tile (open sky has no floor), so it stands on the high tile
/// beside it with its sprite offset onto the low one, and the offset turns with the piece.
/// </remarks>
public static class CFCliffRim
{
    private static readonly Vector2i North = new(0, 1);
    private static readonly Vector2i South = new(0, -1);
    private static readonly Vector2i East = new(1, 0);
    private static readonly Vector2i NorthWest = new(-1, 1);

    private static readonly Vector2i[] Cardinals = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private static readonly Vector2i[] Diagonals = { new(1, 1), new(1, -1), new(-1, -1), new(-1, 1) };

    /// <summary>The pieces for every tile in <paramref name="low"/> that the high ground touches, in a fixed order.</summary>
    public static List<CFCliffPlacement> Pieces(Func<Vector2i, bool> high, IEnumerable<Vector2i> low)
    {
        var pieces = new List<CFCliffPlacement>();
        var sides = new List<Vector2i>(4);
        foreach (var tile in CFSiteTiles.Sorted(low))
        {
            if (high(tile))
                continue;

            sides.Clear();
            foreach (var side in Cardinals)
            {
                if (high(tile + side))
                    sides.Add(side);
            }

            if (sides.Count == 2 && sides[0] + sides[1] != Vector2i.Zero)
            {
                // High on two sides at right angles: one curved piece, turned so its south and east are those two.
                var turns = InnerTurns(sides[0], sides[1]);
                pieces.Add(new CFCliffPlacement(tile + Turn(South, turns), CFCliffPiece.InnerCorner, turns));
            }
            else
            {
                foreach (var side in sides)
                {
                    pieces.Add(new CFCliffPlacement(tile + side, CFCliffPiece.Straight, TurnsFor(North, side)));
                }
            }

            foreach (var corner in Diagonals)
            {
                // Only where the high ground touches this tile at that corner alone: beside an edge the straight face ends it.
                if (high(tile + corner)
                    && !high(tile + new Vector2i(corner.X, 0))
                    && !high(tile + new Vector2i(0, corner.Y)))
                {
                    pieces.Add(new CFCliffPlacement(tile + corner, CFCliffPiece.OuterCorner, TurnsFor(NorthWest, corner)));
                }
            }
        }

        return pieces;
    }

    /// <summary>
    /// The tile a piece's sprite draws on: its host plus its sprite offset, turned with it. The offsets are those in
    /// <c>island_cliffs.yml</c>.
    /// </summary>
    public static Vector2i DrawnOn(CFCliffPlacement piece)
    {
        var offset = piece.Piece switch
        {
            CFCliffPiece.Straight => new Vector2i(0, -1),
            CFCliffPiece.OuterCorner => new Vector2i(1, -1),
            _ => new Vector2i(0, 1),
        };

        return piece.Host + Turn(offset, piece.Turns);
    }

    /// <summary>A tile offset turned a quarter anticlockwise <paramref name="turns"/> times, as an entity's rotation turns it.</summary>
    public static Vector2i Turn(Vector2i offset, int turns)
    {
        for (var i = 0; i < turns; i++)
        {
            offset = new Vector2i(-offset.Y, offset.X);
        }

        return offset;
    }

    /// <summary>How many quarter turns take <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static int TurnsFor(Vector2i from, Vector2i to)
    {
        for (var turns = 0; turns < 4; turns++)
        {
            if (Turn(from, turns) == to)
                return turns;
        }

        return 0;
    }

    /// <summary>How many quarter turns take the inner corner's south and east to the two sides given, in any order.</summary>
    private static int InnerTurns(Vector2i a, Vector2i b)
    {
        for (var turns = 0; turns < 4; turns++)
        {
            var south = Turn(South, turns);
            var east = Turn(East, turns);
            if (south == a && east == b || south == b && east == a)
                return turns;
        }

        return 0;
    }
}
