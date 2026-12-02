using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Sets out a room's things by its <see cref="CFSiteRoomPrototype"/>: crates against the walls, a table in the middle
/// with chairs round it, torches on the walls. Doorways are kept clear, and nothing solid cuts the room in two.
/// Pure, like the shapers that call it.
/// </summary>
public static class CFRoomDresser
{
    public static void Dress(
        CFSiteShape shape,
        CFSiteRoom room,
        CFSiteRoomPrototype kind,
        HashSet<Vector2i> doorways,
        HashSet<Vector2i> hung,
        System.Random random)
    {
        var bounds = room.Bounds;
        var clear = Clearance(doorways);

        var tiles = new List<Vector2i>();
        for (var x = bounds.Left; x < bounds.Right; x++)
        {
            for (var y = bounds.Bottom; y < bounds.Top; y++)
            {
                tiles.Add(new Vector2i(x, y));
            }
        }

        foreach (var item in kind.Items)
        {
            if (item.Entities.Count == 0)
                continue;

            var wanted = random.Next(item.Min, Math.Max(item.Min, item.Max) + 1);
            var candidates = new List<Vector2i>(tiles);
            Shuffle(candidates, random);

            var placed = 0;
            foreach (var tile in candidates)
            {
                if (placed >= wanted)
                    break;

                if (item.Spot == CFRoomSpot.WallMount)
                {
                    if (hung.Contains(tile) || clear.Contains(tile) || WallBeside(shape, bounds, tile) is not { } wall)
                        continue;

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

                shape.Place(tile, Pick(item.Entities, random), solid: true);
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

                    shape.Place(next, Pick(item.Beside, random), solid: true);
                    beside++;
                }
            }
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

    public static void Shuffle<T>(List<T> list, System.Random random)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
