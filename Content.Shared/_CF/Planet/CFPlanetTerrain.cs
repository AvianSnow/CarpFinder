using Robust.Shared.Noise;

namespace Content.Shared.CF.Planet;

/// <summary>How the planet below raises its hills and grows its trees. First guesses, to tune in play.</summary>
[DataDefinition]
public sealed partial class CFPlanetTerrainSettings
{
    /// <summary>How quickly the hill noise changes: smaller makes fewer, larger hills.</summary>
    [DataField]
    public float HillFrequency = 0.025f;

    /// <summary>The noise above which ground is a hill, from -1 to 1. Higher makes fewer hills.</summary>
    [DataField]
    public float HillThreshold = 0.35f;

    /// <summary>The side of the lattice trees are planted on: at most one tree in each cell.</summary>
    [DataField]
    public int TreeSpacing = 7;

    /// <summary>The chance a lattice cell holds a tree.</summary>
    [DataField]
    public float TreeChance = 0.45f;

    /// <summary>The radius of a tree's crown of leaves, in tiles.</summary>
    [DataField]
    public int CrownRadius = 2;

    /// <summary>A hill part this many tiles or larger gets a cave dug into it.</summary>
    [DataField]
    public int CaveMinSize = 120;

    /// <summary>A hill part gets one way up, and another for every this many tiles.</summary>
    [DataField]
    public int RampEvery = 300;

    /// <summary>The chance a stone tile inside a hill is an ore vein.</summary>
    [DataField]
    public float OreChance = 0.04f;
}

/// <summary>A tree: a wooden trunk, and a crown of leaves on the level above it.</summary>
/// <param name="OnHill">The trunk stands on a hill's top, a level up, so its crown is two levels up.</param>
/// <param name="Wood">Which wood: 0 plain, 1 birch, 2 spruce.</param>
public readonly record struct CFPlanetTree(Vector2i Trunk, bool OnHill, int Wood, bool Autumn);

/// <summary>What one region of the planet below raises and grows, in the surface's tiles.</summary>
public sealed class CFRegionTerrain
{
    /// <summary>Every hill tile in the region, caves included: each has floor a level up.</summary>
    public readonly HashSet<Vector2i> Hills = new();

    /// <summary>Hill tiles dug out into a cave: no wall on the surface, the hill's top still over them.</summary>
    public readonly HashSet<Vector2i> Caves = new();

    /// <summary>
    /// Open tiles beside a hill's edge with a dirt-cliff ramp on them, and the way each climbs: one step from its tile
    /// onto the hill.
    /// </summary>
    public readonly Dictionary<Vector2i, Vector2i> Ramps = new();

    public readonly List<CFPlanetTree> Trees = new();

    /// <summary>Surface tiles the ground's own plants and rocks keep off: hills, caves, ramps and trunks.</summary>
    public readonly HashSet<Vector2i> Reserved = new();
}

/// <summary>
/// The hills, caves, ways up and trees of the planet below, from the round's seed alone, with no game state. A tile
/// is a hill by noise of its own position, so regions built apart agree on what lies between them.
/// </summary>
public sealed class CFPlanetTerrain
{
    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    private readonly int _seed;
    private readonly CFPlanetTerrainSettings _settings;
    private readonly IReadOnlyList<Box2i> _keep;
    private readonly FastNoiseLite _noise = new();

    /// <param name="keep">Tiles that stay as they are: sites and the landing field. Right and top exclusive.</param>
    public CFPlanetTerrain(int seed, CFPlanetTerrainSettings settings, IReadOnlyList<Box2i> keep)
    {
        _seed = seed;
        _settings = settings;
        _keep = keep;
        _noise.SetSeed(seed);
        _noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        _noise.SetFrequency(settings.HillFrequency);
        _noise.SetFractalType(FastNoiseLite.FractalType.FBm);
        _noise.SetFractalOctaves(3);
    }

    public CFPlanetTerrainSettings Settings => _settings;

    /// <summary>Whether a tile is kept clear.</summary>
    public bool Kept(Vector2i tile)
    {
        foreach (var box in _keep)
        {
            if (CFPlanetRules.InBox(box, tile))
                return true;
        }

        return false;
    }

    private bool Raw(Vector2i tile)
    {
        return !Kept(tile) && _noise.GetNoise(tile.X, tile.Y) > _settings.HillThreshold;
    }

