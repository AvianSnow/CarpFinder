using System.Numerics;

namespace Content.Shared.CF.Planet;

/// <summary>
/// The arithmetic of the planet below, with no game state: which region a tile is in, which regions lie near a point,
/// what level a region is, and a stable seed for each region. Positions are in tiles from the spot under the castle.
/// </summary>
public static class CFPlanetRules
{
    /// <summary>The region holding the tile. Regions are <paramref name="size"/> tiles square, region (0, 0) from tile (0, 0).</summary>
    public static Vector2i RegionOf(Vector2i tile, int size)
    {
        return new Vector2i(FloorDiv(tile.X, size), FloorDiv(tile.Y, size));
    }

    /// <summary>The tiles of a region, right and top exclusive.</summary>
    public static Box2i RegionBox(Vector2i region, int size)
    {
        var bottomLeft = region * size;
        return new Box2i(bottomLeft, bottomLeft + new Vector2i(size, size));
    }

    /// <summary>Every region whose tiles come within <paramref name="margin"/> tiles of the point.</summary>
    public static List<Vector2i> RegionsNear(Vector2 point, int size, int margin)
    {
        var low = RegionOf(new Vector2i((int) MathF.Floor(point.X - margin), (int) MathF.Floor(point.Y - margin)), size);
        var high = RegionOf(new Vector2i((int) MathF.Floor(point.X + margin), (int) MathF.Floor(point.Y + margin)), size);
        var near = new List<Vector2i>();
        for (var x = low.X; x <= high.X; x++)
        {
            for (var y = low.Y; y <= high.Y; y++)
            {
                near.Add(new Vector2i(x, y));
            }
        }

        return near;
    }

    /// <summary>Whether a tile lies in a box of tiles, left and bottom included, right and top not.</summary>
    public static bool InBox(Box2i box, Vector2i tile)
    {
        return tile.X >= box.Left && tile.X < box.Right && tile.Y >= box.Bottom && tile.Y < box.Top;
    }

    /// <summary>The middle of a region, in tiles from the spot under the castle.</summary>
    public static Vector2 RegionMiddle(Vector2i region, int size)
    {
        return new Vector2((region.X + 0.5f) * size, (region.Y + 0.5f) * size);
    }

    /// <summary>The ring a distance falls in: the first whose <see cref="CFPlanetRing.MaxDistance"/> it is under, else the last.</summary>
    public static CFPlanetRing Ring(float distance, IReadOnlyList<CFPlanetRing> rings)
    {
        foreach (var ring in rings)
        {
            if (distance < ring.MaxDistance)
                return ring;
        }

        return rings[^1];
    }

    /// <summary>A level within the ring at that distance, picked by the seed.</summary>
    public static int LevelAt(float distance, IReadOnlyList<CFPlanetRing> rings, int seed)
    {
        var ring = Ring(distance, rings);
        var span = Math.Max(0, ring.MaxLevel - ring.MinLevel) + 1;
        return ring.MinLevel + (int) ((uint) seed % (uint) span);
    }

    /// <summary>A seed for one region of one round's planet, the same every time it is asked.</summary>
    public static int RegionSeed(int seed, Vector2i region)
    {
        unchecked
        {
            var hash = (uint) seed * 0x9E3779B1u;
            hash ^= (uint) region.X * 0x85EBCA77u;
            hash = (hash << 13) | (hash >> 19);
            hash ^= (uint) region.Y * 0xC2B2AE3Du;
            hash ^= hash >> 16;
            hash *= 0x27D4EB2Fu;
            hash ^= hash >> 15;
            return (int) hash;
        }
    }

    private static int FloorDiv(int value, int size)
    {
        return value >= 0 ? value / size : -((-value + size - 1) / size);
    }
}
