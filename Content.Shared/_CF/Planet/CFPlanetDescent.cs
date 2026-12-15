using System.Linq;
using Content.Shared.CF.Adventure.Generation;

namespace Content.Shared.CF.Planet;

/// <summary>The building on the planet's surface over the way down to a crypt or a dungeon.</summary>
public enum CFDescentHall : byte
{
    /// <summary>3 tiles inside.</summary>
    Mausoleum,

    /// <summary>5 tiles inside.</summary>
    Chapel,

    /// <summary>7 tiles inside, in marble.</summary>
    Temple,

    /// <summary>A cave's way in: a knoll of earth, 3 tiles inside, with no door.</summary>
    CaveMouth,
}

/// <summary>
/// A stair from one floor up to the one above: the tile it stands on and the way it climbs. Whoever walks up it arrives
/// on <see cref="Arrival"/> a level up, and the level above is left open over <see cref="Opening"/>, as a village
/// house's stair is (<see cref="CFHouseShaper.StairOpening"/>).
/// </summary>
public readonly record struct CFDescentStair(Vector2i Tile, Vector2i Climb)
{
    public Vector2i Arrival => Tile + Climb;

    /// <summary>Where the stair is walked onto from, on its own floor.</summary>
    public Vector2i Approach => Tile - Climb;

    public Vector2i[] Opening => CFHouseShaper.StairOpening(Tile, Climb);

    /// <summary>The turn of the stair and of the rail round its opening: unturned, a stair climbs north.</summary>
    public Angle Rotation => CFHouseShaper.Turn(-Climb);
}

/// <summary>A surface building, by tile: its floor, its walls, its door, and the box round all of them.</summary>
public sealed record CFDescentHallPlan(HashSet<Vector2i> Floor, HashSet<Vector2i> Walls, Vector2i Door, Box2i Bounds);

/// <summary>
/// The arithmetic of a crypt or dungeon dug three floors under the planet: where the stairs between floors go so the
/// opening above lines up, and the building on the surface round the first one. No game state: the server builds the
/// floors with the site generator and asks this where they join.
/// </summary>
public static class CFPlanetDescent
{
    private static readonly Vector2i[] Ways =
    {
        new(0, 1), new(1, 0), new(0, -1), new(-1, 0),
    };

    /// <summary>
    /// The stair up from the first floor to the surface: on two free tiles of <paramref name="floor"/> in a line, the
    /// nearest to <paramref name="middle"/>. With <paramref name="toward"/>, where the party comes from, one that climbs
    /// that way is taken first, so the building's door, past the arrival, faces it. The surface building is set round
    /// the stair, so the surface asks nothing. Null when the floor has no two free tiles in a line.
    /// </summary>
    public static CFDescentStair? FindEntry(IReadOnlySet<Vector2i> floor, Vector2i middle, Vector2i? toward = null)
    {
        var preferred = toward is { } point ? Cardinal(point - middle) : (Vector2i?) null;
        CFDescentStair? best = null;
        var bestScore = (Facing: false, Distance: long.MaxValue);
        foreach (var tile in floor.OrderBy(t => t.X).ThenBy(t => t.Y))
        {
            foreach (var way in Ways)
            {
                var stair = new CFDescentStair(tile, way);
                if (!floor.Contains(stair.Approach))
                    continue;

                var facing = preferred == way;
                var distance = Distance(tile, middle);
                if (best != null && (bestScore.Facing && !facing || bestScore.Facing == facing && distance >= bestScore.Distance))
                    continue;

                best = stair;
                bestScore = (facing, distance);
            }
        }

        return best;
    }

    /// <summary>The way along the longer axis of <paramref name="offset"/>: north, east, south or west.</summary>
    private static Vector2i Cardinal(Vector2i offset)
    {
        if (Math.Abs(offset.X) > Math.Abs(offset.Y))
            return new Vector2i(Math.Sign(offset.X), 0);

        return new Vector2i(0, offset.Y >= 0 ? 1 : -1);
    }

    /// <summary>
    /// A stair from <paramref name="lower"/> up to <paramref name="upper"/>, both sets of free tiles in the same
    /// coordinates. The lower floor needs the stair's tile and the one it is walked onto from, the upper one the
    /// opening and the arrival, all free. Of those that fit, the one farthest from <paramref name="awayFrom"/>, so each
    /// floor is crossed from the way in to the way on. Null when none fits.
    /// </summary>
    public static CFDescentStair? FindStair(IReadOnlySet<Vector2i> upper, IReadOnlySet<Vector2i> lower, Vector2i awayFrom)
    {
        CFDescentStair? best = null;
        var bestDistance = -1L;
        foreach (var tile in lower.OrderBy(t => t.X).ThenBy(t => t.Y))
        {
            if (!upper.Contains(tile))
                continue;

            foreach (var way in Ways)
            {
                var stair = new CFDescentStair(tile, way);
                if (!Fits(stair, upper, lower))
                    continue;

                var distance = Distance(tile, awayFrom);
                if (distance <= bestDistance)
                    continue;

                best = stair;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Whether a stair has room on both floors.</summary>
    public static bool Fits(CFDescentStair stair, IReadOnlySet<Vector2i> upper, IReadOnlySet<Vector2i> lower)
    {
        return lower.Contains(stair.Tile) && lower.Contains(stair.Approach) &&
               upper.Contains(stair.Tile) && upper.Contains(stair.Approach) && upper.Contains(stair.Arrival);
    }

    /// <summary>
    /// The building round the way down: its inside runs from the tile before the opening to two tiles past the
    /// arrival, as wide as its kind, walled all round, with the door in the wall past the arrival, facing away from
    /// the opening.
    /// </summary>
    public static CFDescentHallPlan Hall(CFDescentStair stair, CFDescentHall kind)
    {
        var (half, length) = kind switch
        {
            CFDescentHall.Mausoleum or CFDescentHall.CaveMouth => (1, 4),
            CFDescentHall.Chapel => (2, 5),
            _ => (3, 6),
        };

        var along = stair.Climb;
        var across = new Vector2i(along.Y, -along.X);
        var floor = new HashSet<Vector2i>();
        var walls = new HashSet<Vector2i>();

        // Along the climb: -1 is the tile before the stair's foot, 0 the stair's, 1 the arrival. The walls stand one
        // further out every way.
        for (var a = -2; a <= length - 1; a++)
        {
            for (var p = -half - 1; p <= half + 1; p++)
            {
                var tile = stair.Tile + along * a + across * p;
                var edge = a == -2 || a == length - 1 || Math.Abs(p) == half + 1;
                (edge ? walls : floor).Add(tile);
            }
        }

        var door = stair.Tile + along * (length - 1);
        walls.Remove(door);

        var all = walls.Concat(floor).Append(door).ToList();
        var bounds = new Box2i(
            new Vector2i(all.Min(t => t.X), all.Min(t => t.Y)),
            new Vector2i(all.Max(t => t.X) + 1, all.Max(t => t.Y) + 1));
        return new CFDescentHallPlan(floor, walls, door, bounds);
    }

    /// <summary>The level of a floor: the region's for the first, one higher for each floor further down, at most 5.</summary>
    public static int FloorLevel(int regionLevel, int floor)
    {
        return Math.Min(5, Math.Max(1, regionLevel) + floor);
    }

    private static long Distance(Vector2i a, Vector2i b)
    {
        var d = a - b;
        return (long) d.X * d.X + (long) d.Y * d.Y;
    }
}
