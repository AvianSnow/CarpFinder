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

    /// <summary>The noise above which a hill rises a second tier, where there is room on its first.</summary>
    [DataField]
    public float HighThreshold = 0.5f;

    /// <summary>
    /// The most tiers a hill rises. Each tier's top is a level up, so this is also capped by how many levels the
    /// planet has above its surface.
    /// </summary>
    [DataField]
    public int MaxTier = 3;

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

    /// <summary>The chance a cave's chamber has a pit in the hill's top above it, which drops into it.</summary>
    [DataField]
    public float PitChance = 0.5f;

    /// <summary>The chance a stone tile inside a hill is an ore vein.</summary>
    [DataField]
    public float OreChance = 0.04f;
}

/// <summary>A dirt-cliff piece: a straight slope, the outside of a bend, or the inside of one.</summary>
public enum CFSlopePiece : byte
{
    Straight,
    Outer,
    Inner,
}

/// <summary>
/// A piece of the slope that rings a hill tier: on the tile's own top, <see cref="Level"/> levels above the surface,
/// climbing <see cref="Up"/>, a side for a straight piece and a diagonal for a corner.
/// </summary>
public readonly record struct CFPlanetSlope(int Level, CFSlopePiece Piece, Vector2i Up)
{
    public Angle Rotation => Piece == CFSlopePiece.Straight
        ? CFPlanetTerrain.RampRotation(Up)
        : CFPlanetTerrain.CornerRotation(Up);
}

/// <summary>A tree: a wooden trunk on its tile's top, and a crown of leaves a level above it.</summary>
/// <param name="Level">The level of the trunk above the surface: 0 on the ground, 1 on a hill's first tier.</param>
/// <param name="Wood">Which wood: 0 plain, 1 birch, 2 spruce.</param>
public readonly record struct CFPlanetTree(Vector2i Trunk, int Level, int Wood, bool Autumn)
{
    public bool OnHill => Level > 0;
}

/// <summary>What one region of the planet below raises and grows, in the surface's tiles.</summary>
public sealed class CFRegionTerrain
{
    /// <summary>The tier of every hill tile in the region: how many levels up its top is.</summary>
    public readonly Dictionary<Vector2i, int> Heights = new();

    /// <summary>Hill tiles dug out into a cave on the surface: no wall there, the hill's top still over them.</summary>
    public readonly HashSet<Vector2i> Caves = new();

    /// <summary>Open tiles in front of a cave's mouth, which the slope leaves flat so the way in is clear.</summary>
    public readonly HashSet<Vector2i> CaveMouths = new();

    /// <summary>Tiles of a first tier's top left open over a cave's chamber: a pit that drops into it.</summary>
    public readonly HashSet<Vector2i> Pits = new();

    /// <summary>The slope round every tier, by tile. A tile has at most one, on its own top.</summary>
    public readonly Dictionary<Vector2i, CFPlanetSlope> Slopes = new();

    public readonly List<CFPlanetTree> Trees = new();

    /// <summary>Surface tiles the ground's own plants and rocks keep off: hills, slopes, cave mouths and trunks.</summary>
    public readonly HashSet<Vector2i> Reserved = new();

    /// <summary>Hill tiles of any tier.</summary>
    public IEnumerable<Vector2i> Hills => Heights.Keys;

    public int HeightOf(Vector2i tile) => Heights.GetValueOrDefault(tile);
}

/// <summary>
/// The hills, caves, slopes and trees of the planet below, from the round's seed alone, with no game state. A tile's
/// tier comes from noise of its own position, so regions built apart agree on what lies between them, and every tile
/// beside higher ground gets the slope that climbs onto it.
/// </summary>
public sealed class CFPlanetTerrain
{
    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private static readonly Vector2i[] Diagonals = { new(1, 1), new(1, -1), new(-1, -1), new(-1, 1) };