    /// <summary>
    /// Whether a tile is a hill: high in the noise, not kept, and part of a 2 by 2 block of such tiles, so no hill is a
    /// single tile wide anywhere.
    /// </summary>
    public bool IsHill(Vector2i tile)
    {
        if (!Raw(tile))
            return false;

        for (var dx = -1; dx <= 0; dx++)
        {
            for (var dy = -1; dy <= 0; dy++)
            {
                var corner = tile + new Vector2i(dx, dy);
                if (Raw(corner) && Raw(corner + new Vector2i(1, 0)) && Raw(corner + new Vector2i(0, 1)) &&
                    Raw(corner + new Vector2i(1, 1)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a hill tile borders open ground on a side, which shows its dirt.</summary>
    public bool IsEdge(Vector2i tile)
    {
        if (!IsHill(tile))
            return false;

        foreach (var side in Sides)
        {
            if (!IsHill(tile + side))
                return true;
        }

        return false;
    }

    /// <summary>A number from 0 to 1, the same for this tile and salt every time.</summary>
    public float Roll(Vector2i tile, int salt)
    {
        var hash = (uint) CFPlanetRules.RegionSeed(_seed ^ (salt * 0x3C6EF372), tile);
        return (hash & 0xFFFFFF) / (float) 0x1000000;
    }

    /// <summary>Plans the hills, caves, ways up and trees of the tiles of <paramref name="box"/>, right and top exclusive.</summary>
    public CFRegionTerrain Plan(Box2i box)
    {
        var plan = new CFRegionTerrain();
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (IsHill(tile))
                    plan.Hills.Add(tile);
            }
        }

        foreach (var part in Parts(plan.Hills))
        {
            if (part.Count >= _settings.CaveMinSize)
                Dig(part, plan, box);

            PlaceRamps(part, plan, box);
        }

        PlantTrees(plan, box);

        plan.Reserved.UnionWith(plan.Hills);
        plan.Reserved.UnionWith(plan.Ramps.Keys);
        foreach (var tree in plan.Trees)
        {
            if (!tree.OnHill)
                plan.Reserved.Add(tree.Trunk);
        }

        return plan;
    }

    /// <summary>The hill tiles in groups that touch on a side.</summary>
    private static List<List<Vector2i>> Parts(HashSet<Vector2i> hills)
    {
        var parts = new List<List<Vector2i>>();
        var seen = new HashSet<Vector2i>();
        var sorted = new List<Vector2i>(hills);
        sorted.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));

        foreach (var start in sorted)
        {
            if (!seen.Add(start))
                continue;

            var part = new List<Vector2i>();
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var tile))
            {
                part.Add(tile);
                foreach (var side in Sides)
                {
                    var next = tile + side;
                    if (hills.Contains(next) && seen.Add(next))
                        queue.Enqueue(next);
                }
            }

            parts.Add(part);
        }

