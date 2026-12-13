using System.Linq;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Reads a <see cref="CFBuildingPlanPrototype"/> into its levels, and says what is wrong with one. Pure: no game, no
/// prototype manager, so a test can check any plan.
/// </summary>
/// <remarks>
/// The rules a plan keeps, which <see cref="Validate"/> checks:
/// <list type="bullet">
/// <item>Depths lie in −1 to 3, the ground floor 0 is drawn, and every floor is the same size.</item>
/// <item>The bottom row of the ground floor has a door, the front door.</item>
/// <item>Every mark is known: a structure mark, a digit listed in the plan's room kinds, or a letter of the legend.</item>
/// <item>A stair <c>^</c> has a hole <c>v</c> on the same tile one level up, and every hole a stair or ladder below.</item>
/// <item>A stair stands in a 3×3 ring of plain floor on its own level, and its hole in one on the level above.</item>
/// <item>A ladder <c>L</c> has a wall beside it to hang on. On its own level the tile before it and the two at its sides
/// are plain floor; on the level above the tile over the wall, where the climber steps off, and the two at its sides
/// are plain floor.</item>
/// <item>Every walkable tile reaches a door to the outside, a stair, a ladder or a hole on its own level.</item>
/// <item>A painted wall has floor on at least one side.</item>
/// </list>
/// Plain floor is <c>.</c> or a room digit: nothing stands on it.
/// </remarks>
public static class CFBuildingPlans
{
    public const int MinDepth = -1;
    public const int MaxDepth = 3;

    /// <summary>How far down a line of open floor counts when choosing which way a stair climbs.</summary>
    private const int ClimbLook = 4;

    /// <summary>North, east, south, west: the order ties are broken in.</summary>
    private static readonly Vector2i[] Ways = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    private const string Structure = "#=+/.^vLP ";

    public static CFParsedPlan Parse(CFBuildingPlanPrototype plan, CFBuildingPlanLegendPrototype legend)
    {
        return Parse(plan.Floors, legend);
    }

    /// <summary>Reads floors drawn as a plan's are, by depth, such as a room kind's layout as depth 0.</summary>
    public static CFParsedPlan Parse(IReadOnlyDictionary<int, List<string>> floors, CFBuildingPlanLegendPrototype legend)
    {
        var grid = new Grid(floors);
        var parsed = new CFParsedPlan { Width = grid.Width, Height = grid.Height };

        foreach (var depth in grid.Depths)
        {
            var level = new CFParsedLevel();
            parsed.Levels[depth] = level;

            foreach (var (tile, mark) in grid.Tiles(depth))
            {
                switch (mark)
                {
                    case '#':
                        level.Walls.Add(tile);
                        break;
                    case 'P':
                        level.Walls.Add(tile);
                        level.Paintings.Add(new CFPlanPainting(tile, PaintingInside(grid, legend, depth, tile)));
                        break;
                    case '=':
                        level.Windows.Add(tile);
                        break;
                    case '+':
                        level.Doors.Add(tile);
                        level.Floor.Add(tile);
                        break;
                    case '/':
                        level.Doorways.Add(tile);
                        level.Floor.Add(tile);
                        break;
                    case '.':
                        level.Floor.Add(tile);
                        break;
                    case 'v':
                        level.Holes.Add(tile);
                        break;
                    case '^':
                        level.Floor.Add(tile);
                        level.Stairs.Add(new CFHouseStair(tile, BestClimb(grid, depth, tile) ?? Ways[0], depth, Drawn: true));
                        break;
                    case 'L':
                        level.Floor.Add(tile);
                        level.Ladders.Add(new CFHouseLadder(tile, LadderFacing(grid, depth, tile) ?? Ways[0], depth));
                        break;
                    case ' ':
                        break;
                    default:
                        if (char.IsAsciiDigit(mark))
                        {
                            level.Floor.Add(tile);
                            level.RoomMarks.Add((tile, mark));
                        }
                        else if (legend.Furniture.TryGetValue(mark, out var entities))
                        {
                            level.Floor.Add(tile);
                            level.Furniture.Add(new CFPlanFurniture(tile, mark, entities));
                        }

                        break;
                }
            }
        }

        return parsed;
    }

