namespace Content.Shared.CF.Adventure.Generation;

/// <summary>Tile helpers every site generator shares: joined parts, holes, a fixed order, which way a wall lies.</summary>
public static class CFSiteTiles
{
    public static readonly Vector2i[] Cardinal = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>The eight neighbours in order round the tile, so each is beside the next.</summary>
    public static readonly Vector2i[] Ring =
    {
        new(0, 1), new(1, 1), new(1, 0), new(1, -1), new(0, -1), new(-1, -1), new(-1, 0), new(-1, 1),
    };

    /// <summary>Every patch of tiles joined side to side.</summary>
    public static List<HashSet<Vector2i>> Parts(HashSet<Vector2i> tiles)
    {
        var parts = new List<HashSet<Vector2i>>();
        var seen = new HashSet<Vector2i>();
        foreach (var start in Sorted(tiles))
        {
            if (!seen.Add(start))
                continue;

            var part = new HashSet<Vector2i>();
            var open = new Queue<Vector2i>();
            open.Enqueue(start);
            while (open.TryDequeue(out var tile))
            {
                part.Add(tile);
                foreach (var step in Cardinal)
                {
                    var next = tile + step;
                    if (tiles.Contains(next) && seen.Add(next))
                        open.Enqueue(next);
                }
            }

            parts.Add(part);
        }

        return parts;
    }

    /// <summary>The biggest patch of tiles joined side to side.</summary>
    public static HashSet<Vector2i> Largest(HashSet<Vector2i> tiles)
    {
        var best = new HashSet<Vector2i>();
        foreach (var part in Parts(tiles))
        {
            if (part.Count > best.Count)
                best = part;
        }

        return best;
    }

    /// <summary>
    /// Adds every tile that is not floor and cannot reach past the floor's bounds without crossing the floor or the
    /// wall round it: the holes the floor goes round. The wall itself (every tile touching the floor) is left out,
    /// since it is walled anyway; it is also why the search may not pass through it, or one-tile walls joined up
    /// all over a dungeon would lead it into every hole.
    /// </summary>
    public static void Enclosed(HashSet<Vector2i> floor, HashSet<Vector2i> enclosed)
    {
        if (floor.Count == 0)
            return;

        var wall = new HashSet<Vector2i>();
        foreach (var tile in floor)
        {
            foreach (var offset in Ring)
            {
                if (!floor.Contains(tile + offset))
                    wall.Add(tile + offset);
            }
        }

        var (min, max) = Bounds(floor);
        min -= new Vector2i(2, 2);
        max += new Vector2i(2, 2);

        var outside = new HashSet<Vector2i>();
        var open = new Queue<Vector2i>();
        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                if (x != min.X && x != max.X && y != min.Y && y != max.Y)
                    continue;

                var tile = new Vector2i(x, y);
                if (!floor.Contains(tile) && !wall.Contains(tile) && outside.Add(tile))
                    open.Enqueue(tile);
            }
        }

        while (open.TryDequeue(out var tile))
        {
            foreach (var step in Cardinal)
            {
                var next = tile + step;
                if (next.X < min.X || next.X > max.X || next.Y < min.Y || next.Y > max.Y)
                    continue;

                if (!floor.Contains(next) && !wall.Contains(next) && outside.Add(next))
                    open.Enqueue(next);
            }
        }

        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var tile = new Vector2i(x, y);
                if (!floor.Contains(tile) && !wall.Contains(tile) && !outside.Contains(tile))
                    enclosed.Add(tile);
            }
        }
    }

    /// <summary>The smallest and largest corner of the tiles, both inclusive.</summary>
    public static (Vector2i Min, Vector2i Max) Bounds(IEnumerable<Vector2i> tiles)
    {
        var min = new Vector2i(int.MaxValue, int.MaxValue);
        var max = new Vector2i(int.MinValue, int.MinValue);
        foreach (var tile in tiles)
        {
            min = new Vector2i(Math.Min(min.X, tile.X), Math.Min(min.Y, tile.Y));
            max = new Vector2i(Math.Max(max.X, tile.X), Math.Max(max.Y, tile.Y));
        }

        return (min, max);
    }

    /// <summary>Tiles in a fixed order, so the same seed always rolls the same dice for the same tiles.</summary>
    public static List<Vector2i> Sorted(IEnumerable<Vector2i> tiles)
    {
        var list = new List<Vector2i>(tiles);
        list.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return list;
    }

    /// <summary>
    /// The rotation that hangs a wall-mounted thing (a torch, a painting) on the wall one step <paramref name="wall"/>
    /// from its tile. <c>CFWallmountSystem</c> looks for the wall opposite the rotation's world vector.
    /// </summary>
    public static Angle Facing(Vector2i wall)
    {
        return new Angle(Math.Atan2(-wall.X, wall.Y));
    }
}