        return parts;
    }

    /// <summary>Whether a hill tile has hill all round it, so digging it leaves a wall between a cave and the open.</summary>
    private bool Inside(Vector2i tile, Box2i box)
    {
        if (!CFPlanetRules.InBox(box, tile))
            return false;

        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (!IsHill(tile + new Vector2i(dx, dy)))
                    return false;
            }
        }

        return true;
    }

    /// <summary>Digs a cave in from one edge: a winding tunnel a tile wide that ends in a small chamber.</summary>
    private void Dig(List<Vector2i> part, CFRegionTerrain plan, Box2i box)
    {
        // The entrance: an edge tile with open ground on exactly one side, and hill inside it.
        Vector2i? entrance = null;
        var way = Vector2i.Zero;
        var best = float.MaxValue;
        foreach (var tile in part)
        {
            var open = Vector2i.Zero;
            var count = 0;
            foreach (var side in Sides)
            {
                if (!IsHill(tile + side))
                {
                    open = side;
                    count++;
                }
            }

            if (count != 1 || Kept(tile + open) || !Inside(tile - open, box))
                continue;

            var roll = Roll(tile, 11);
            if (roll >= best)
                continue;

            best = roll;
            entrance = tile;
            way = -open;
        }

        if (entrance is not { } start)
            return;

        plan.Caves.Add(start);
        var at = start;
        var length = 10 + (int) (Roll(start, 12) * 16);
        for (var step = 0; step < length; step++)
        {
            var turn = Roll(at, 13 + step);
            var heading = turn < 0.15f ? new Vector2i(-way.Y, way.X) : turn < 0.3f ? new Vector2i(way.Y, -way.X) : way;
            if (!Inside(at + heading, box))
                heading = way;

            if (!Inside(at + heading, box))
                break;

            at += heading;
            plan.Caves.Add(at);
        }

        // The chamber at the end, where there is room.
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var tile = at + new Vector2i(dx, dy);
                if (Inside(tile, box))
                    plan.Caves.Add(tile);
            }
        }
    }

    /// <summary>
    /// Ways up a hill part: dirt-cliff ramps on an open tile beside an edge, on any side, climbing onto the edge tile
    /// with hill beyond it the same way, one and one more for every <see cref="CFPlanetTerrainSettings.RampEvery"/>
    /// tiles.
    /// </summary>
    private void PlaceRamps(List<Vector2i> part, CFRegionTerrain plan, Box2i box)
    {
        var candidates = new List<(Vector2i Foot, Vector2i Up)>();
        foreach (var tile in part)
        {
            if (plan.Caves.Contains(tile))
                continue;

            foreach (var side in Sides)
            {
                // The foot is the open tile on this side, and the ramp climbs back the other way, onto the hill.
                var foot = tile + side;
                var up = -side;
                var beyond = tile + up;
                if (IsHill(foot) || Kept(foot) || !CFPlanetRules.InBox(box, foot) || plan.Ramps.ContainsKey(foot) ||
                    !IsHill(beyond) || plan.Caves.Contains(beyond))
                {
                    continue;
                }

                candidates.Add((foot, up));
            }
        }

        candidates.Sort((a, b) =>
        {
            var order = Roll(a.Foot, 21).CompareTo(Roll(b.Foot, 21));
            return order != 0 ? order : Roll(a.Up, 22).CompareTo(Roll(b.Up, 22));
        });

        var wanted = 1 + part.Count / Math.Max(1, _settings.RampEvery);
        var placed = new List<Vector2i>();
        foreach (var (foot, up) in candidates)
        {
            if (wanted == 0)
                break;

            var crowded = plan.Ramps.ContainsKey(foot);
            foreach (var other in placed)
            {
                crowded |= Math.Abs(other.X - foot.X) + Math.Abs(other.Y - foot.Y) < 6;
            }

            if (crowded)
                continue;

            plan.Ramps[foot] = up;
            placed.Add(foot);
            wanted--;
        }
    }

    /// <summary>
    /// One tree to a lattice cell, by chance, its crown wholly inside the region and clear of everything kept. A tree on
    /// the ground keeps its crown off every hill and every way up; a tree on a hill stands well inside it.
    /// </summary>
    private void PlantTrees(CFRegionTerrain plan, Box2i box)
    {
        var spacing = Math.Max(_settings.TreeSpacing, 2 * _settings.CrownRadius + 1);
        var radius = _settings.CrownRadius;
        var room = spacing - 2 * radius;

        var lowX = (int) MathF.Floor(box.Left / (float) spacing);
        var lowY = (int) MathF.Floor(box.Bottom / (float) spacing);
        var highX = (int) MathF.Floor((box.Right - 1) / (float) spacing);
        var highY = (int) MathF.Floor((box.Top - 1) / (float) spacing);

        for (var cx = lowX; cx <= highX; cx++)
        {
            for (var cy = lowY; cy <= highY; cy++)
            {
                var cell = new Vector2i(cx, cy);
                if (Roll(cell, 31) >= _settings.TreeChance)
                    continue;

                var offset = new Vector2i(radius + (int) (Roll(cell, 32) * room), radius + (int) (Roll(cell, 33) * room));
                var trunk = cell * spacing + offset;
                if (!Fits(trunk, radius, box))
                    continue;

                var onHill = IsHill(trunk);
                if (onHill ? !HillTreeFits(trunk, radius, plan) : !GroundTreeFits(trunk, radius, plan))
                    continue;

                var wood = (int) (Roll(cell, 34) * 3);
                plan.Trees.Add(new CFPlanetTree(trunk, onHill, Math.Min(wood, 2), Roll(cell, 35) < 0.2f));
            }
        }
    }

    /// <summary>Whether the crown lies wholly in the region and off everything kept.</summary>
    private bool Fits(Vector2i trunk, int radius, Box2i box)
    {
        foreach (var tile in Crown(trunk, radius))
        {
            if (!CFPlanetRules.InBox(box, tile) || Kept(tile))
                return false;
        }

        return true;
    }

    private bool GroundTreeFits(Vector2i trunk, int radius, CFRegionTerrain plan)
    {
        foreach (var tile in Crown(trunk, radius))
        {
            if (plan.Hills.Contains(tile) || plan.Ramps.ContainsKey(tile))
                return false;
        }

        // Not in the way onto a ramp, on any side of it.
        foreach (var side in Sides)
        {
            if (plan.Ramps.ContainsKey(trunk + side))
                return false;
        }

        return true;
    }

    private bool HillTreeFits(Vector2i trunk, int radius, CFRegionTerrain plan)
    {
        // Well inside the hill, so its top is solid round the trunk and the crown hangs over it.
        foreach (var tile in Crown(trunk, radius))
        {
            if (!plan.Hills.Contains(tile))
                return false;
        }

        return !plan.Caves.Contains(trunk) && !IsEdge(trunk);
    }

    /// <summary>
    /// The rotation that turns a ramp to climb <paramref name="up"/>: unturned it climbs north, and a turn is
    /// counter-clockwise, so a quarter turn climbs west.
    /// </summary>
    public static Angle RampRotation(Vector2i up)
    {
        if (up == new Vector2i(-1, 0))
            return new Angle(Math.PI / 2);

        if (up == new Vector2i(0, -1))
            return new Angle(Math.PI);

        if (up == new Vector2i(1, 0))
            return new Angle(-Math.PI / 2);

        return Angle.Zero;
    }

    /// <summary>The tiles of a crown: a disc round the trunk, the trunk's own tile included.</summary>
    public static List<Vector2i> Crown(Vector2i trunk, int radius)
    {
        var tiles = new List<Vector2i>();
        var limit = radius * radius + radius;
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                if (dx * dx + dy * dy <= limit)
                    tiles.Add(trunk + new Vector2i(dx, dy));
            }
        }

        return tiles;
    }
}
