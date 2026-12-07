using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Grows a forest (<see cref="CFForestGenerator"/>). Earth ridges wind across it from west to east, two tiles thick,
/// with a cliff face along their south side and a way across every so often: open ground, or a short cliff to climb.
/// Clearings are kept open for camps and lairs. Then trees, thick where the noise says thicket and sparse between,
/// and undergrowth. Nothing solid is put where it would cut the forest apart.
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

    public static void Shape(
        CFForestGenerator gen,
        IReadOnlyList<CFSiteRoomPrototype> kinds,
        int seed,
        Vector2i middle,
        CFSiteShape shape)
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

        Faces(gen, shape, ridge, climbs);

        var clearings = Clearings(gen, area, ridge, climbs, random);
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

        Trees(gen, shape, area, open, passes, seed, random);
        Undergrowth(gen, shape, area, open, passes, random);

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
                CFRoomDresser.Dress(shape, room, kind, new HashSet<Vector2i>(), hung, random);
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
    private static void Faces(CFForestGenerator gen, CFSiteShape shape, HashSet<Vector2i> ridge, HashSet<Vector2i> climbs)
    {
        if (gen.Cliff is not { } cliff)
            return;

        var faces = new HashSet<Vector2i>();
        foreach (var tile in ridge)
        {
            var below = tile - new Vector2i(0, 1);
            if (!ridge.Contains(below) && !climbs.Contains(below) && shape.Walkable.Contains(below))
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

    /// <summary>Clearings of a few tiles' radius, apart from each other and off the ridges.</summary>
    private static List<(Vector2i Centre, int Radius)> Clearings(
        CFForestGenerator gen,
        Box2i area,
        HashSet<Vector2i> ridge,
        HashSet<Vector2i> climbs,
        System.Random random)
    {
        var clearings = new List<(Vector2i Centre, int Radius)>();
        for (var attempt = 0; attempt < 300 && clearings.Count < gen.Clearings; attempt++)
        {
            var radius = random.Next(gen.MinClearingRadius, gen.MaxClearingRadius + 1);
            var margin = radius + 2;
            if (area.Width <= margin * 2 || area.Height <= margin * 2)
                break;

            var centre = new Vector2i(
                random.Next(area.Left + margin, area.Right - margin),
                random.Next(area.Bottom + margin, area.Top - margin));

            var clear = true;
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
                if (open.Contains(tile) || passes.Contains(tile) || !shape.Walkable.Contains(tile) || shape.Occupied.Contains(tile))
                    continue;

                var density = noise.GetNoise(x, y) > gen.ThicketThreshold ? gen.ThicketDensity : gen.WoodsDensity;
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

                    if (scatter.Solid && (open.Contains(tile) || passes.Contains(tile) || !shape.SafeToBlock(tile)))
                        continue;

                    shape.Place(tile, scatter.Entities[random.Next(scatter.Entities.Count)], scatter.Solid);
                }
            }
        }
    }
}