    /// <summary>What is wrong with a plan, one line each. Empty means it is sound.</summary>
    public static List<string> Validate(CFBuildingPlanPrototype plan, CFBuildingPlanLegendPrototype legend)
    {
        var problems = new List<string>();

        foreach (var key in legend.Furniture.Keys)
        {
            if (Structure.Contains(key) || char.IsAsciiDigit(key))
                problems.Add($"the legend gives furniture to '{key}', which is a structure mark or a room digit");
        }

        if (plan.Floors.Count == 0)
        {
            problems.Add("it draws no floors");
            return problems;
        }

        foreach (var depth in plan.Floors.Keys)
        {
            if (depth < MinDepth || depth > MaxDepth)
                problems.Add($"floor {depth} is outside depths {MinDepth} to {MaxDepth}");
        }

        if (!plan.Floors.ContainsKey(0))
        {
            problems.Add("it draws no ground floor (depth 0)");
            return problems;
        }

        var grid = new Grid(plan.Floors);
        foreach (var depth in grid.Depths)
        {
            var rows = plan.Floors[depth];
            var width = rows.Count == 0 ? 0 : rows.Max(r => r.Length);
            if (rows.Count != grid.Height || width != grid.Width)
                problems.Add($"floor {depth} is {width}×{rows.Count}, where the plan is {grid.Width}×{grid.Height}");
        }

        foreach (var depth in grid.Depths)
        {
            foreach (var (tile, mark) in grid.Tiles(depth))
            {
                if (Structure.Contains(mark) || legend.Furniture.ContainsKey(mark))
                    continue;

                if (char.IsAsciiDigit(mark))
                {
                    if (!plan.RoomKinds.ContainsKey(mark))
                        problems.Add($"room digit '{mark}' at {tile} on floor {depth} has no room kind");

                    continue;
                }

                problems.Add($"unknown mark '{mark}' at {tile} on floor {depth}");
            }
        }

        var front = false;
        for (var x = 0; x < grid.Width; x++)
        {
            if (grid.At(0, new Vector2i(x, 0)) == '+')
                front = true;
        }

        if (!front)
            problems.Add("the ground floor's bottom row has no front door '+'");

        foreach (var depth in grid.Depths)
        {
            foreach (var (tile, mark) in grid.Tiles(depth))
            {
                switch (mark)
                {
                    case '^':
                        CheckStair(grid, depth, tile, problems);
                        break;
                    case 'L':
                        CheckLadder(grid, depth, tile, problems);
                        break;
                    case 'v':
                        var below = grid.At(depth - 1, tile);
                        if (below != '^' && below != 'L')
                            problems.Add($"hole at {tile} on floor {depth} has no stair or ladder below it");
                        break;
                    case 'P':
                        if (!Ways.Any(w => Walkable(legend, grid.At(depth, tile + w))))
                            problems.Add($"painted wall at {tile} on floor {depth} has no floor beside it");
                        break;
                }
            }

            CheckReach(grid, legend, depth, problems);
        }

        return problems;
    }

    private static void CheckStair(Grid grid, int depth, Vector2i tile, List<string> problems)
    {
        if (grid.At(depth + 1, tile) != 'v')
            problems.Add($"stair at {tile} on floor {depth} has no hole 'v' above it on floor {depth + 1}");

        foreach (var near in Around(tile))
        {
            if (near != tile && !Plain(grid.At(depth, near)))
            {
                problems.Add($"stair at {tile} on floor {depth} lacks its ring of plain floor (at {near})");
                break;
            }
        }

        if (grid.Has(depth + 1))
        {
            foreach (var near in Around(tile))
            {
                if (near != tile && !Plain(grid.At(depth + 1, near)))
                {
                    problems.Add($"stair at {tile} on floor {depth} lacks its ring of plain floor round its hole on floor {depth + 1} (at {near})");
                    break;
                }
            }
        }

        if (BestClimb(grid, depth, tile) == null)
            problems.Add($"stair at {tile} on floor {depth} has no way to climb with floor at both ends");
    }

    private static void CheckLadder(Grid grid, int depth, Vector2i tile, List<string> problems)
    {
        if (grid.At(depth + 1, tile) != 'v')
            problems.Add($"ladder at {tile} on floor {depth} has no hole 'v' above it on floor {depth + 1}");

        if (!Ways.Any(w => Wall(grid.At(depth, tile + w))))
        {
            problems.Add($"ladder at {tile} on floor {depth} has no wall beside it to hang on");
            return;
        }

        if (!Ways.Any(w => Wall(grid.At(depth, tile + w)) && LadderFits(grid, depth, tile, w)))
            problems.Add($"ladder at {tile} on floor {depth} has no wall with plain floor before it and plain floor to step off onto above");
    }

