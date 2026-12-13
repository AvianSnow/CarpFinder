using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Sets out a room's things by its <see cref="CFSiteRoomPrototype"/>: crates against the walls, a table in the middle
/// with chairs round it facing it, torches on the walls. A thing with a <see cref="CFRoomItem.Facing"/> is turned by
/// the wall it stands against, so a bookshelf has its back to the wall. Doorways are kept clear, and nothing solid cuts
/// the room in two. Pure, like the shapers that call it.
/// </summary>
public static class CFRoomDresser
{
    public static void Dress(
        CFSiteShape shape,
        CFSiteRoom room,
        CFSiteRoomPrototype kind,
        HashSet<Vector2i> doorways,
        HashSet<Vector2i> hung,
        System.Random random,
        HashSet<Vector2i>? keepClear = null,
        CFBuildingPlanLegendPrototype? legend = null)
    {
        var bounds = room.Bounds;
        var clear = Clearance(doorways);
        if (keepClear != null)
            clear.UnionWith(keepClear);

        var tiles = new List<Vector2i>();
        for (var x = bounds.Left; x < bounds.Right; x++)
        {
            for (var y = bounds.Bottom; y < bounds.Top; y++)
            {
                tiles.Add(new Vector2i(x, y));
            }
        }

        // A room big enough for one of its kind's layouts is laid out from it, and then only hangs its wall-mounted things.
        var laidOut = legend != null && TryLayout(shape, room, kind, legend, clear, random);
        room.LaidOut = laidOut;

        foreach (var item in kind.Items)
        {
            if (item.Entities.Count == 0 || laidOut && item.Spot != CFRoomSpot.WallMount)
                continue;

            var wanted = random.Next(item.Min, Math.Max(item.Min, item.Max) + 1);
            if (item.Spot == CFRoomSpot.Row)
            {
                Row(shape, room, item, wanted, clear, random);
                continue;
            }

            var candidates = new List<Vector2i>(tiles);
            Shuffle(candidates, random);

            var placed = 0;
            foreach (var tile in candidates)
            {
                if (placed >= wanted)
                    break;

                if (item.Spot == CFRoomSpot.WallMount)
                {
                    // Only on floor: a ladder's pillar stands inside the room's bounds, and a hole is no place either.
                    if (hung.Contains(tile) || clear.Contains(tile) || !shape.Walkable.Contains(tile)
                        || WallBeside(shape, bounds, tile) is not { } wall
                        || shape.Bare.Contains(tile + wall))
                    {
                        continue;
                    }

                    hung.Add(tile);
                    shape.Place(tile, Pick(item.Entities, random), solid: false, CFSiteTiles.Facing(wall));
                    placed++;
                    continue;
                }

                if (!Fits(item.Spot, bounds, tile) || clear.Contains(tile) || shape.Occupied.Contains(tile)
                    || !shape.Walkable.Contains(tile))
                {
                    continue;
                }

                if (item.Solid && !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, Pick(item.Entities, random), solid: true, Turn(item.Facing, WallSide(shape, bounds, tile)));
                placed++;

                if (item.Beside.Count == 0)
                    continue;

                var beside = 0;
                var sides = new List<Vector2i>(CFSiteTiles.Cardinal);
                Shuffle(sides, random);
                foreach (var side in sides)
                {
                    var next = tile + side;
                    if (beside >= item.BesideMax || !room.Contains(next) || clear.Contains(next)
                        || shape.Occupied.Contains(next) || !shape.SafeToBlock(next))
                    {
                        continue;
                    }

                    // Turned to face what it is beside: a chair west of its table faces east.
                    shape.Place(next, Pick(item.Beside, random), solid: true, CFSiteTiles.Facing(side));
                    beside++;
                }
            }
        }
    }

