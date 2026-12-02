using System.Linq;
using Robust.Shared.Noise;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Turns a rough blob of floor into a natural cave (<see cref="CFCaveGenerator"/>): cellular automata round its walls,
/// noise gathers pools of water, a chasm may cut across with bridges over it, and rock, stalagmites, crystals,
/// mushrooms and webs are set where each belongs. Pure: the same blob and seed always give the same cave.
/// </summary>
/// <remarks>
/// The smoothing is the usual "4-5 rule" for cave maps (a tile turns to rock with five or more rock neighbours).
/// </remarks>
public static class CFCaveShaper
{
    /// <summary>Parts a chasm cuts off that are smaller than this become chasm too, rather than get a bridge.</summary>
    private const int SmallestBridgedPart = 16;

    /// <summary>Pools smaller than this dry up, so the cave has no lone puddles.</summary>
    private const int SmallestPool = 4;

    private static readonly Vector2i[] Cardinal = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>The eight neighbours in order round the tile, so each is beside the next.</summary>
    private static readonly Vector2i[] Ring =
    {
        new(0, 1), new(1, 1), new(1, 0), new(1, -1), new(0, -1), new(-1, -1), new(-1, 0), new(-1, 1),
    };

    public static void Shape(CFCaveGenerator cave, IEnumerable<Vector2i> blob, int seed, CFSiteShape shape)
    {
        var random = new System.Random(seed);
        var laid = new HashSet<Vector2i>(blob);
        var floor = Largest(Smooth(laid, cave.SmoothPasses));
        if (floor.Count == 0)
            return;

        shape.Floor.UnionWith(floor);
        Enclosed(floor, shape.Rock);
        foreach (var tile in laid)
        {
            if (!floor.Contains(tile) && !shape.Rock.Contains(tile))
                shape.Cleared.Add(tile);
        }

        LayFloor(cave, floor, seed, shape);

        var water = cave.Water != null ? Pools(cave, floor, seed) : new HashSet<Vector2i>();
        var chasm = new HashSet<Vector2i>();
        var bridges = new List<(Vector2i Tile, bool NorthSouth)>();
        if (cave.Chasm != null && random.NextDouble() < cave.ChasmChance)
            TryChasm(cave, floor, random, chasm, bridges);

        water.ExceptWith(chasm);
        foreach (var tile in Sorted(floor))
        {
            if (!water.Contains(tile) && !chasm.Contains(tile))
                shape.Walkable.Add(tile);
        }

        foreach (var tile in Sorted(water))
        {
            shape.Crossable.Add(tile);
            shape.Place(tile, cave.Water!.Value, solid: false);
        }

        foreach (var tile in Sorted(chasm))
        {
            shape.Place(tile, cave.Chasm!.Value, solid: false);
        }

        foreach (var (tile, northSouth) in bridges)
        {
            shape.Crossable.Add(tile);
            shape.Place(tile, cave.Bridge, solid: false, northSouth ? Angle.FromDegrees(90) : Angle.Zero);
        }

        Dress(cave, shape, floor, water, random);
        Ore(cave, floor, random, shape);
    }

    /// <summary>Rounds a blob off with cellular automata. Nothing opens outside the blob's own bounds.</summary>
    public static HashSet<Vector2i> Smooth(IEnumerable<Vector2i> blob, int passes)
    {
        var open = new HashSet<Vector2i>(blob);
        if (open.Count == 0 || passes <= 0)
            return open;

        var (min, max) = Bounds(open);
        for (var pass = 0; pass < passes; pass++)
        {
            var next = new HashSet<Vector2i>();
            for (var x = min.X; x <= max.X; x++)
            {
                for (var y = min.Y; y <= max.Y; y++)
                {
                    var tile = new Vector2i(x, y);
                    var rock = 0;
                    foreach (var offset in Ring)
                    {
                        if (!open.Contains(tile + offset))
                            rock++;
                    }

                    if (rock <= 3 || rock == 4 && open.Contains(tile))
                        next.Add(tile);
                }
            }

            open = next;
        }

        return open;
    }