    /// <summary>
    /// Every walkable tile on the level must reach a door to the outside, a stair, a ladder or a hole, walking over
    /// floor, furniture, doors and doorways. A door on the outer edge is a way out only on the ground floor: upstairs it
    /// opens onto the air. A hole is somewhere to arrive from, not floor to walk across.
    /// </summary>
    private static void CheckReach(Grid grid, CFBuildingPlanLegendPrototype legend, int depth, List<string> problems)
    {
        var walkable = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        var seen = new HashSet<Vector2i>();
        foreach (var (tile, mark) in grid.Tiles(depth))
        {
            if (!Walkable(legend, mark))
                continue;

            if (mark != 'v')
                walkable.Add(tile);

            var anchor = mark is '^' or 'v' or 'L'
                || depth == 0 && mark is '+' or '/' && Ways.Any(w => grid.At(depth, tile + w) == ' ');
            if (anchor && seen.Add(tile))
                queue.Enqueue(tile);
        }

        while (queue.TryDequeue(out var tile))
        {
            foreach (var way in Ways)
            {
                var next = tile + way;
                if (walkable.Contains(next) && seen.Add(next))
                    queue.Enqueue(next);
            }
        }

        var lost = walkable.Where(t => !seen.Contains(t)).OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
        if (lost.Count > 0)
            problems.Add($"{lost.Count} tiles on floor {depth} reach no outside door, stair, ladder or hole, the first at {lost[0]}");
    }

    /// <summary>
    /// The way a stair climbs: toward the most open floor, with plain floor at both its ends. The arrival on the level
    /// above counts twice, the approach below once. Null when no way has floor at both ends.
    /// </summary>
    private static Vector2i? BestClimb(Grid grid, int depth, Vector2i tile)
    {
        Vector2i? best = null;
        var bestScore = -1;
        foreach (var way in Ways)
        {
            if (!Plain(grid.At(depth + 1, tile + way)) || !Plain(grid.At(depth, tile - way)))
                continue;

            var score = 2 * Run(grid, depth + 1, tile + way, way) + Run(grid, depth, tile - way, -way);
            if (score > bestScore)
            {
                best = way;
                bestScore = score;
            }
        }

        return best;
    }

    private static int Run(Grid grid, int depth, Vector2i from, Vector2i way)
    {
        var count = 0;
        while (count < ClimbLook && Plain(grid.At(depth, from + way * count)))
            count++;

        return count;
    }

    /// <summary>The wall a ladder hangs on: the first that fits the ladder rules, else the first wall, else none.</summary>
    private static Vector2i? LadderFacing(Grid grid, int depth, Vector2i tile)
    {
        Vector2i? first = null;
        foreach (var way in Ways)
        {
            if (!Wall(grid.At(depth, tile + way)))
                continue;

            if (LadderFits(grid, depth, tile, way))
                return way;

            first ??= way;
        }

        return first;
    }

    /// <summary>
    /// Whether a ladder on <paramref name="tile"/> hanging on the wall at <paramref name="facing"/> can be climbed: the
    /// tile before it and its two sides plain floor on its level, and the step-off over the wall and its two sides
    /// plain floor on the level above.
    /// </summary>
    private static bool LadderFits(Grid grid, int depth, Vector2i tile, Vector2i facing)
    {
        var side = new Vector2i(facing.Y, -facing.X);
        var stepOff = tile + facing;
        return Plain(grid.At(depth, tile - facing))
            && Plain(grid.At(depth, tile + side))
            && Plain(grid.At(depth, tile - side))
            && Plain(grid.At(depth + 1, stepOff))
            && Plain(grid.At(depth + 1, stepOff + side))
            && Plain(grid.At(depth + 1, stepOff - side));
    }

    private static Vector2i PaintingInside(Grid grid, CFBuildingPlanLegendPrototype legend, int depth, Vector2i tile)
    {
        foreach (var way in Ways)
        {
            if (Walkable(legend, grid.At(depth, tile + way)))
                return way;
        }

        return Vector2i.Zero;
    }