    /// <summary>
    /// Lays a room out from one of its kind's <see cref="CFSiteRoomPrototype.Layouts"/>, read with the building plan
    /// parser (<see cref="CFBuildingPlans.Parse"/>) and <paramref name="legend"/>. A drawing fits a room at least its
    /// size either way round: it stands against the back wall where it fits that way, or else against a side wall, its
    /// top row on the wall, at the offset along it that lands the most pieces (the centre first). A piece does not land
    /// on a tile kept clear (a doorway's clearance, a stair's ring, a ladder's way), one already taken, or where
    /// something solid would cut the room in two. A drawing that would land fewer than three quarters of its pieces is
    /// not used, so a room is never left half laid: the next drawing is tried, bigger ones first, and with none the
    /// room takes its items. The drawing used is recorded on the room (<see cref="CFSiteRoom.Layout"/>).
    /// </summary>
    private static bool TryLayout(
        CFSiteShape shape,
        CFSiteRoom room,
        CFSiteRoomPrototype kind,
        CFBuildingPlanLegendPrototype legend,
        HashSet<Vector2i> clear,
        System.Random random)
    {
        if (kind.Layouts.Count == 0)
            return false;

        var back = room.Back ?? CFSiteTiles.Cardinal[random.Next(CFSiteTiles.Cardinal.Length)];

        // The biggest drawings first, those of one size in a random order.
        var order = new List<int>();
        for (var i = 0; i < kind.Layouts.Count; i++)
        {
            order.Add(i);
        }

        Shuffle(order, random);
        order = order.OrderByDescending(i => LayoutArea(kind.Layouts[i])).ToList();
        foreach (var index in order)
        {
            if (BestPlacement(shape, room, kind.Layouts[index], back, legend, clear) is not { } placement)
                continue;

            var tables = placement.Landed.Where(p => p.Piece.Mark == 'T').Select(p => p.Tile).ToHashSet();
            foreach (var (tile, piece) in placement.Landed)
            {
                var rotation = DrawnFacing(piece.Mark, tile, tables, placement.Top, WallBeside(shape, room.Bounds, tile));
                shape.Place(tile, piece.Entities[random.Next(piece.Entities.Count)], piece.Mark != '*', rotation);
            }

            room.Layout = index;
            return true;
        }

        return false;
    }

    /// <summary>How many tiles a drawing covers, or 0 for one with no rows.</summary>
    public static int LayoutArea(List<string> rows)
    {
        return rows.Count == 0 ? 0 : rows.Count * rows[0].Length;
    }

    /// <summary>
    /// Whether a drawing of <paramref name="across"/> by <paramref name="deep"/> fits a room of
    /// <paramref name="width"/> by <paramref name="height"/>, either way round.
    /// </summary>
    public static bool LayoutFits(int across, int deep, int width, int height)
    {
        return across <= width && deep <= height || across <= height && deep <= width;
    }

    /// <summary>
    /// The placement of one drawing in the room that lands the most pieces, the back wall and the centre winning a tie,
    /// with the pieces it lands; null where it fits nowhere or lands fewer than three quarters of its pieces.
    /// </summary>
    private static (Vector2i Top, List<(Vector2i Tile, CFPlanFurniture Piece)> Landed)? BestPlacement(
        CFSiteShape shape,
        CFSiteRoom room,
        List<string> rows,
        Vector2i back,
        CFBuildingPlanLegendPrototype legend,
        HashSet<Vector2i> clear)
    {
        if (rows.Count == 0)
            return null;

        var across = rows[0].Length;
        var deep = rows.Count;
        if (across == 0 || rows.Any(r => r.Length != across))
            return null;

        var drawn = CFBuildingPlans.Parse(new Dictionary<int, List<string>> { [0] = rows }, legend);
        if (!drawn.Levels.TryGetValue(0, out var level))
            return null;

        // The parser counts rows up from the bottom of the drawing; here row 0 is its top, against the wall.
        // Chairs last: one set beside a table before the table is there can look, to the tile-by-tile check, as if it
        // cut the room in two.
        var pieces = level.Furniture.Where(p => p.Entities.Count > 0)
            .Select(p => (Column: p.Tile.X, Row: deep - 1 - p.Tile.Y, Piece: p))
            .OrderBy(p => p.Piece.Mark == 'C' ? 1 : 0)
            .ToList();

        var bounds = room.Bounds;
        (Vector2i Top, List<(Vector2i, CFPlanFurniture)> Landed)? best = null;
        // Against the back wall where it fits that way round; else against either side wall, turned a quarter.
        var backAlong = back.X != 0 ? bounds.Height : bounds.Width;
        var backDepth = back.X != 0 ? bounds.Width : bounds.Height;
        var sides = backAlong >= across && backDepth >= deep
            ? new[] { back }
            : new[] { new Vector2i(back.Y, -back.X), new Vector2i(-back.Y, back.X) };
        foreach (var top in sides)
        {
            // Across the drawing is along this wall, and its depth away from it.
            var along = top.X != 0 ? bounds.Height : bounds.Width;
            var depth = top.X != 0 ? bounds.Width : bounds.Height;
            if (along < across || depth < deep)
                continue;

            // Facing the top wall, the drawing's left is to the left: its columns run along `right`.
            var right = new Vector2i(top.Y, -top.X);
            var topLine = int.MinValue;
            var leftLine = int.MaxValue;
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    topLine = Math.Max(topLine, Dot(tile, top));
                    leftLine = Math.Min(leftLine, Dot(tile, right));
                }
            }