    /// <summary>
    /// Adds every tile that is not floor and cannot reach past the floor's bounds without crossing it: the holes the
    /// floor goes round.
    /// </summary>
    public static void Enclosed(HashSet<Vector2i> floor, HashSet<Vector2i> enclosed)
    {
        var (min, max) = Bounds(floor);
        min -= Vector2i.One;
        max += Vector2i.One;

        var outside = new HashSet<Vector2i>();
        var open = new Queue<Vector2i>();
        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                if (x != min.X && x != max.X && y != min.Y && y != max.Y)
                    continue;

                var tile = new Vector2i(x, y);
                if (!floor.Contains(tile) && outside.Add(tile))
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

                if (!floor.Contains(next) && outside.Add(next))
                    open.Enqueue(next);
            }
        }

        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var tile = new Vector2i(x, y);
                if (!floor.Contains(tile) && !outside.Contains(tile))
                    enclosed.Add(tile);
            }
        }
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

    private static void LayFloor(CFCaveGenerator cave, HashSet<Vector2i> floor, int seed, CFSiteShape shape)
    {
        var noise = new FastNoiseLite(seed);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(0.08f);

        foreach (var tile in floor)
        {
            shape.Tiles[tile] = cave.PatchFloor is { } patch && noise.GetNoise(tile.X, tile.Y) > cave.PatchThreshold
                ? patch
                : cave.Floor;
        }
    }

    /// <summary>Floor where the noise is high, raised until the pools fit their share, without lone puddles.</summary>
    private static HashSet<Vector2i> Pools(CFCaveGenerator cave, HashSet<Vector2i> floor, int seed)
    {
        var noise = new FastNoiseLite(seed + 101);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(cave.WaterFrequency);

        var values = new Dictionary<Vector2i, float>(floor.Count);
        foreach (var tile in floor)
        {
            values[tile] = noise.GetNoise(tile.X, tile.Y);
        }

        var most = (int) (floor.Count * cave.MaxWaterShare);
        var threshold = cave.WaterThreshold;
        HashSet<Vector2i> water;
        do
        {
            var above = threshold;
            water = values.Where(v => v.Value > above).Select(v => v.Key).ToHashSet();
            threshold += 0.05f;
        }
        while (water.Count > most && threshold < 1f);

        var pools = new HashSet<Vector2i>();
        foreach (var pool in Parts(water))
        {
            if (pool.Count >= SmallestPool)
                pools.UnionWith(pool);
        }

        return pools;
    }

    /// <summary>
    /// Cuts a winding chasm across the cave and bridges every part it cuts off back to the largest, at the shortest
    /// straight crossing. Gives up after a few tries if some part cannot be reached by a bridge short enough.
    /// </summary>
    private static bool TryChasm(
        CFCaveGenerator cave,
        HashSet<Vector2i> floor,
        System.Random random,
        HashSet<Vector2i> chasm,
        List<(Vector2i Tile, bool NorthSouth)> bridges)
    {
        var (min, max) = Bounds(floor);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var cut = Cut(cave, floor, min, max, random);
            if (cut.Count < 8)
                continue;

            var rest = new HashSet<Vector2i>(floor);
            rest.ExceptWith(cut);
            var parts = Parts(rest);
            if (parts.Count == 0)
                continue;

            parts.Sort((a, b) => b.Count.CompareTo(a.Count));
            var connected = new HashSet<Vector2i>(parts[0]);
            var drop = new HashSet<Vector2i>(cut);
            var pending = new List<HashSet<Vector2i>>();
            foreach (var part in parts.Skip(1))
            {
                if (part.Count < SmallestBridgedPart)
                    drop.UnionWith(part);
                else
                    pending.Add(part);
            }

            var built = new List<(Vector2i Tile, bool NorthSouth)>();
            while (pending.Count > 0)
            {
                var best = BestBridge(cave, pending, connected, drop);
                if (best == null)
                    break;

                var (part, span, northSouth) = best.Value;
                foreach (var tile in span)
                {
                    built.Add((tile, northSouth));
                }

                connected.UnionWith(part);
                connected.UnionWith(span);
                pending.Remove(part);
            }

            if (pending.Count > 0)
                continue;

            chasm.UnionWith(drop);
            bridges.AddRange(built);
            return true;
        }

        return false;
    }

    /// <summary>A random walk across the cave, a few tiles wide, kept off its outer quarters so it crosses the middle.</summary>
    private static HashSet<Vector2i> Cut(CFCaveGenerator cave, HashSet<Vector2i> floor, Vector2i min, Vector2i max, System.Random random)
    {
        var alongX = random.Next(2) == 0;
        var width = cave.ChasmWidth + random.Next(2);
        var (start, end) = alongX ? (min.X, max.X) : (min.Y, max.Y);
        var (sideMin, sideMax) = alongX ? (min.Y, max.Y) : (min.X, max.X);
        var low = sideMin + (sideMax - sideMin) / 4;
        var high = Math.Max(low, sideMax - (sideMax - sideMin) / 4 - width + 1);
        var side = random.Next(low, high + 1);

        var cut = new HashSet<Vector2i>();
        for (var along = start; along <= end; along++)
        {
            for (var k = 0; k < width; k++)
            {
                var tile = alongX ? new Vector2i(along, side + k) : new Vector2i(side + k, along);
                if (floor.Contains(tile))
                    cut.Add(tile);
            }

            var roll = random.NextDouble();
            if (roll < 0.25)
                side--;
            else if (roll < 0.5)
                side++;

            side = Math.Clamp(side, low, high);
        }

        return cut;
    }

    /// <summary>
    /// The shortest straight run of chasm, at most <see cref="CFCaveGenerator.MaxBridge"/> long, from a part still
    /// cut off to floor already joined up.
    /// </summary>
    private static (HashSet<Vector2i> Part, List<Vector2i> Span, bool NorthSouth)? BestBridge(
        CFCaveGenerator cave,
        List<HashSet<Vector2i>> pending,
        HashSet<Vector2i> connected,
        HashSet<Vector2i> chasm)
    {
        (HashSet<Vector2i> Part, List<Vector2i> Span, bool NorthSouth)? best = null;
        foreach (var part in pending)
        {
            foreach (var tile in Sorted(part))
            {
                foreach (var step in Cardinal)
                {
                    var span = new List<Vector2i>();
                    for (var k = 1; k <= cave.MaxBridge + 1; k++)
                    {
                        var next = tile + step * k;
                        if (chasm.Contains(next))
                        {
                            span.Add(next);
                            continue;
                        }

                        if (span.Count > 0 && span.Count <= cave.MaxBridge && connected.Contains(next)
                            && (best == null || span.Count < best.Value.Span.Count))
                        {
                            best = (part, new List<Vector2i>(span), step.Y != 0);
                        }

                        break;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Sets each dressing where it belongs, at its chance. A solid one only goes where every tile around it stays
    /// joined to the others, so no passage is closed and the cave stays in one piece.
    /// </summary>
    private static void Dress(CFCaveGenerator cave, CFSiteShape shape, HashSet<Vector2i> floor, HashSet<Vector2i> water, System.Random random)
    {
        if (cave.Dressing.Count == 0)
            return;

        var rockDistance = DistanceFrom(floor, tile => !floor.Contains(tile) || !shape.Walkable.Contains(tile) && !water.Contains(tile));
        var waterDistance = DistanceFrom(floor, water.Contains);
        var dressed = new HashSet<Vector2i>();
        var walkable = Sorted(shape.Walkable);

        foreach (var dressing in cave.Dressing)
        {
            if (dressing.Entities.Count == 0)
                continue;

            var candidates = dressing.Near == CFCaveSpot.Water ? Sorted(water) : walkable;
            foreach (var tile in candidates)
            {
                if (dressed.Contains(tile) || shape.Occupied.Contains(tile) || shape.Crossable.Contains(tile) && dressing.Near != CFCaveSpot.Water)
                    continue;

                var fits = dressing.Near switch
                {
                    CFCaveSpot.Wall => rockDistance.GetValueOrDefault(tile) == 1,
                    CFCaveSpot.Open => rockDistance.GetValueOrDefault(tile) >= 3 && waterDistance.GetValueOrDefault(tile, int.MaxValue) >= 3,
                    CFCaveSpot.Narrow => Narrow(tile, shape),
                    CFCaveSpot.Shore => waterDistance.GetValueOrDefault(tile, int.MaxValue) == 1,
                    CFCaveSpot.Water => water.Contains(tile),
                    _ => false,
                };

                if (!fits || random.NextDouble() >= dressing.Chance)
                    continue;

                if (dressing.Solid && !SafeToBlock(tile, shape))
                    continue;

                dressed.Add(tile);
                shape.Place(tile, dressing.Entities[random.Next(dressing.Entities.Count)], dressing.Solid);
            }
        }
    }

    /// <summary>How many steps, counting diagonals, each floor tile is from the nearest tile <paramref name="source"/> picks.</summary>
    private static Dictionary<Vector2i, int> DistanceFrom(HashSet<Vector2i> floor, Func<Vector2i, bool> source)
    {
        var distance = new Dictionary<Vector2i, int>();
        var open = new Queue<Vector2i>();
        foreach (var tile in floor)
        {
            if (source(tile))
                continue;

            foreach (var offset in Ring)
            {
                if (source(tile + offset))
                {
                    distance[tile] = 1;
                    open.Enqueue(tile);
                    break;
                }
            }
        }

        while (open.TryDequeue(out var tile))
        {
            foreach (var offset in Ring)
            {
                var next = tile + offset;
                if (floor.Contains(next) && !source(next) && distance.TryAdd(next, distance[tile] + 1))
                    open.Enqueue(next);
            }
        }

        return distance;
    }

    /// <summary>A tile in a passage one or two tiles wide, across or along.</summary>
    private static bool Narrow(Vector2i tile, CFSiteShape shape)
    {
        return Span(tile, new Vector2i(1, 0), shape) <= 2 || Span(tile, new Vector2i(0, 1), shape) <= 2;
    }

    /// <summary>How many open tiles in a row pass through <paramref name="tile"/> along <paramref name="axis"/>, up to 3.</summary>
    private static int Span(Vector2i tile, Vector2i axis, CFSiteShape shape)
    {
        var count = 1;
        for (var k = 1; k <= 2 && Open(tile + axis * k, shape); k++)
        {
            count++;
        }

        for (var k = 1; k <= 2 && Open(tile - axis * k, shape); k++)
        {
            count++;
        }

        return count;
    }

    private static bool Open(Vector2i tile, CFSiteShape shape)
    {
        return (shape.Walkable.Contains(tile) || shape.Crossable.Contains(tile)) && !shape.Occupied.Contains(tile);
    }

    /// <summary>
    /// Whether something solid on <paramref name="tile"/> leaves the open tiles around it joined round the ring,
    /// so nothing that could be walked past before is cut off by it.
    /// </summary>
    public static bool SafeToBlock(Vector2i tile, CFSiteShape shape)
    {
        if (!shape.Walkable.Contains(tile))
            return false;

        var runs = 0;
        var any = false;
        for (var i = 0; i < Ring.Length; i++)
        {
            var here = Open(tile + Ring[i], shape);
            var before = Open(tile + Ring[(i + Ring.Length - 1) % Ring.Length], shape);
            any |= here;
            if (here && !before)
                runs++;
        }

        return any && runs <= 1;
    }

    /// <summary>Picks ore for some of the rock round the floor.</summary>
    private static void Ore(CFCaveGenerator cave, HashSet<Vector2i> floor, System.Random random, CFSiteShape shape)
    {
        if (cave.Ore.Count == 0 || cave.OreChance <= 0)
            return;

        var edge = new HashSet<Vector2i>();
        foreach (var tile in floor)
        {
            foreach (var offset in Ring)
            {
                if (!floor.Contains(tile + offset))
                    edge.Add(tile + offset);
            }
        }

        foreach (var tile in Sorted(edge))
        {
            if (random.NextDouble() < cave.OreChance)
                shape.WallOverrides[tile] = cave.Ore[random.Next(cave.Ore.Count)];
        }
    }

    private static (Vector2i Min, Vector2i Max) Bounds(IEnumerable<Vector2i> tiles)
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
    private static List<Vector2i> Sorted(IEnumerable<Vector2i> tiles)
    {
        var list = new List<Vector2i>(tiles);
        list.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return list;
    }
}
