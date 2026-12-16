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

    /// <summary>The union of the landing and the areas, grown by <paramref name="margin"/> tiles on every side.</summary>
    public static Box2i VoyageBounds(Box2i landing, IEnumerable<Box2i> areas, int margin)
    {
        var left = landing.Left;
        var bottom = landing.Bottom;
        var right = landing.Right;
        var top = landing.Top;
        foreach (var area in areas)
        {
            left = Math.Min(left, area.Left);
            bottom = Math.Min(bottom, area.Bottom);
            right = Math.Max(right, area.Right);
            top = Math.Max(top, area.Top);
        }

        return new Box2i(left - margin, bottom - margin, right + margin, top + margin);
    }

    /// <summary>Four strips inside the rim that together cover every tile within <paramref name="thickness"/> of the box's edge, with no overlap.</summary>
    public static List<Box2i> EdgeBand(Box2i bounds, int thickness)
    {
        var strips = new List<Box2i>();
        var left = bounds.Left;
        var bottom = bounds.Bottom;
        var right = bounds.Right;
        var top = bounds.Top;
        var width = right - left;
        var height = top - bottom;

        // Bottom strip, full width. A box smaller than the band is covered by it alone.
        var bottomHeight = Math.Clamp(thickness, 0, height);
        if (bottomHeight > 0)
            strips.Add(new Box2i(left, bottom, right, bottom + bottomHeight));

        // Top strip, full width, never overlapping the bottom one.
        var topBottom = Math.Max(top - thickness, bottom + bottomHeight);
        if (topBottom < top)
            strips.Add(new Box2i(left, topBottom, right, top));

        // Side strips between the two, as wide as the band and never overlapping each other.
        var midBottom = bottom + bottomHeight;
        var midTop = topBottom;
        if (midTop <= midBottom)
            return strips;

        var leftWidth = Math.Clamp(thickness, 0, width);
        if (leftWidth > 0)
            strips.Add(new Box2i(left, midBottom, left + leftWidth, midTop));

        var rightLeft = Math.Max(right - thickness, left + leftWidth);
        if (rightLeft < right)
            strips.Add(new Box2i(rightLeft, midBottom, right, midTop));

        return strips;
    }

    /// <summary>Whether two boxes of tiles share a tile.</summary>
    public static bool Meets(Box2i a, Box2i b)
    {
        return a.Left < b.Right && b.Left < a.Right && a.Bottom < b.Top && b.Bottom < a.Top;
    }

    private static int FloorDiv(int value, int size)
    {
        return value >= 0 ? value / size : -((-value + size - 1) / size);
    }
}