            foreach (var offset in Offsets(along - across))
            {
                var landed = new List<(Vector2i, CFPlanFurniture)>();
                var taken = new List<Vector2i>();
                var waiting = new List<(Vector2i Tile, CFPlanFurniture Piece)>();
                foreach (var (column, row, piece) in pieces)
                {
                    var tile = top * (topLine - row) + right * (leftLine + offset + column);
                    if (!clear.Contains(tile) && !shape.Occupied.Contains(tile) && shape.Walkable.Contains(tile))
                        waiting.Add((tile, piece));
                }

                // A piece that would cut the room is tried again once the rest stand, which can close the gap it saw.
                for (var pass = 0; pass < 2; pass++)
                {
                    for (var i = 0; i < waiting.Count; i++)
                    {
                        var (tile, piece) = waiting[i];
                        var solid = piece.Mark != '*';
                        if (solid && !shape.SafeToBlock(tile))
                            continue;

                        // Taken for now, so the next piece is judged with this one standing.
                        landed.Add((tile, piece));
                        waiting.RemoveAt(i--);
                        if (solid)
                        {
                            shape.Occupied.Add(tile);
                            taken.Add(tile);
                        }
                    }
                }

                foreach (var tile in taken)
                {
                    shape.Occupied.Remove(tile);
                }

                if (best == null || landed.Count > best.Value.Landed.Count)
                    best = (top, landed);
            }
        }

        if (best is not { } found || found.Landed.Count * 4 < pieces.Count * 3)
            return null;

        return found;
    }

    /// <summary>The offsets along a wall with <paramref name="slack"/> tiles to spare, the centre first, then outward.</summary>
    private static List<int> Offsets(int slack)
    {
        var offsets = new List<int>();
        var centre = slack / 2;
        offsets.Add(centre);
        for (var step = 1; offsets.Count <= slack; step++)
        {
            if (centre + step <= slack)
                offsets.Add(centre + step);
            if (centre - step >= 0)
                offsets.Add(centre - step);
        }

        return offsets;
    }

    /// <summary>
    /// How a piece of furniture drawn in a legend's letters is turned, in a room layout or a building plan. A chair
    /// (<c>C</c>) faces a table (<paramref name="tables"/>) beside it, or else the back wall (<paramref name="back"/>),
    /// like a pew. Shelves, cabinets and the furnace (<c>S</c>, <c>H</c>), whose sprites have four directions, have their
    /// backs to the wall beside them (<paramref name="wall"/>), as the room items with <c>facing: Out</c> do. Anything
    /// else (a bed, a table, a barrel, a statue) has one direction and is not turned: turned, its picture would turn and
    /// a bed would lie on its side.
    /// </summary>
    public static Angle DrawnFacing(char mark, Vector2i tile, IReadOnlySet<Vector2i> tables, Vector2i back, Vector2i? wall)
    {
        switch (mark)
        {
            case 'C':
                foreach (var side in CFSiteTiles.Cardinal)
                {
                    // Facing(d) turns a thing to face -d, so a chair with its table to the north is Facing(south).
                    if (tables.Contains(tile + side))
                        return CFSiteTiles.Facing(-side);
                }

                return Turn(CFRoomFacing.In, back);
            case 'S' or 'H':
                return Turn(CFRoomFacing.Out, wall);
            default:
                return Angle.Zero;
        }
    }

    private static int Dot(Vector2i a, Vector2i b)
    {
        return a.X * b.X + a.Y * b.Y;
    }

    /// <summary>
    /// Sets things out in a line along the room's back wall, <see cref="CFRoomItem.Inset"/> tiles in, from a random
    /// start. The line's two end tiles are left free, and a tile that is taken or by a doorway is skipped.
    /// </summary>
    private static void Row(CFSiteShape shape, CFSiteRoom room, CFRoomItem item, int wanted, HashSet<Vector2i> clear, System.Random random)
    {
        var back = room.Back ?? CFSiteTiles.Cardinal[random.Next(CFSiteTiles.Cardinal.Length)];
        var bounds = room.Bounds;
        var line = new List<Vector2i>();
        if (back.Y != 0)
        {
            var y = back.Y > 0 ? bounds.Top - 1 - item.Inset : bounds.Bottom + item.Inset;
            if (y < bounds.Bottom || y >= bounds.Top)
                return;

            for (var x = bounds.Left + 1; x < bounds.Right - 1; x++)
            {
                line.Add(new Vector2i(x, y));
            }
        }
        else
        {
            var x = back.X > 0 ? bounds.Right - 1 - item.Inset : bounds.Left + item.Inset;
            if (x < bounds.Left || x >= bounds.Right)
                return;

            for (var y = bounds.Bottom + 1; y < bounds.Top - 1; y++)
            {
                line.Add(new Vector2i(x, y));
            }
        }

        if (line.Count == 0)
            return;

        var count = Math.Min(wanted, line.Count);
        var placed = 0;
        for (var i = random.Next(line.Count - count + 1); i < line.Count && placed < count; i++)
        {
            var tile = line[i];
            if (clear.Contains(tile) || shape.Occupied.Contains(tile) || !shape.Walkable.Contains(tile))
                continue;

            if (item.Solid && !shape.SafeToBlock(tile))
                continue;

            shape.Place(tile, Pick(item.Entities, random), item.Solid, Turn(item.Facing, back));
            placed++;
        }
    }

    /// <summary>The tiles round each doorway, kept clear so nobody has to squeeze in.</summary>
    public static HashSet<Vector2i> Clearance(HashSet<Vector2i> doorways)
    {
        var clear = new HashSet<Vector2i>();
        foreach (var door in doorways)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    clear.Add(door + new Vector2i(x, y));
                }
            }
        }

        return clear;
    }

    /// <summary>
    /// Stands pillars in a big room, at <see cref="CFPillars.Chance"/>: in a grid two tiles off the walls, a single
    /// row down the middle of a narrow room, or one in each corner. Some get a torch on one side. A pillar is never
    /// put where it would block a doorway or cut the room in two.
    /// </summary>
    public static void Pillars(
        CFSiteShape shape,
        CFSiteRoom room,
        CFPillars pillars,
        HashSet<Vector2i> doorways,
        HashSet<Vector2i> hung,
        System.Random random)
    {
        var bounds = room.Bounds;
        var width = bounds.Width;
        var height = bounds.Height;
        if (Math.Max(width, height) < pillars.MinSize || random.NextDouble() >= pillars.Chance)
            return;

        var spots = new List<Vector2i>();
        if (width >= 5 && height >= 5 && random.NextDouble() < pillars.CornerChance)
        {
            spots.Add(new Vector2i(1, 1));
            spots.Add(new Vector2i(width - 2, 1));
            spots.Add(new Vector2i(1, height - 2));
            spots.Add(new Vector2i(width - 2, height - 2));
        }
        else
        {
            foreach (var x in Rows(width))
            {
                foreach (var y in Rows(height))
                {
                    spots.Add(new Vector2i(x, y));
                }
            }
        }

        var clear = Clearance(doorways);
        foreach (var spot in spots)
        {
            var tile = bounds.BottomLeft + spot;
            if (clear.Contains(tile) || !shape.SafeToBlock(tile))
                continue;

            shape.Place(tile, pillars.Wall, solid: true);
            shape.Walkable.Remove(tile);

            if (pillars.Torch is not { } torch || random.NextDouble() >= pillars.TorchChance)
                continue;

            var sides = new List<Vector2i>(CFSiteTiles.Cardinal);
            Shuffle(sides, random);
            foreach (var side in sides)
            {
                var next = tile + side;
                if (!room.Contains(next) || hung.Contains(next) || clear.Contains(next) || !shape.Walkable.Contains(next)
                    || shape.Occupied.Contains(next))
                {
                    continue;
                }

                hung.Add(next);
                shape.Place(next, torch, solid: false, CFSiteTiles.Facing(-side));
                break;
            }
        }
    }

    /// <summary>Where pillars stand along a side: two tiles in from each wall, and the middle on a long side.</summary>
    private static List<int> Rows(int side)
    {
        if (side < 8)
            return new List<int> { side / 2 };

        return side >= 11
            ? new List<int> { 2, side / 2, side - 3 }
            : new List<int> { 2, side - 3 };
    }

    private static bool Fits(CFRoomSpot spot, Box2i bounds, Vector2i tile)
    {
        var west = tile.X == bounds.Left;
        var east = tile.X == bounds.Right - 1;
        var south = tile.Y == bounds.Bottom;
        var north = tile.Y == bounds.Top - 1;
        var edge = west || east || south || north;
        return spot switch
        {
            CFRoomSpot.Wall => edge,
            CFRoomSpot.Corner => (west || east) && (south || north),
            CFRoomSpot.Centre => !edge,
            CFRoomSpot.Anywhere => true,
            _ => false,
        };
    }

    /// <summary>
    /// How to turn a thing against the wall one step <paramref name="wall"/> from it: its back to it for
    /// <see cref="CFRoomFacing.Out"/>, toward it for <see cref="CFRoomFacing.In"/>. Not at all with no wall.
    /// </summary>
    public static Angle Turn(CFRoomFacing facing, Vector2i? wall)
    {
        return facing switch
        {
            CFRoomFacing.Out when wall is { } side => CFSiteTiles.Facing(side),
            CFRoomFacing.In when wall is { } side => CFSiteTiles.Facing(-side),
            _ => Angle.Zero,
        };
    }

    /// <summary>
    /// The wall a tile on the room's edge stands against: a real wall beside it if there is one, otherwise the side of
    /// the room it is on. Null for a tile off every edge.
    /// </summary>
    private static Vector2i? WallSide(CFSiteShape shape, Box2i bounds, Vector2i tile)
    {
        if (WallBeside(shape, bounds, tile) is { } wall)
            return wall;

        if (tile.Y == bounds.Top - 1)
            return new Vector2i(0, 1);
        if (tile.Y == bounds.Bottom)
            return new Vector2i(0, -1);
        if (tile.X == bounds.Right - 1)
            return new Vector2i(1, 0);
        if (tile.X == bounds.Left)
            return new Vector2i(-1, 0);

        return null;
    }

    /// <summary>The way to a wall beside a tile on the room's edge, if there is one there and not a doorway.</summary>
    private static Vector2i? WallBeside(CFSiteShape shape, Box2i bounds, Vector2i tile)
    {
        foreach (var side in CFSiteTiles.Cardinal)
        {
            var next = tile + side;
            var outside = next.X < bounds.Left || next.X >= bounds.Right || next.Y < bounds.Bottom || next.Y >= bounds.Top;
            if (outside && !shape.Floor.Contains(next))
                return side;
        }

        return null;
    }

    private static EntProtoId Pick(List<EntProtoId> entities, System.Random random)
    {
        return entities[random.Next(entities.Count)];
    }

    /// <summary>A kind that fits the room's size, by weight. Null if none fits.</summary>
    public static CFSiteRoomPrototype? PickKind(IReadOnlyList<CFSiteRoomPrototype> kinds, Box2i bounds, System.Random random)
    {
        var shortSide = Math.Min(bounds.Width, bounds.Height);
        var longSide = Math.Max(bounds.Width, bounds.Height);
        var total = 0f;
        var fitting = new List<CFSiteRoomPrototype>();
        foreach (var kind in kinds)
        {
            if (shortSide < kind.MinSize || longSide > kind.MaxSize || kind.Weight <= 0)
                continue;

            fitting.Add(kind);
            total += kind.Weight;
        }

        var roll = random.NextDouble() * total;
        foreach (var kind in fitting)
        {
            roll -= kind.Weight;
            if (roll <= 0)
                return kind;
        }

        return fitting.Count > 0 ? fitting[^1] : null;
    }

    public static void Shuffle<T>(List<T> list, System.Random random)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