    private static IEnumerable<Vector2i> Around(Vector2i tile)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                yield return tile + new Vector2i(dx, dy);
            }
        }
    }

    /// <summary>Floor with nothing on it.</summary>
    private static bool Plain(char mark)
    {
        return mark == '.' || char.IsAsciiDigit(mark);
    }

    private static bool Wall(char mark)
    {
        return mark is '#' or 'P';
    }

    private static bool Walkable(CFBuildingPlanLegendPrototype legend, char mark)
    {
        return mark is '.' or '+' or '/' or '^' or 'v' or 'L'
            || char.IsAsciiDigit(mark)
            || legend.Furniture.ContainsKey(mark);
    }

    /// <summary>The drawing as characters by depth and tile, with a space outside it and on floors not drawn.</summary>
    private sealed class Grid
    {
        private readonly IReadOnlyDictionary<int, List<string>> _floors;
        public readonly int Width;
        public readonly int Height;

        public Grid(IReadOnlyDictionary<int, List<string>> floors)
        {
            _floors = floors;
            foreach (var rows in floors.Values)
            {
                Height = Math.Max(Height, rows.Count);
                foreach (var row in rows)
                {
                    Width = Math.Max(Width, row.Length);
                }
            }
        }

        public IEnumerable<int> Depths => _floors.Keys.OrderBy(d => d);

        public bool Has(int depth)
        {
            return _floors.ContainsKey(depth);
        }

        /// <summary>The mark at a tile. Rows are drawn top to bottom, so y counts up from the last row.</summary>
        public char At(int depth, Vector2i tile)
        {
            if (!_floors.TryGetValue(depth, out var rows) || tile.Y < 0 || tile.Y >= rows.Count || tile.X < 0)
                return ' ';

            var row = rows[rows.Count - 1 - tile.Y];
            return tile.X < row.Length ? row[tile.X] : ' ';
        }

        public IEnumerable<(Vector2i Tile, char Mark)> Tiles(int depth)
        {
            if (!_floors.TryGetValue(depth, out var rows))
                yield break;

            for (var y = 0; y < rows.Count; y++)
            {
                var row = rows[rows.Count - 1 - y];
                for (var x = 0; x < row.Length; x++)
                {
                    yield return (new Vector2i(x, y), row[x]);
                }
            }
        }
    }
}

/// <summary>A building plan read into tiles, by depth. x runs right, y up, (0, 0) the bottom left of the drawing.</summary>
public sealed class CFParsedPlan
{
    public int Width;
    public int Height;
    public readonly Dictionary<int, CFParsedLevel> Levels = new();
}

/// <summary>One floor of a parsed plan.</summary>
public sealed class CFParsedLevel
{
    /// <summary>Wall tiles, those with a painting among them.</summary>
    public readonly HashSet<Vector2i> Walls = new();
    public readonly HashSet<Vector2i> Windows = new();
    public readonly HashSet<Vector2i> Doors = new();
    public readonly HashSet<Vector2i> Doorways = new();

    /// <summary>Every tile that gets a floor: plain floor, furniture, doors, doorways, stairs, ladders.</summary>
    public readonly HashSet<Vector2i> Floor = new();

    /// <summary>The open tiles a stair or ladder from below comes through.</summary>
    public readonly HashSet<Vector2i> Holes = new();

    public readonly List<CFHouseStair> Stairs = new();
    public readonly List<CFHouseLadder> Ladders = new();
    public readonly List<CFPlanFurniture> Furniture = new();
    public readonly List<CFPlanPainting> Paintings = new();

    /// <summary>The floor tiles with a room-kind digit on them.</summary>
    public readonly List<(Vector2i Tile, char Mark)> RoomMarks = new();
}

/// <summary>A piece of furniture drawn in a plan: its tile, its letter, and what it may be.</summary>
public readonly record struct CFPlanFurniture(Vector2i Tile, char Mark, IReadOnlyList<EntProtoId> Entities);

/// <summary>A painted wall: the wall tile, and the way from it into the room the painting faces.</summary>
public readonly record struct CFPlanPainting(Vector2i Tile, Vector2i Inside);

/// <summary>A plan as the shaper takes it: the drawing, and the legend its letters are read with.</summary>
public readonly record struct CFBuildingPlanEntry(CFBuildingPlanPrototype Plan, CFBuildingPlanLegendPrototype Legend);
