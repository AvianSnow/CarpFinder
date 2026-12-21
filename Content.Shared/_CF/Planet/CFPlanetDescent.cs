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
    /// the stair, so the surface asks nothing. With <paramref name="avoid"/>, a stair whose building of
    /// <paramref name="kind"/> would cover any of those tiles is passed over. Null when the floor has no two free tiles
    /// in a line, or none clear.
    /// </summary>
    public static CFDescentStair? FindEntry(IReadOnlySet<Vector2i> floor, Vector2i middle, Vector2i? toward = null,
        CFDescentHall kind = CFDescentHall.Mausoleum, IReadOnlySet<Vector2i>? avoid = null)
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

                if (avoid != null && Covers(stair, kind, avoid))
                    continue;

                best = stair;
                bestScore = (facing, distance);
            }
        }

        return best;
    }

    /// <summary>
    /// Where to put the middle of a floor's landing (<see cref="CFLairShaper.LandingCentre"/>) under
    /// <paramref name="upper"/>, the free tiles of the floor above: a tile with free tiles either side of it one way or
    /// the other, so a stair through it has room above for its opening and its arrival, nearest
    /// <paramref name="target"/>. A landing round it then has room below for the stair's foot whichever way it climbs.
    /// Null when the floor above has no three free tiles in a line.
    /// </summary>
    public static Vector2i? FindLanding(IReadOnlySet<Vector2i> upper, Vector2i target)
    {
        return FindLanding(upper, target, null, 0);
    }

    /// <summary>
    /// As <see cref="FindLanding(IReadOnlySet{Vector2i},Vector2i)"/>, for a floor with side chambers a stair comes down
    /// into as well (<paramref name="sides"/>, each its tiles from the landing's own): of the places for the landing no
    /// more than <paramref name="search"/> tiles further from the target than the nearest, the one with room above for a
    /// stair into the most chambers, then the nearest.
    /// </summary>
    public static Vector2i? FindLanding(IReadOnlySet<Vector2i> upper, Vector2i target,
        IReadOnlyList<IReadOnlySet<Vector2i>>? sides, int search)
    {
        if (FindNearestLanding(upper, target) is not { } nearest)
            return null;

        if (sides == null || sides.Count == 0 || search <= 0)
            return nearest;

        var most = (nearest - target).Length + search;
        var best = nearest;
        var bestCount = -1;
        foreach (var tile in upper
                     .Where(t => (t - target).Length <= most)
                     .OrderBy(t => Distance(t, target)).ThenBy(t => t.X).ThenBy(t => t.Y))
        {
            if (!Ways.Any(way => upper.Contains(tile + way) && upper.Contains(tile - way)))
                continue;

            var count = sides.Count(side => HasStair(upper, side, tile));
            if (count <= bestCount)
                continue;

            best = tile;
            bestCount = count;
            if (count == sides.Count)
                break;
        }

        return best;
    }

    /// <summary>Whether a stair fits from some tile of <paramref name="side"/>, moved by <paramref name="by"/>, up to <paramref name="upper"/>.</summary>
    private static bool HasStair(IReadOnlySet<Vector2i> upper, IReadOnlySet<Vector2i> side, Vector2i by)
    {
        foreach (var tile in side)
        {
            var at = tile + by;
            if (!upper.Contains(at))
                continue;

            foreach (var way in Ways)
            {
                if (side.Contains(tile - way) && upper.Contains(at - way) && upper.Contains(at + way))
                    return true;
            }
        }

        return false;
    }

    private static Vector2i? FindNearestLanding(IReadOnlySet<Vector2i> upper, Vector2i target)
    {
        Vector2i? best = null;
        var bestDistance = long.MaxValue;
        foreach (var tile in upper.OrderBy(t => t.X).ThenBy(t => t.Y))
        {
            var distance = Distance(tile, target);
            if (distance >= bestDistance)
                continue;

            if (!Ways.Any(way => upper.Contains(tile + way) && upper.Contains(tile - way)))
                continue;

            best = tile;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>
    /// The stair up from the first floor to a building of <paramref name="kind"/> that must stand on
    /// <paramref name="ground"/>, such as a cave's mouth in a forest: the stair on a tile of both the floor and the
    /// ground, the tile outside the door on the ground, no tile of the building's box in <paramref name="avoid"/> (what
    /// stands there, a trail), and the building's walls leaving the tile outside its door reachable over the ground from
    /// <paramref name="from"/>. Of those, the one with the fewest of its tiles off the ground, then the one whose door
    /// opens nearest <paramref name="target"/>; only the best <paramref name="tries"/> are walked. With
    /// <paramref name="within"/>, only a door that opens that close to the target counts. Null when none fits.
    /// </summary>
    /// <remarks>
    /// The ground is flooded once from <paramref name="from"/>: a door whose outside that flood does not reach is never
    /// reached with a building in the way either, so only the few left are walked again round their building. The
    /// building's box is read tile by tile, never built, until one is walked.
    /// </remarks>
    public static CFDescentStair? FindMouth(IReadOnlySet<Vector2i> floor, IReadOnlySet<Vector2i> ground, Vector2i from,
        CFDescentHall kind, Vector2i target, IReadOnlySet<Vector2i>? avoid = null, int tries = 40, float? within = null)
    {
        if (!ground.Contains(from))
            return null;

        var reach = Flood(ground, from);
        var (half, length) = Size(kind);
        var withinSquared = within is { } most ? (long) (most * most) : long.MaxValue;
        // The tile outside the door is at most this far from the stair, so a stair further than this from the target
        // has its door too far as well.
        var nearSquared = within is { } near ? (long) Math.Ceiling((near + length) * (near + length)) : long.MaxValue;
        var candidates = new List<(CFDescentStair Stair, int Off, long Distance)>();
        foreach (var tile in floor)
        {
            if (!ground.Contains(tile) || Distance(tile, target) > nearSquared)
                continue;

            foreach (var way in Ways)
            {
                var stair = new CFDescentStair(tile, way);
                var outside = tile + way * length;
                if (!floor.Contains(stair.Approach) || !reach.Contains(outside))
                    continue;

                var distance = Distance(outside, target);
                if (distance > withinSquared)
                    continue;

                // The building fills a box: its walls, its floor and its door.
                var across = new Vector2i(way.Y, -way.X);
                var off = 0;
                var blocked = false;
                for (var a = -2; a <= length - 1 && !blocked; a++)
                {
                    for (var p = -half - 1; p <= half + 1; p++)
                    {
                        var at = tile + way * a + across * p;
                        if (avoid != null && avoid.Contains(at))
                        {
                            blocked = true;
                            break;
                        }

                        if (!ground.Contains(at))
                            off++;
                    }
                }

                if (!blocked)
                    candidates.Add((stair, off, distance));
            }
        }

        foreach (var (stair, _, _) in candidates
                     .OrderBy(c => c.Off)
                     .ThenBy(c => c.Distance)
                     .ThenBy(c => c.Stair.Tile.X)
                     .ThenBy(c => c.Stair.Tile.Y)
                     .ThenBy(c => c.Stair.Climb.X)
                     .ThenBy(c => c.Stair.Climb.Y)
                     .Take(tries))
        {
            if (Reachable(ground, from, stair, kind))
                return stair;
        }

        return null;
    }

    /// <summary>
    /// The tiles to clear so a building of <paramref name="kind"/> round <paramref name="stair"/>, set among things that
    /// can be cleared (a forest's trees), is reached: the shortest way over <paramref name="open"/>, the walkable ground
    /// and what can be cleared, from the tile outside its door to the <paramref name="walkable"/> ground reached from
    /// <paramref name="from"/>, never through the building. Only the tiles of it that are not walkable already. Null
    /// when there is no such way.
    /// </summary>
    public static List<Vector2i>? CutPath(IReadOnlySet<Vector2i> walkable, IReadOnlySet<Vector2i> open, Vector2i from,
        CFDescentStair stair, CFDescentHall kind)
    {
        var reach = Flood(walkable, from);
        var hall = Hall(stair, kind);
        var outside = hall.Door + stair.Climb;
        if (!open.Contains(outside) && !walkable.Contains(outside))
            return null;

        var came = new Dictionary<Vector2i, Vector2i> { [outside] = outside };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(outside);
        while (queue.TryDequeue(out var tile))
        {
            if (reach.Contains(tile))
            {
                var cut = new List<Vector2i>();
                for (var at = tile; ; at = came[at])
                {
                    if (!walkable.Contains(at))
                        cut.Add(at);

                    if (at == outside)
                        break;
                }

                return cut;
            }

            foreach (var way in Ways)
            {
                var next = tile + way;
                if (came.ContainsKey(next) || !open.Contains(next) && !walkable.Contains(next) ||
                    hall.Floor.Contains(next) || hall.Walls.Contains(next) || next == hall.Door)
                {
                    continue;
                }

                came[next] = tile;
                queue.Enqueue(next);
            }
        }

        return null;
    }

    /// <summary>Every tile of <paramref name="ground"/> reached from <paramref name="from"/>, by steps north, east, south and west.</summary>
    private static HashSet<Vector2i> Flood(IReadOnlySet<Vector2i> ground, Vector2i from)
    {
        var seen = new HashSet<Vector2i> { from };
        var open = new Queue<Vector2i>();
        open.Enqueue(from);
        while (open.TryDequeue(out var tile))
        {
            foreach (var way in Ways)
            {
                var next = tile + way;
                if (ground.Contains(next) && seen.Add(next))
                    open.Enqueue(next);
            }
        }

        return seen;
    }

    /// <summary>
    /// Whether the tile outside the door of a building of <paramref name="kind"/> over <paramref name="stair"/> is reached
    /// over <paramref name="ground"/> from <paramref name="from"/>, round the building.
    /// </summary>
    public static bool Reachable(IReadOnlySet<Vector2i> ground, Vector2i from, CFDescentStair stair, CFDescentHall kind)
    {
        var hall = Hall(stair, kind);
        var to = hall.Door + stair.Climb;
        bool Open(Vector2i tile) => ground.Contains(tile) && !hall.Walls.Contains(tile) && !hall.Floor.Contains(tile);

        if (!Open(from))
            return false;

        var seen = new HashSet<Vector2i> { from };
        var open = new Queue<Vector2i>();
        open.Enqueue(from);
        while (open.TryDequeue(out var tile))
        {
            if (tile == to)
                return true;

            foreach (var way in Ways)
            {
                var next = tile + way;
                if (Open(next) && seen.Add(next))
                    open.Enqueue(next);
            }
        }

        return false;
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

    /// <summary>How far apart, at the least, the stairs between two floors stand when there are several.</summary>
    public const float StairSpread = 12f;

    /// <summary>How near another, at the nearest, a building over a way down from the ground may stand, where there is no room further off.</summary>
    public const int MouthSpreadLeast = 8;

    /// <summary>
    /// Up to <paramref name="count"/> stairs from <paramref name="lower"/> up to <paramref name="upper"/>, so there is
    /// more than one way down: the first as <see cref="FindStair"/> gives it, farthest from <paramref name="avoid"/>, and
    /// each next the one farthest from all picked so far, none nearer another than <see cref="StairSpread"/>. Fewer
    /// when only fewer fit.
    /// </summary>
    public static List<CFDescentStair> FindStairs(IReadOnlySet<Vector2i> upper, IReadOnlySet<Vector2i> lower, Vector2i avoid, int count)
    {
        var picked = new List<CFDescentStair>();
        if (count <= 0 || FindStair(upper, lower, avoid) is not { } first)
            return picked;

        picked.Add(first);
        if (count == 1)
            return picked;

        var fitting = new List<CFDescentStair>();
        foreach (var tile in lower.OrderBy(t => t.X).ThenBy(t => t.Y))
        {
            if (!upper.Contains(tile))
                continue;

            foreach (var way in Ways)
            {
                var stair = new CFDescentStair(tile, way);
                if (Fits(stair, upper, lower))
                {
                    fitting.Add(stair);
                    break;
                }
            }
        }

        var spread = (long) (StairSpread * StairSpread);
        while (picked.Count < count)
        {
            CFDescentStair? best = null;
            var bestDistance = spread - 1;
            foreach (var stair in fitting)
            {
                var nearest = long.MaxValue;
                foreach (var other in picked)
                {
                    nearest = Math.Min(nearest, Distance(stair.Tile, other.Tile));
                }

                if (nearest <= bestDistance)
                    continue;

                best = stair;
                bestDistance = nearest;
            }

            if (best is not { } next)
                break;

            picked.Add(next);
        }

        return picked;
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
        var (half, length) = Size(kind);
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

    /// <summary>Whether any tile of the box a building of <paramref name="kind"/> round <paramref name="stair"/> fills is in <paramref name="tiles"/>.</summary>
    private static bool Covers(CFDescentStair stair, CFDescentHall kind, IReadOnlySet<Vector2i> tiles)
    {
        var (half, length) = Size(kind);
        var across = new Vector2i(stair.Climb.Y, -stair.Climb.X);
        for (var a = -2; a <= length - 1; a++)
        {
            for (var p = -half - 1; p <= half + 1; p++)
            {
                if (tiles.Contains(stair.Tile + stair.Climb * a + across * p))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// How wide a building of <paramref name="kind"/> is inside either side of its stair, and how far its door stands
    /// along the climb from the stair.
    /// </summary>
    private static (int Half, int Length) Size(CFDescentHall kind)
    {
        return kind switch
        {
            CFDescentHall.Mausoleum or CFDescentHall.CaveMouth => (1, 4),
            CFDescentHall.Chapel => (2, 5),
            _ => (3, 6),
        };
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
