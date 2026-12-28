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

    /// <summary>The largest pocket inside a tunnel cave that is filled with wall.</summary>
    private const int LargestFilledPocket = 40;

    /// <summary>How near the way into a tunnel cave nothing is strewn.</summary>
    private const float ClearEntrance = 2f;

    /// <summary>Raised patches of earth smaller than this are laid as floor, so no cliff rings a single tile.</summary>
    private const int SmallestPatch = 5;

    /// <summary>The most passes taken smoothing the patches; each settles more of them.</summary>
    private const int PatchSmoothPasses = 10;

    private static readonly Vector2i[] Cardinal = CFSiteTiles.Cardinal;
    private static readonly Vector2i[] Ring = CFSiteTiles.Ring;

    /// <summary>
    /// Shapes the cave into <paramref name="shape"/>, then digs its annexes. <paramref name="kinds"/> holds the room
    /// kinds those name, by id; left out, their rooms are not furnished. <paramref name="middle"/> is where a tunnel
    /// cave is dug round; a blob is already where it goes. <paramref name="approach"/> is where a party walking in
    /// comes from, if it does.
    /// </summary>
    public static void Shape(
        CFCaveGenerator cave,
        IEnumerable<Vector2i> blob,
        int seed,
        CFSiteShape shape,
        IReadOnlyDictionary<string, CFSiteRoomPrototype>? kinds = null,
        Vector2i middle = default,
        Vector2i? approach = null)
    {
        var random = new System.Random(seed);
        var dug = cave.Tunnels?.Dig(random, middle, approach == null ? null : approach.Value - middle);
        var laid = new HashSet<Vector2i>(dug?.Floor ?? blob);
        var floor = CFSiteTiles.Largest(Smooth(laid, cave.SmoothPasses));
        if (floor.Count == 0)
            return;

        shape.Floor.UnionWith(floor);
        CFSiteTiles.Enclosed(floor, shape.Rock);

        // Tunnels go all the way round great stretches of stone: only the small pockets are filled with wall, and
        // the rest is left to whatever the level is dug from.
        if (dug != null)
        {
            foreach (var pocket in CFSiteTiles.Parts(shape.Rock))
            {
                if (pocket.Count > LargestFilledPocket)
                    shape.Rock.ExceptWith(pocket);
            }
        }

        foreach (var tile in laid)
        {
            // Tunnels are dug by the shaper itself, so there is nothing of a layout's to give back.
            if (dug == null && !floor.Contains(tile) && !shape.Rock.Contains(tile))
                shape.Cleared.Add(tile);
        }

        LayFloor(cave, floor, seed, shape);

        var water = cave.Water != null ? Pools(cave, floor, seed) : new HashSet<Vector2i>();
        var chasm = new HashSet<Vector2i>();
        var bridges = new List<(Vector2i Tile, bool NorthSouth)>();
        if (cave.Chasm != null && random.NextDouble() < cave.ChasmChance)
            TryChasm(cave, floor, random, chasm, bridges);

        water.ExceptWith(chasm);

        // The way in stays dry floor: the passage from outside, and the middle of the chamber come down into.
        if (dug != null)
        {
            water.ExceptWith(dug.Entry);
            chasm.ExceptWith(dug.Entry);
            var start = dug.Rooms[0].Centre;
            water.RemoveWhere(t => (t - start).Length <= ClearEntrance + 1f);
        }

        foreach (var tile in CFSiteTiles.Sorted(floor))
        {
            if (!water.Contains(tile) && !chasm.Contains(tile))
                shape.Walkable.Add(tile);
        }

        foreach (var tile in CFSiteTiles.Sorted(water))
        {
            shape.Crossable.Add(tile);
            shape.Place(tile, cave.Water!.Value, solid: false);
        }

        foreach (var tile in CFSiteTiles.Sorted(chasm))
        {
            shape.Place(tile, cave.Chasm!.Value, solid: false);
        }

        foreach (var (tile, northSouth) in bridges)
        {
            shape.Crossable.Add(tile);
            shape.Place(tile, cave.Bridge, solid: false, northSouth ? Angle.FromDegrees(90) : Angle.Zero);
        }

        PatchCliffs(cave, shape);
        if (dug != null)
        {
            shape.Rooms.AddRange(dug.Rooms);
            shape.Spread = true;
            shape.Arrivals.UnionWith(dug.Arrivals.Where(shape.Walkable.Contains));
            var mouth = dug.Entry.Where(shape.Walkable.Contains).ToList();
            if (dug.Way is { } way && mouth.Count > 0)
            {
                // The far end of the passage, where it meets the outside.
                shape.Entrance = mouth.MaxBy(t => (t.X * way.X + t.Y * way.Y, t.X, t.Y));
                shape.WayOut = way;
            }
            else if (shape.Arrivals.Count > 0)
            {
                shape.Entrance = shape.Arrivals.MinBy(t => ((t - dug.Rooms[0].Centre).LengthSquared, t.X, t.Y));
            }

            foreach (var tile in dug.Boulders)
            {
                if (cave.Tunnels!.Boulder is { } boulder && shape.SafeToBlock(tile))
                    shape.Place(tile, boulder);
            }
        }

        Dress(cave, shape, floor, water, random);
        Ore(cave, floor, random, shape);
        if (cave.Crevice is { } crevice)
        {
            // The cave is already connected. Never cut into an annex, replace ore or require a check to progress.
            foreach (var tile in shape.Walkable)
            {
                if (shape.Occupied.Contains(tile))
                    continue;

                foreach (var offset in Cardinal)
                {
                    var wall = tile + offset;
                    var exit = wall + offset;
                    if (!floor.Contains(wall) && shape.Walkable.Contains(exit) && !shape.Occupied.Contains(exit))
                        shape.WallOverrides.TryAdd(wall, crevice);
                }
            }
        }
        CFCaveAnnexShaper.Dig(cave, shape, kinds ?? new Dictionary<string, CFSiteRoomPrototype>(), random);
    }

    /// <summary>
    /// A cliff face where a patch of earth meets the floor, the patch high and the floor low. Only dry floor counts on
    /// either side, so no cliff stands over water or a chasm. The pieces have no body, so they only look like a step.
    /// </summary>
    private static void PatchCliffs(CFCaveGenerator cave, CFSiteShape shape)
    {
        if (cave.PatchCliff is not { } straight
            || cave.PatchCliffOuterCorner is not { } outer
            || cave.PatchCliffInnerCorner is not { } inner
            || cave.PatchFloor is not { } patchFloor)
        {
            return;
        }

        bool High(Vector2i tile) => shape.Walkable.Contains(tile) && shape.Tiles.TryGetValue(tile, out var id) && id == patchFloor;
        var low = shape.Walkable.Where(tile => !High(tile));
        foreach (var piece in CFCliffRim.Pieces(High, low))
        {
            var proto = piece.Piece switch
            {
                CFCliffPiece.Straight => straight,
                CFCliffPiece.OuterCorner => outer,
                _ => inner,
            };

            shape.Place(piece.Host, proto, solid: false, piece.Rotation);
        }
    }

    /// <summary>Rounds a blob off with cellular automata. Nothing opens outside the blob's own bounds.</summary>
    public static HashSet<Vector2i> Smooth(IEnumerable<Vector2i> blob, int passes)
    {
        var open = new HashSet<Vector2i>(blob);
        if (open.Count == 0 || passes <= 0)
            return open;

        var (min, max) = CFSiteTiles.Bounds(open);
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

    private static void LayFloor(CFCaveGenerator cave, HashSet<Vector2i> floor, int seed, CFSiteShape shape)
    {
        var noise = new FastNoiseLite(seed);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(0.08f);

        var patches = new HashSet<Vector2i>();
        if (cave.PatchFloor != null)
        {
            foreach (var tile in floor)
            {
                if (noise.GetNoise(tile.X, tile.Y) > cave.PatchThreshold)
                    patches.Add(tile);
            }

            if (cave.PatchCliff != null)
                SmoothPatches(floor, patches);
        }

        foreach (var tile in floor)
        {
            shape.Tiles[tile] = patches.Contains(tile) ? cave.PatchFloor!.Value : cave.Floor;
        }
    }

    /// <summary>
    /// Settles the patches for a clean cliff round them: a floor tile with patch on three sides, or on two opposite
    /// sides, joins the patch, and a patch tile with patch on one side or none, or only on two opposite sides, leaves
    /// it. Patches too small to hold a cliff go.
    /// </summary>
    public static void SmoothPatches(HashSet<Vector2i> floor, HashSet<Vector2i> patches)
    {
        for (var pass = 0; pass < PatchSmoothPasses; pass++)
        {
            var changed = false;
            foreach (var tile in CFSiteTiles.Sorted(floor))
            {
                var east = patches.Contains(tile + new Vector2i(1, 0));
                var west = patches.Contains(tile + new Vector2i(-1, 0));
                var north = patches.Contains(tile + new Vector2i(0, 1));
                var south = patches.Contains(tile + new Vector2i(0, -1));
                var count = (east ? 1 : 0) + (west ? 1 : 0) + (north ? 1 : 0) + (south ? 1 : 0);
                var straight = count == 2 && (east && west || north && south);

                if (!patches.Contains(tile) && (count >= 3 || straight))
                    changed |= patches.Add(tile);
                else if (patches.Contains(tile) && (count <= 1 || straight))
                    changed |= patches.Remove(tile);
            }

            if (!changed)
                break;
        }

        foreach (var part in CFSiteTiles.Parts(patches))
        {
            if (part.Count < SmallestPatch)
                patches.ExceptWith(part);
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
        foreach (var pool in CFSiteTiles.Parts(water))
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
        var (min, max) = CFSiteTiles.Bounds(floor);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var cut = Cut(cave, floor, min, max, random);
            if (cut.Count < 8)
                continue;

            var rest = new HashSet<Vector2i>(floor);
            rest.ExceptWith(cut);
            var parts = CFSiteTiles.Parts(rest);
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
            foreach (var tile in CFSiteTiles.Sorted(part))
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
        var walkable = CFSiteTiles.Sorted(shape.Walkable);

        foreach (var dressing in cave.Dressing)
        {
            if (dressing.Entities.Count == 0)
                continue;

            var candidates = dressing.Near == CFCaveSpot.Water ? CFSiteTiles.Sorted(water) : walkable;
            foreach (var tile in candidates)
            {
                if (shape.Entrance is { } entrance && (tile - entrance).Length <= ClearEntrance)
                    continue;

                if (dressed.Contains(tile) || shape.Occupied.Contains(tile) || shape.Crossable.Contains(tile) && dressing.Near != CFCaveSpot.Water)
                    continue;

                var fits = dressing.Near switch
                {
                    CFCaveSpot.Wall => rockDistance.GetValueOrDefault(tile) == 1,
                    CFCaveSpot.Open => rockDistance.GetValueOrDefault(tile) >= 3 && waterDistance.GetValueOrDefault(tile, int.MaxValue) >= 3,
                    CFCaveSpot.Narrow => shape.Narrow(tile),
                    CFCaveSpot.Shore => waterDistance.GetValueOrDefault(tile, int.MaxValue) == 1,
                    CFCaveSpot.Water => water.Contains(tile),
                    _ => false,
                };

                if (!fits || random.NextDouble() >= dressing.Chance)
                    continue;

                if (dressing.Solid && !shape.SafeToBlock(tile))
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

        foreach (var tile in CFSiteTiles.Sorted(edge))
        {
            if (random.NextDouble() < cave.OreChance)
                shape.WallOverrides[tile] = cave.Ore[random.Next(cave.Ore.Count)];
        }
    }
}
