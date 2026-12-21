using System.Linq;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Grows a forest (<see cref="CFForestGenerator"/>). Earth ridges wind across it from west to east, two tiles thick,
/// with a cliff face along their south side and a way across every so often: open ground, or a short cliff to climb.
/// Clearings are kept open for camps and lairs. A dirt trail runs from the edge the party comes from to the clearing
/// the dungeon core waits in, winding like a small maze with dead ends off it, so a party that follows it is never
/// lost. Then trees, thick where the noise says thicket and sparse between, and undergrowth. Nothing solid is put
/// where it would cut the forest apart, or on the trail.
/// Pure: the same seed gives the same forest.
/// </summary>
public static class CFForestShaper
{
    /// <summary>How far a ridge may wander north or south of where it started.</summary>
    private const int RidgeWander = 6;

    /// <summary>The fewest tiles a ridge runs straight before it may step north or south.</summary>
    private const int MinRun = 5;

    /// <summary>The chance, after that, that each tile it steps.</summary>
    private const double StepChance = 0.25;

    /// <summary>How many mazes are tried for the trail; the one whose length is nearest the generator's winding is kept.</summary>
    private const int MazeTries = 8;

    /// <param name="facing">
    /// The way the party walks in: the trail starts on the edge facing back along it. North when not given.
    /// </param>
    /// <param name="from">Where the party comes from, such as the landing pad. The trail starts lined up with it.</param>
    /// <param name="throughWay">
    /// For a stage of a mega dungeon: the trail runs on to the far edge, the way out, rather than to a clearing.
    /// </param>
    public static void Shape(
        CFForestGenerator gen,
        IReadOnlyList<CFSiteRoomPrototype> kinds,
        int seed,
        Vector2i middle,
        CFSiteShape shape,
        Vector2i? facing = null,
        Vector2i? from = null,
        bool throughWay = false)
    {
        var random = new System.Random(seed);
        shape.WallIn = false;
        shape.Ground = gen.Ground;

        var half = gen.Size / 2;
        var area = new Box2i(middle - new Vector2i(half, half), middle + new Vector2i(half, half));
        shape.Extent = area;

        var ridge = new HashSet<Vector2i>();
        var climbs = new HashSet<Vector2i>();
        var passes = new HashSet<Vector2i>();
        Ridges(gen, area, random, ridge, climbs, passes);

        var forward = facing ?? new Vector2i(0, 1);
        var clearings = Clearings(gen, area, middle, forward, ridge, climbs, random);

        // The trail cuts its own way through any ridge it meets.
        var trail = new HashSet<Vector2i>();
        if (gen.Trail is { } trailTile)
        {
            Trail(gen, area, middle, forward, from, throughWay, clearings, random, shape, trail);
            ridge.ExceptWith(trail);
            climbs.ExceptWith(trail);
            shape.Trail.UnionWith(trail);
            foreach (var tile in trail)
            {
                shape.Tiles[tile] = trailTile;
            }
        }

        for (var x = area.Left; x < area.Right; x++)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            {
                var tile = new Vector2i(x, y);
                shape.GroundTiles.Add(tile);
                if (ridge.Contains(tile) || climbs.Contains(tile))
                    continue;

                shape.Floor.Add(tile);
                shape.Walkable.Add(tile);
            }
        }

        foreach (var tile in CFSiteTiles.Sorted(ridge))
        {
            shape.Place(tile, gen.RidgeWall, solid: true);
        }

        // A stretch of cliff to climb over: passable, slowly, but nothing is put on it.
        if (gen.Cliff is { } cliff)
        {
            foreach (var tile in CFSiteTiles.Sorted(climbs))
            {
                shape.Crossable.Add(tile);
                shape.Place(tile, cliff, solid: false);
            }
        }
        else
        {
            foreach (var tile in climbs)
            {
                shape.Walkable.Add(tile);
            }
        }

        Faces(gen, shape, ridge, climbs, trail);