    private readonly int _seed;
    private readonly CFPlanetTerrainSettings _settings;
    private readonly IReadOnlyList<Box2i> _keep;
    private readonly IReadOnlySet<Vector2i>? _keepTiles;
    private readonly int _maxTier;
    private readonly int _levels;
    private readonly FastNoiseLite _noise = new();
    private readonly Dictionary<Vector2i, float> _noiseCache = new();
    private readonly Dictionary<(Vector2i, int), bool> _tierCache = new();
    private readonly Dictionary<(Vector2i, int), bool> _candidateCache = new();

    /// <param name="keep">Tiles that stay as they are: sites and the landing field. Right and top exclusive.</param>
    /// <param name="levels">How many levels there are above the surface for tops and crowns.</param>
    public CFPlanetTerrain(int seed, CFPlanetTerrainSettings settings, IReadOnlyList<Box2i> keep, int levels = 4,
        IReadOnlySet<Vector2i>? keepTiles = null)
    {
        _seed = seed;
        _settings = settings;
        _keep = keep;
        _keepTiles = keepTiles;
        _levels = Math.Max(0, levels);
        _maxTier = Math.Clamp(Math.Min(settings.MaxTier, _levels), 0, 8);
        _noise.SetSeed(seed);
        _noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        _noise.SetFrequency(settings.HillFrequency);
        _noise.SetFractalType(FastNoiseLite.FractalType.FBm);
        _noise.SetFractalOctaves(3);
    }

    public CFPlanetTerrainSettings Settings => _settings;

    /// <summary>The highest tier a hill may rise to here.</summary>
    public int MaxTier => _maxTier;

    /// <summary>How many levels there are above the surface: a tree's crown must be on one of them.</summary>
    public int Levels => _levels;

    /// <summary>Whether a tile is kept clear.</summary>
    public bool Kept(Vector2i tile)
    {
        if (_keepTiles != null && _keepTiles.Contains(tile))
            return true;

        foreach (var box in _keep)
        {
            if (CFPlanetRules.InBox(box, tile))
                return true;
        }

        return false;
    }

    private float Noise(Vector2i tile)
    {
        if (!_noiseCache.TryGetValue(tile, out var value))
        {
            value = _noise.GetNoise(tile.X, tile.Y);
            _noiseCache[tile] = value;
        }

        return value;
    }

    private float Threshold(int tier)
    {
        return tier <= 1 ? _settings.HillThreshold : _settings.HighThreshold + (tier - 2) * 0.15f;
    }

    private bool Raw(Vector2i tile, int tier)
    {
        return !Kept(tile) && Noise(tile) > Threshold(tier);
    }

    /// <summary>
    /// Whether a tile rises to a tier: a candidate for it, and part of a 2 by 2 block of candidates, so no tier is a
    /// single tile wide.
    /// </summary>
    public bool IsTier(Vector2i tile, int tier)
    {
        if (tier <= 0)
            return true;

        if (tier > _maxTier)
            return false;

        if (_tierCache.TryGetValue((tile, tier), out var known))
            return known;

        var result = false;
        if (Candidate(tile, tier))
        {
            for (var dx = -1; dx <= 0 && !result; dx++)
            {
                for (var dy = -1; dy <= 0 && !result; dy++)
                {
                    var corner = tile + new Vector2i(dx, dy);
                    result = Candidate(corner, tier) && Candidate(corner + new Vector2i(1, 0), tier) &&
                             Candidate(corner + new Vector2i(0, 1), tier) && Candidate(corner + new Vector2i(1, 1), tier);
                }
            }
        }

        _tierCache[(tile, tier)] = result;
        return result;
    }

    /// <summary>
    /// Whether a tile could rise to a tier: high in the noise, not kept, and above the first tier with the tier below
    /// it all round for two tiles, room for that tier's slope and a step beside it.
    /// </summary>
    private bool Candidate(Vector2i tile, int tier)
    {
        if (_candidateCache.TryGetValue((tile, tier), out var known))
            return known;

        var result = Raw(tile, tier);
        if (result && tier > 1)
        {
            for (var dx = -2; dx <= 2 && result; dx++)
            {
                for (var dy = -2; dy <= 2 && result; dy++)
                {
                    result = IsTier(tile + new Vector2i(dx, dy), tier - 1);
                }
            }
        }

        _candidateCache[(tile, tier)] = result;
        return result;
    }

    /// <summary>How many levels up a tile's top is: 0 for open ground.</summary>
    public int Height(Vector2i tile)
    {
        var height = 0;
        while (height < _maxTier && IsTier(tile, height + 1))
        {
            height++;
        }

        return height;
    }

    /// <summary>Whether a tile is a hill of any tier.</summary>
    public bool IsHill(Vector2i tile) => IsTier(tile, 1);

    /// <summary>Whether a tile is at the edge of a tier, beside something lower on a side, which shows its dirt.</summary>
    public bool IsEdge(Vector2i tile, int tier = 1)
    {
        if (!IsTier(tile, tier))
            return false;

        foreach (var side in Sides)
        {
            if (!IsTier(tile + side, tier))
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

    /// <summary>Plans the hills, caves, slopes and trees of the tiles of <paramref name="box"/>, right and top exclusive.</summary>
    public CFRegionTerrain Plan(Box2i box)
    {
        var plan = new CFRegionTerrain();
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                var height = Height(tile);
                if (height > 0)
                    plan.Heights[tile] = height;
            }
        }

        foreach (var part in Parts(new HashSet<Vector2i>(plan.Heights.Keys)))
        {
            if (part.Count >= _settings.CaveMinSize)
                Dig(part, plan, box);
        }

        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (SlopeAt(tile, plan) is { } slope)
                    plan.Slopes[tile] = slope;
            }
        }

        PlantTrees(plan, box);

        plan.Reserved.UnionWith(plan.Heights.Keys);
        plan.Reserved.UnionWith(plan.CaveMouths);
        foreach (var (tile, slope) in plan.Slopes)
        {
            if (slope.Level == 0)
                plan.Reserved.Add(tile);
        }

        foreach (var tree in plan.Trees)
        {
            if (!tree.OnHill)
                plan.Reserved.Add(tree.Trunk);
        }

        return plan;
    }

    /// <summary>
    /// The slope on a tile's top, if anything beside it is higher: a straight piece toward a higher side, the inside
    /// of a bend between two higher sides, the outside of one toward a higher corner. Never on kept ground or in front
    /// of a cave's mouth, nor on a pit.
    /// </summary>
    private CFPlanetSlope? SlopeAt(Vector2i tile, CFRegionTerrain plan)
    {
        if (Kept(tile) || plan.CaveMouths.Contains(tile) || plan.Pits.Contains(tile))
            return null;

        var height = Height(tile);
        var higher = new List<Vector2i>();
        foreach (var side in Sides)
        {
            if (Height(tile + side) > height)
                higher.Add(side);
        }

        if (higher.Count == 1)
            return new CFPlanetSlope(height, CFSlopePiece.Straight, higher[0]);

        if (higher.Count == 2 && higher[0] + higher[1] != Vector2i.Zero)
            return new CFPlanetSlope(height, CFSlopePiece.Inner, higher[0] + higher[1]);

        // A tile between higher ground on opposite sides, or on three: climb one way, by chance.
        if (higher.Count >= 2)
            return new CFPlanetSlope(height, CFSlopePiece.Straight, higher[(int) (Roll(tile, 51) * higher.Count) % higher.Count]);

        var corners = new List<Vector2i>();
        foreach (var diagonal in Diagonals)
        {
            if (Height(tile + diagonal) > height)
                corners.Add(diagonal);
        }

        if (corners.Count == 0)
            return null;

        return new CFPlanetSlope(height, CFSlopePiece.Outer, corners[(int) (Roll(tile, 52) * corners.Count) % corners.Count]);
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

    /// <summary>
    /// Digs a cave in from one edge: a short tunnel a tile wide, then a chamber up to 6 by 5 where there is room, with
    /// a wall of hill left all round. Its mouth's open tile is kept flat, and a chamber under a first tier may have a
    /// pit in the top over its middle.
    /// </summary>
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

            if (count != 1 || Kept(tile + open) || !CFPlanetRules.InBox(box, tile + open) || !Inside(tile - open, box))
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
        plan.CaveMouths.Add(start - way);

        var at = start;
        var length = 2 + (int) (Roll(start, 12) * 5);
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

        // The chamber, centred a little beyond the tunnel's end, where there is room.
        var width = 3 + (int) (Roll(start, 14) * 4);
        var depth = 3 + (int) (Roll(start, 15) * 3);
        var middle = at + way * (depth / 2);
        var across = new Vector2i(Math.Abs(way.Y), Math.Abs(way.X));
        var along = new Vector2i(Math.Abs(way.X), Math.Abs(way.Y));
        var chamber = new List<Vector2i>();
        for (var a = -(width / 2); a < width - width / 2; a++)
        {
            for (var d = -(depth / 2); d < depth - depth / 2; d++)
            {
                var tile = middle + across * a + along * d;
                if (Inside(tile, box))
                    chamber.Add(tile);
            }
        }

        // Only what joins the tunnel is dug.
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var tile in chamber)
            {
                if (plan.Caves.Contains(tile))
                    continue;

                foreach (var side in Sides)
                {
                    if (!plan.Caves.Contains(tile + side))
                        continue;

                    plan.Caves.Add(tile);
                    grew = true;
                    break;
                }
            }
        }

        if (plan.HeightOf(middle) == 1 && plan.Caves.Contains(middle) && middle != start &&
            Roll(start, 16) < _settings.PitChance)
        {
            plan.Pits.Add(middle);
        }
    }

    /// <summary>
    /// One tree to a lattice cell, by chance, its crown wholly inside the region and clear of everything kept. A tree
    /// stands on the top of its tile, its crown a level up, and only where that level exists; the crown lies over
    /// ground of its own height, away from every change of height, slope and pit.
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
                if (!TreeFits(trunk, radius, plan, box, out var level))
                    continue;

                var wood = Math.Min((int) (Roll(cell, 34) * 3), 2);
                plan.Trees.Add(new CFPlanetTree(trunk, level, wood, Roll(cell, 35) < 0.2f));
            }
        }
    }

    private bool TreeFits(Vector2i trunk, int radius, CFRegionTerrain plan, Box2i box, out int level)
    {
        level = Height(trunk);

        // The crown is a level up, which must be one the planet has.
        if (level + 1 > _levels)
            return false;

        foreach (var tile in Crown(trunk, radius))
        {
            if (!CFPlanetRules.InBox(box, tile) || Kept(tile) || Height(tile) != level || plan.Pits.Contains(tile) ||
                plan.CaveMouths.Contains(tile) || plan.Slopes.ContainsKey(tile))
            {
                return false;
            }

            // Nothing beside the crown is higher or lower, so no slope climbs into it and it overhangs no edge.
            foreach (var side in Sides)
            {
                if (Height(tile + side) != level)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The rotation that turns a straight ramp to climb <paramref name="up"/>: unturned it climbs north, and a turn is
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

    /// <summary>
    /// The rotation that turns a corner piece to rise toward the diagonal <paramref name="up"/>: unturned it rises
    /// toward the north-east, and a quarter turn counter-clockwise toward the north-west.
    /// </summary>
    public static Angle CornerRotation(Vector2i up)
    {
        if (up == new Vector2i(-1, 1))
            return new Angle(Math.PI / 2);

        if (up == new Vector2i(-1, -1))
            return new Angle(Math.PI);

        if (up == new Vector2i(1, -1))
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