        var open = new HashSet<Vector2i>();
        foreach (var (centre, radius) in clearings)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (dx * dx + dy * dy <= radius * radius)
                        open.Add(centre + new Vector2i(dx, dy));
                }
            }
        }

        Trees(gen, shape, area, open, passes, trail, seed, random);
        Undergrowth(gen, shape, area, open, passes, trail, random);

        // The clearings, furnished, and where the encounters wait.
        var hung = new HashSet<Vector2i>();
        foreach (var (centre, radius) in clearings)
        {
            var bounds = new Box2i(centre - new Vector2i(radius, radius), centre + new Vector2i(radius + 1, radius + 1));
            var kind = CFRoomDresser.PickKind(kinds, bounds, random);
            var room = new CFSiteRoom(bounds, kind?.Encounter ?? true)
            {
                Kind = kind?.ID,
                LootCrate = kind?.LootCrate,
            };
            shape.Rooms.Add(room);
            if (kind != null)
                CFRoomDresser.Dress(shape, room, kind, WaysIn(room, trail), hung, random, trail);
        }
    }

    /// <summary>
    /// Ridges across the forest, two tiles thick, wandering a tile north or south now and then. Every so often a few
    /// columns are a way across: the first open, the rest open or a cliff to climb.
    /// </summary>
    private static void Ridges(
        CFForestGenerator gen,
        Box2i area,
        System.Random random,
        HashSet<Vector2i> ridge,
        HashSet<Vector2i> climbs,
        HashSet<Vector2i> passes)
    {
        var count = random.Next(gen.MinRidges, Math.Max(gen.MinRidges, gen.MaxRidges) + 1);
        for (var r = 0; r < count; r++)
        {
            var start = area.Bottom + (r + 1) * area.Height / (count + 1) + random.Next(-3, 4);
            var low = Math.Max(area.Bottom + 3, start - RidgeWander);
            var high = Math.Min(area.Top - 5, start + RidgeWander);
            var y = Math.Clamp(start, low, high);
            var nextPass = area.Left + random.Next(4, Math.Max(5, gen.MinPassGap));
            var passEnd = int.MinValue;
            var climbing = false;
            var first = true;
            var run = 0;

            for (var x = area.Left; x < area.Right; x++)
            {
                if (x == nextPass)
                {
                    passEnd = x + gen.PassWidth;
                    climbing = !first && gen.Cliff != null && random.NextDouble() < gen.ClimbChance;
                    first = false;
                    nextPass = passEnd + random.Next(gen.MinPassGap, gen.MaxPassGap + 1);
                }

                if (x < passEnd)
                {
                    for (var k = -1; k <= 2; k++)
                    {
                        passes.Add(new Vector2i(x, y + k));
                    }

                    if (climbing)
                        climbs.Add(new Vector2i(x, y));

                    continue;
                }

                ridge.Add(new Vector2i(x, y));
                ridge.Add(new Vector2i(x, y + 1));

                // Hold the line a while before stepping, so the cliff runs long and clean.
                run++;
                if (run < MinRun)
                    continue;

                var roll = random.NextDouble();
                var step = roll < StepChance / 2 ? -1 : roll < StepChance ? 1 : 0;
                if (step != 0 && y + step >= low && y + step <= high)
                {
                    y += step;
                    run = 0;
                }
            }
        }
    }

    /// <summary>
    /// The cliff face below each ridge: a piece on the tile south of the ridge's lowest tile, facing south, with an end
    /// piece where a run stops. It stands on the low ground and blocks its north part, so it counts as taken.
    /// </summary>
    private static void Faces(
        CFForestGenerator gen,
        CFSiteShape shape,
        HashSet<Vector2i> ridge,
        HashSet<Vector2i> climbs,
        HashSet<Vector2i> trail)
    {
        if (gen.Cliff is not { } cliff)
            return;

        var faces = new HashSet<Vector2i>();
        foreach (var tile in ridge)
        {
            var below = tile - new Vector2i(0, 1);
            if (!ridge.Contains(below) && !climbs.Contains(below) && !trail.Contains(below) && shape.Walkable.Contains(below))
                faces.Add(below);
        }

        foreach (var tile in CFSiteTiles.Sorted(faces))
        {
            if (!shape.SafeToBlock(tile))
                continue;

            var west = faces.Contains(tile - new Vector2i(1, 0));
            var east = faces.Contains(tile + new Vector2i(1, 0));
            var piece = !west && east && gen.CliffEndLeft is { } left ? left
                : west && !east && gen.CliffEndRight is { } right ? right
                : cliff;

            shape.Walkable.Remove(tile);
            shape.Place(tile, piece, solid: true);
        }
    }

    /// <summary>
    /// Clearings of a few tiles' radius, apart from each other and off the ridges. The first is tried in the far
    /// quarter of the forest, away from the party, so the trail has somewhere deep to lead.
    /// </summary>
    private static List<(Vector2i Centre, int Radius)> Clearings(
        CFForestGenerator gen,
        Box2i area,
        Vector2i middle,
        Vector2i forward,
        HashSet<Vector2i> ridge,
        HashSet<Vector2i> climbs,
        System.Random random)
    {
        var clearings = new List<(Vector2i Centre, int Radius)>();
        var deep = Math.Min(area.Width, area.Height) / 4;
        for (var attempt = 0; attempt < 300 && clearings.Count < gen.Clearings; attempt++)
        {
            var radius = random.Next(gen.MinClearingRadius, gen.MaxClearingRadius + 1);
            var margin = radius + 2;
            if (area.Width <= margin * 2 || area.Height <= margin * 2)
                break;

            var centre = new Vector2i(
                random.Next(area.Left + margin, area.Right - margin),
                random.Next(area.Bottom + margin, area.Top - margin));

            var clear = clearings.Count > 0 || attempt >= 150 || Dot(centre - middle, forward) >= deep;
            foreach (var (other, otherRadius) in clearings)
            {
                var gap = radius + otherRadius + 3;
                if (Math.Abs(other.X - centre.X) < gap && Math.Abs(other.Y - centre.Y) < gap)
                    clear = false;
            }

            for (var dx = -margin; dx <= margin && clear; dx++)
            {
                for (var dy = -margin; dy <= margin && clear; dy++)
                {
                    var tile = centre + new Vector2i(dx, dy);
                    if (ridge.Contains(tile) || climbs.Contains(tile))
                        clear = false;
                }
            }

            if (clear)
                clearings.Add((centre, radius));
        }

        return clearings;
    }

    /// <summary>Trees, thick where the noise is high and sparse elsewhere, never in a clearing or a way across a ridge.</summary>
    private static void Trees(
        CFForestGenerator gen,
        CFSiteShape shape,
        Box2i area,
        HashSet<Vector2i> open,
        HashSet<Vector2i> passes,
        HashSet<Vector2i> trail,
        int seed,
        System.Random random)
    {
        if (gen.Trees.Count == 0)
            return;

        var noise = new FastNoiseLite(seed + 7);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(gen.ThicketFrequency);

        for (var x = area.Left; x < area.Right; x++)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (open.Contains(tile) || passes.Contains(tile) || trail.Contains(tile)
                    || !shape.Walkable.Contains(tile) || shape.Occupied.Contains(tile))
                {
                    continue;
                }

                var density = noise.GetNoise(x, y) > gen.ThicketThreshold ? gen.ThicketDensity : gen.WoodsDensity;
                if (Beside(trail, tile))
                    density = Math.Max(density, gen.TrailHedge);

                if (random.NextDouble() >= density || !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, gen.Trees[random.Next(gen.Trees.Count)], solid: true);
            }
        }
    }

    /// <summary>Undergrowth over the forest floor. Solid things keep out of the clearings and the ways across.</summary>
    private static void Undergrowth(
        CFForestGenerator gen,
        CFSiteShape shape,
        Box2i area,
        HashSet<Vector2i> open,
        HashSet<Vector2i> passes,
        HashSet<Vector2i> trail,
        System.Random random)
    {
        foreach (var scatter in gen.Undergrowth)
        {
            if (scatter.Entities.Count == 0)
                continue;

            for (var x = area.Left; x < area.Right; x++)
            {
                for (var y = area.Bottom; y < area.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (!shape.Walkable.Contains(tile) || shape.Occupied.Contains(tile) || random.NextDouble() >= scatter.Chance)
                        continue;

                    // The trail stays bare: no bush to wade through, nothing to trip on.
                    if (trail.Contains(tile))
                        continue;

                    if (scatter.Solid && (open.Contains(tile) || passes.Contains(tile) || !shape.SafeToBlock(tile)))
                        continue;

                    shape.Place(tile, scatter.Entities[random.Next(scatter.Entities.Count)], scatter.Solid);
                }
            }
        }
    }

    /// <summary>
    /// The trail. Its head is on the near edge, lined up with where the party comes from, and is the entrance. A maze is
    /// cut on a grid of cells over the forest (randomized Prim's, which gives many short dead ends), and the trail follows
    /// the maze's one way from the head's cell to the goal's, with a few of the dead ends beside it. Of several mazes the
    /// one whose way is nearest <see cref="CFForestGenerator.TrailWinding"/> times the straight way is kept, so it never
    /// runs straight at the goal and never wanders the whole forest. The goal is the clearing deepest in, where the core
    /// goes, or for a mega dungeon's stage the far edge, its way out.
    /// </summary>
    private static void Trail(
        CFForestGenerator gen,
        Box2i area,
        Vector2i middle,
        Vector2i forward,
        Vector2i? from,
        bool throughWay,
        List<(Vector2i Centre, int Radius)> clearings,
        System.Random random,
        CFSiteShape shape,
        HashSet<Vector2i> trail)
    {
        var cell = Math.Max(3, gen.TrailCell);
        var columns = Math.Max(1, area.Width / cell);
        var rows = Math.Max(1, area.Height / cell);
        var margin = Math.Min(cell, Math.Min(area.Width, area.Height) / 2 - 1);

        var head = EdgeTile(area, -forward, Across(from ?? middle, forward), margin);
        shape.Entrance = head;

        Vector2i goal;
        var goalRadius = -1;
        if (throughWay)
        {
            var spread = Math.Min(area.Width, area.Height) / 6;
            goal = EdgeTile(area, forward, Across(middle, forward) + random.Next(-spread, spread + 1), margin);
            shape.Exit = goal;
        }
        else if (clearings.Count > 0)
        {
            var best = clearings[0];
            foreach (var clearing in clearings)
            {
                if (Dot(clearing.Centre - head, forward) > Dot(best.Centre - head, forward))
                    best = clearing;
            }

            goal = best.Centre;
            goalRadius = best.Radius;
            shape.Goal = goal;
        }
        else
        {
            goal = EdgeTile(area, forward, Across(middle, forward), margin) - forward * margin;
            shape.Goal = goal;
        }

        // Where each cell's part of the trail bends, a little off the cell's middle so the turns are not all in a grid.
        var jitter = cell / 4;
        var bends = new Dictionary<Vector2i, Vector2i>();
        for (var i = 0; i < columns; i++)
        {
            for (var j = 0; j < rows; j++)
            {
                bends[new Vector2i(i, j)] = new Vector2i(
                    area.Left + i * cell + cell / 2 + random.Next(-jitter, jitter + 1),
                    area.Bottom + j * cell + cell / 2 + random.Next(-jitter, jitter + 1));
            }
        }

        var start = CellOf(area, cell, columns, rows, head);
        var end = CellOf(area, cell, columns, rows, goal);
        var straight = Math.Abs(end.X - start.X) + Math.Abs(end.Y - start.Y);
        var wanted = gen.TrailWinding * straight;

        Dictionary<Vector2i, List<Vector2i>>? maze = null;
        List<Vector2i>? way = null;
        for (var attempt = 0; attempt < MazeTries; attempt++)
        {
            var tried = Maze(columns, rows, start, random);
            var path = WayThrough(tried, start, end);
            if (way == null || Math.Abs(path.Count - 1 - wanted) < Math.Abs(way.Count - 1 - wanted))
            {
                maze = tried;
                way = path;
            }
        }

        // The way from the head's cell to the goal's.
        var stretches = new List<(Vector2i From, Vector2i To)>();
        for (var i = 1; i < way!.Count; i++)
        {
            stretches.Add((way[i - 1], way[i]));
        }

        // Dead ends: off a cell along the way, into the maze beside it, a few cells and no further.
        var onWay = new HashSet<Vector2i>(way);
        foreach (var here in way)
        {
            if (here == end || random.NextDouble() >= gen.TrailBranchChance)
                continue;

            var off = maze![here].Where(c => !onWay.Contains(c)).ToList();
            if (off.Count == 0)
                continue;

            var previous = here;
            var next = off[random.Next(off.Count)];
            for (var length = 0; length < gen.TrailBranchLength; length++)
            {
                stretches.Add((previous, next));
                var onward = maze[next].Where(c => c != previous).ToList();
                if (onward.Count == 0)
                    break;

                previous = next;
                next = onward[random.Next(onward.Count)];
            }
        }

        // In from the edge first, then across to the first bend.
        Carve(gen, area, head, bends[start], forward.X != 0, trail);
        foreach (var (a, b) in stretches)
        {
            Carve(gen, area, bends[a], bends[b], random.Next(2) == 0, trail);
        }

        // From the last bend to the goal: on to the edge for a way out, or into the clearing's rim and no further, so
        // its floor is left to what furnishes it.
        var last = new HashSet<Vector2i>();
        Carve(gen, area, bends[end], goal, forward.X == 0, last);
        if (goalRadius >= 0)
        {
            var inner = Math.Max(0, goalRadius - 1);
            last.RemoveWhere(t => (t.X - goal.X) * (t.X - goal.X) + (t.Y - goal.Y) * (t.Y - goal.Y) <= inner * inner);
        }

        trail.UnionWith(last);
    }

    /// <summary>
    /// A maze over the cells, as the cells each one leads to: a tree, so there is one way between any two. Grown from
    /// <paramref name="start"/> by randomized Prim's: each step joins a random cell beside the maze to it.
    /// </summary>
    private static Dictionary<Vector2i, List<Vector2i>> Maze(int columns, int rows, Vector2i start, System.Random random)
    {
        var links = new Dictionary<Vector2i, List<Vector2i>> { [start] = new() };
        var frontier = new List<(Vector2i From, Vector2i To)>();
        Grow(start);

        while (frontier.Count > 0)
        {
            var k = random.Next(frontier.Count);
            var (a, b) = frontier[k];
            frontier[k] = frontier[^1];
            frontier.RemoveAt(frontier.Count - 1);
            if (links.ContainsKey(b))
                continue;

            links[a].Add(b);
            links[b] = new List<Vector2i> { a };
            Grow(b);
        }

        return links;

        void Grow(Vector2i cell)
        {
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = cell + step;
                if (next.X >= 0 && next.Y >= 0 && next.X < columns && next.Y < rows && !links.ContainsKey(next))
                    frontier.Add((cell, next));
            }
        }
    }

    /// <summary>The maze's one way from <paramref name="start"/> to <paramref name="end"/>, both included.</summary>
    private static List<Vector2i> WayThrough(Dictionary<Vector2i, List<Vector2i>> maze, Vector2i start, Vector2i end)
    {
        var came = new Dictionary<Vector2i, Vector2i> { [start] = start };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        while (open.TryDequeue(out var cell) && cell != end)
        {
            foreach (var next in maze[cell])
            {
                if (came.TryAdd(next, cell))
                    open.Enqueue(next);
            }
        }

        var way = new List<Vector2i> { end };
        while (way[^1] != start)
        {
            way.Add(came[way[^1]]);
        }

        way.Reverse();
        return way;
    }

    /// <summary>
    /// A stretch of trail from <paramref name="a"/> to <paramref name="b"/>: straight along one axis, then the other,
    /// <see cref="CFForestGenerator.TrailWidth"/> tiles wide and never outside the forest.
    /// </summary>
    private static void Carve(CFForestGenerator gen, Box2i area, Vector2i a, Vector2i b, bool xFirst, HashSet<Vector2i> into)
    {
        var corner = xFirst ? new Vector2i(b.X, a.Y) : new Vector2i(a.X, b.Y);
        Line(gen, area, a, corner, into);
        Line(gen, area, corner, b, into);
    }

    private static void Line(CFForestGenerator gen, Box2i area, Vector2i a, Vector2i b, HashSet<Vector2i> into)
    {
        var step = new Vector2i(Math.Sign(b.X - a.X), Math.Sign(b.Y - a.Y));
        var width = Math.Max(1, gen.TrailWidth);
        var point = a;
        while (true)
        {
            for (var dx = 0; dx < width; dx++)
            {
                for (var dy = 0; dy < width; dy++)
                {
                    var tile = point + new Vector2i(dx, dy);
                    if (tile.X >= area.Left && tile.X < area.Right && tile.Y >= area.Bottom && tile.Y < area.Top)
                        into.Add(tile);
                }
            }

            if (point == b)
                break;

            point += step;
        }
    }

    /// <summary>The tile on the forest's edge on the <paramref name="side"/> side, at <paramref name="across"/> along it.</summary>
    private static Vector2i EdgeTile(Box2i area, Vector2i side, int across, int margin)
    {
        if (side.X != 0)
        {
            var y = Math.Clamp(across, area.Bottom + margin, area.Top - 1 - margin);
            return new Vector2i(side.X > 0 ? area.Right - 1 : area.Left, y);
        }

        var x = Math.Clamp(across, area.Left + margin, area.Right - 1 - margin);
        return new Vector2i(x, side.Y > 0 ? area.Top - 1 : area.Bottom);
    }

    /// <summary>A point's place across the way <paramref name="forward"/> runs.</summary>
    private static int Across(Vector2i point, Vector2i forward)
    {
        return forward.X != 0 ? point.Y : point.X;
    }

    private static Vector2i CellOf(Box2i area, int cell, int columns, int rows, Vector2i tile)
    {
        return new Vector2i(
            Math.Clamp((tile.X - area.Left) / cell, 0, columns - 1),
            Math.Clamp((tile.Y - area.Bottom) / cell, 0, rows - 1));
    }

    /// <summary>Where the trail comes into a clearing, kept clear of its furniture.</summary>
    private static HashSet<Vector2i> WaysIn(CFSiteRoom room, HashSet<Vector2i> trail)
    {
        var ways = new HashSet<Vector2i>();
        foreach (var tile in trail)
        {
            if (!room.Contains(tile))
                continue;

            foreach (var step in CFSiteTiles.Cardinal)
            {
                if (!room.Contains(tile + step) && trail.Contains(tile + step))
                    ways.Add(tile);
            }
        }

        return ways;
    }

    /// <summary>Whether a tile is next to the trail, corners included.</summary>
    private static bool Beside(HashSet<Vector2i> trail, Vector2i tile)
    {
        foreach (var offset in CFSiteTiles.Ring)
        {
            if (trail.Contains(tile + offset))
                return true;
        }

        return false;
    }

    private static int Dot(Vector2i a, Vector2i b)
    {
        return a.X * b.X + a.Y * b.Y;
    }
}
