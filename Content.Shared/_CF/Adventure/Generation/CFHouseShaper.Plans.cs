using System.Linq;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Buildings laid from a hand-drawn plan (<see cref="CFBuildingPlanPrototype"/>). A plan building is a
/// <see cref="Building"/> like any other: its levels, walls, doors, rooms, stairs and ladders come from the drawing,
/// turned so the drawing's bottom row faces the street, and it then goes through the same passes as a procedural one:
/// its walls fall and its windows break on the ground floor, its upper floors lose tiles, it gets balconies and
/// bridges, its stairs keep their rings clear of crates, and it is roofed. Only the furniture is the plan's own, laid
/// where it is drawn in place of a room kind's. A floor drawn below the ground is its basement, laid where the village
/// is raised (<see cref="Basements"/>); elsewhere the hole down to it is laid as floor. Pure, like the rest of the shaper.
/// </summary>
public static partial class CFHouseShaper
{
    private static readonly IReadOnlyDictionary<string, CFBuildingPlanEntry> NoPlans = new Dictionary<string, CFBuildingPlanEntry>();

    /// <summary>The plans a village may use, read once for the whole village.</summary>
    private sealed class PlanBook
    {
        public readonly IReadOnlyDictionary<string, CFBuildingPlanEntry> Entries;
        public readonly Dictionary<string, CFParsedPlan> Parsed = new();

        /// <summary>Whether the village has upper levels: a plan with storeys is only laid where it does.</summary>
        public readonly bool Raise;

        /// <summary>For each plan that draws no basement, whether a cellar can be dug under it, once asked.</summary>
        public readonly Dictionary<string, bool> CellarFits = new();

        /// <summary>The levels the world has: a plan taller or deeper than this cannot stand.</summary>
        public readonly CFLevelBudget Budget;

        public PlanBook(IReadOnlyDictionary<string, CFBuildingPlanEntry>? plans, bool raise, CFLevelBudget budget)
        {
            Budget = budget;
            Entries = plans ?? NoPlans;
            Raise = raise;
            foreach (var (id, entry) in Entries)
            {
                Parsed[id] = CFBuildingPlans.Parse(entry.Plan, entry.Legend);
            }
        }
    }

    /// <summary>
    /// At the type's <see cref="CFBuildingType.PlanChance"/>, one of its plans that fits in <paramref name="left"/>
    /// tiles of the row, can stand in this village (one with storeys only where it is raised), and has a material with
    /// the stairs and ladders it draws. A type with no plans rolls nothing, so a village without plans comes out as it
    /// always did.
    /// </summary>
    private static string? PickPlan(CFHousesGenerator gen, CFBuildingType type, int left, PlanBook book, System.Random random)
    {
        if (type.Plans.Count == 0 || book.Entries.Count == 0)
            return null;

        // Plans that could ever stand here: a village with no upper levels takes only those drawn on one floor. When
        // none could, nothing is rolled, so such a village comes out as it did before it had plans.
        var usable = new List<(string Id, CFParsedPlan Parsed)>();
        foreach (var id in type.Plans)
        {
            if (!book.Parsed.TryGetValue(id.Id, out var parsed))
                continue;

            if (!book.Raise && parsed.Levels.Keys.Any(d => d > 0))
                continue;

            if (parsed.Levels.Keys.Any(d => d > book.Budget.Above - 1 || (d < 0 && book.Budget.Below < 1)))
                continue;

            if (PlanMaterials(gen, type, parsed).Count == 0)
                continue;

            // A type that always has a basement only takes a plan that draws one, or that one can be dug under.
            if (book.Raise && book.Budget.Below >= 1 && type.BasementChance >= 1f && !parsed.Levels.ContainsKey(-1) && !CellarFits(gen, type, id.Id, book))
                continue;

            usable.Add((id.Id, parsed));
        }

        if (usable.Count == 0 || random.NextDouble() >= type.PlanChance)
            return null;

        var fitting = new List<string>();
        foreach (var (id, parsed) in usable)
        {
            if (parsed.Width <= left)
                fitting.Add(id);
        }

        return fitting.Count == 0 ? null : fitting[random.Next(fitting.Count)];
    }

    /// <summary>
    /// Whether a cellar can be dug under a plan that draws none: its ground floor laid unturned on its own, and a stair
    /// or ladder spot looked for as <see cref="DigCellar"/> looks. Turning the plan changes no spot, and nothing a plan
    /// building's ground floor gets before its basement (fallen walls, the doors) is in the way of one.
    /// </summary>
    private static bool CellarFits(CFHousesGenerator gen, CFBuildingType type, string id, PlanBook book)
    {
        if (book.CellarFits.TryGetValue(id, out var fits))
            return fits;

        var parsed = book.Parsed[id];
        var building = new Building
        {
            Footprint = new Box2i(0, 0, parsed.Width, parsed.Height),
            Front = new Vector2i(0, -1),
            Type = type,
            PlanId = id,
            Plan = book.Entries[id],
        };

        fits = false;
        if (parsed.Levels.TryGetValue(0, out var ground))
        {
            FillPlanLevel(gen, building, building, ground, 0, new System.Random(0));
            var cellar = CellarTiles(building);
            fits = CellarStairSpots(building, cellar).Count > 0 || CellarLadderSpots(building, cellar).Count > 0;
        }

        book.CellarFits[id] = fits;
        return fits;
    }

    /// <summary>The type's materials that have the stair and the ladder the plan draws on its floors from the ground up.</summary>
    private static List<CFHouseMaterial> PlanMaterials(CFHousesGenerator gen, CFBuildingType type, CFParsedPlan parsed)
    {
        var levels = parsed.Levels.Where(kv => kv.Key >= 0).Select(kv => kv.Value).ToList();
        return Climbable(gen, type, levels.Any(l => l.Stairs.Count > 0), levels.Any(l => l.Ladders.Count > 0));
    }

    /// <summary>The materials a plan building laid already may be built of, by the stairs and ladders it was given.</summary>
    private static List<CFHouseMaterial> PlanMaterials(CFHousesGenerator gen, Building building)
    {
        var levels = building.Levels.Values.Prepend(building).ToList();
        return Climbable(gen, building.Type, levels.Any(l => l.PlanStairs.Count > 0), levels.Any(l => l.PlanLadders.Count > 0));
    }

    private static List<CFHouseMaterial> Climbable(CFHousesGenerator gen, CFBuildingType type, bool needStairs, bool needLadder)
    {
        return TypeMaterials(gen, type)
            .Where(m => m.Floors.Count > 0 && (!needStairs || m.Stairs != null) && (!needLadder || m.Ladder != null))
            .ToList();
    }

    /// <summary>
    /// Where a tile of the drawing lands: the drawing's bottom row on the building's street side, its left end on the
    /// left as seen from the street. The drawing is turned, never mirrored.
    /// </summary>
    private static Vector2i PlanToWorld(Building building, Vector2i tile)
    {
        var box = building.Footprint;
        return building.Front switch
        {
            { Y: < 0 } => new Vector2i(box.Left + tile.X, box.Bottom + tile.Y),
            { Y: > 0 } => new Vector2i(box.Right - 1 - tile.X, box.Top - 1 - tile.Y),
            { X: < 0 } => new Vector2i(box.Left + tile.Y, box.Top - 1 - tile.X),
            _ => new Vector2i(box.Right - 1 - tile.Y, box.Bottom + tile.X),
        };
    }

    /// <summary>A way in the drawing (a stair's climb, a ladder's wall) turned as <see cref="PlanToWorld"/> turns tiles.</summary>
    private static Vector2i PlanWay(Vector2i front, Vector2i way)
    {
        return front switch
        {
            { Y: < 0 } => way,
            { Y: > 0 } => -way,
            { X: < 0 } => new Vector2i(way.Y, -way.X),
            _ => new Vector2i(-way.Y, way.X),
        };
    }

    /// <summary>
    /// Reads the plan into the building and a <see cref="Building"/> for each storey above, in the village's tiles:
    /// walls (outer where a space or the drawing's edge is beside them, inner otherwise), windows, doors, rooms, stairs,
    /// ladders, furniture and paintings. Its storeys are its floors from the ground up.
    /// </summary>
    private static void LayPlan(CFHousesGenerator gen, Building building, string id, PlanBook book, System.Random random)
    {
        building.PlanId = id;
        building.Plan = book.Entries[id];
        var parsed = book.Parsed[id];

        var top = 0;
        foreach (var (depth, drawn) in parsed.Levels.OrderBy(l => l.Key))
        {
            // A basement only where the village is raised: elsewhere the hole down to it stays floor.
            if (depth < 0)
            {
                if (depth == -1 && book.Raise)
                {
                    building.DrawnBasement = new Building
                    {
                        Footprint = building.Footprint,
                        Front = building.Front,
                        Type = building.Type,
                        PlanId = id,
                        Plan = building.Plan,
                    };
                    FillPlanLevel(gen, building, building.DrawnBasement, drawn, depth, random);
                }

                continue;
            }

            var level = building;
            if (depth > 0)
            {
                level = new Building
                {
                    Footprint = building.Footprint,
                    Front = building.Front,
                    Type = building.Type,
                    PlanId = id,
                    Plan = building.Plan,
                };
                building.Levels[depth] = level;
            }

            FillPlanLevel(gen, building, level, drawn, depth, random);
            top = Math.Max(top, depth);
        }

        building.Storeys = top + 1;
    }

    private static void FillPlanLevel(
        CFHousesGenerator gen,
        Building building,
        Building level,
        CFParsedLevel drawn,
        int depth,
        System.Random random)
    {
        Vector2i World(Vector2i tile) => PlanToWorld(building, tile);
        var front = building.Front;

        var built = new HashSet<Vector2i>(drawn.Walls);
        built.UnionWith(drawn.Windows);
        built.UnionWith(drawn.Floor);
        built.UnionWith(drawn.Holes);
        foreach (var tile in built)
        {
            level.Built.Add(World(tile));
        }

        foreach (var tile in drawn.Walls.Concat(drawn.Windows))
        {
            var outer = false;
            for (var dx = -1; dx <= 1 && !outer; dx++)
            {
                for (var dy = -1; dy <= 1 && !outer; dy++)
                {
                    if (!built.Contains(tile + new Vector2i(dx, dy)))
                        outer = true;
                }
            }

            (outer ? level.Walls : level.InnerWalls).Add(World(tile));
        }

        foreach (var tile in drawn.Windows)
        {
            level.Windows.Add(World(tile));
        }

        foreach (var painting in drawn.Paintings)
        {
            level.Paintings[World(painting.Tile)] = PlanWay(front, painting.Inside);
        }

        foreach (var tile in drawn.Doors)
        {
            level.Doorways.Add(World(tile));
        }

        foreach (var tile in drawn.Doorways)
        {
            level.Doorways.Add(World(tile));
            level.OpenWays.Add(World(tile));
        }

        // The rooms' floor: everything walked on but the doors and doorways, and the holes, which a room goes round.
        var roomFloor = new HashSet<Vector2i>(drawn.Floor);
        roomFloor.ExceptWith(drawn.Doors);
        roomFloor.ExceptWith(drawn.Doorways);
        foreach (var tile in roomFloor)
        {
            level.Inside.Add(World(tile));
        }

        foreach (var tile in drawn.Holes)
        {
            roomFloor.Add(tile);
            if (depth == 0)
            {
                // The way down to the basement: laid as floor, and dug open if the basement is built.
                level.Inside.Add(World(tile));
                level.CellarHoles.Add(World(tile));
            }
            else
            {
                level.Holes.Add(World(tile));
            }
        }

        foreach (var stair in drawn.Stairs)
        {
            level.PlanStairs.Add(new CFHouseStair(World(stair.Tile), PlanWay(front, stair.Climb), depth, Drawn: true));
        }

        foreach (var ladder in drawn.Ladders)
        {
            level.PlanLadders.Add(new CFHouseLadder(World(ladder.Tile), PlanWay(front, ladder.Facing), depth));
        }

        foreach (var piece in drawn.Furniture)
        {
            level.Furniture.Add(new CFPlanFurniture(World(piece.Tile), piece.Mark, piece.Entities));
        }

        if (depth == 0)
        {
            var frontDoors = drawn.Doors.Where(t => t.Y == 0).OrderBy(t => t.X).ToList();
            if (frontDoors.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Building plan {building.Plan.Plan.ID} has no front door on the bottom row of its ground floor.");
            }

            building.Door = World(frontDoors[0]);
        }

        // Each room is the floor its walls and doors close in. A room digit names its kind; a room with none takes the
        // type's: its first for the room the front door opens into, the others in turn for the rest. Upstairs, one of
        // the village's upper room kinds.
        var marks = new Dictionary<Vector2i, char>();
        foreach (var (tile, mark) in drawn.RoomMarks)
        {
            marks[tile] = mark;
        }

        var seen = new HashSet<Vector2i>();
        var others = 0;
        var entry = building.Door - front;
        foreach (var start in CFSiteTiles.Sorted(roomFloor))
        {
            if (!seen.Add(start))
                continue;

            var region = new HashSet<Vector2i> { start };
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var at))
            {
                foreach (var step in CFSiteTiles.Cardinal)
                {
                    var next = at + step;
                    if (roomFloor.Contains(next) && seen.Add(next))
                    {
                        region.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            var world = region.Select(World).ToHashSet();
            ProtoId<CFSiteRoomPrototype> kind;
            var digit = CFSiteTiles.Sorted(region).Where(marks.ContainsKey).Select(t => marks[t]).FirstOrDefault();
            if (depth < 0 && building.Type.Basement is { } basement)
            {
                // A basement is its type's: a tavern's a cellar, a temple's a crypt, whatever the drawing names it.
                kind = basement;
            }
            else if (digit != default && building.Plan.Plan.RoomKinds.TryGetValue(digit, out var named))
            {
                kind = named;
            }
            else if (depth > 0 && gen.UpperRooms.Count > 0)
            {
                kind = gen.UpperRooms[random.Next(gen.UpperRooms.Count)];
            }
            else
            {
                var rooms = building.Type.Rooms;
                if (depth == 0 && world.Contains(entry) || rooms.Count == 1)
                {
                    kind = rooms[0];
                }
                else
                {
                    kind = rooms[1 + others % (rooms.Count - 1)];
                    others++;
                }
            }

            level.RoomTiles.Add(world);
            level.Rooms.Add((LargestRect(world), kind));
        }
    }

    /// <summary>
    /// The largest rectangle of tiles all in <paramref name="tiles"/>, with exclusive right and top: a room's bounds
    /// that hold only its own floor, however it is shaped. The first found wins a tie, so the same tiles give the same
    /// rectangle.
    /// </summary>
    private static Box2i LargestRect(HashSet<Vector2i> tiles)
    {
        var (min, max) = CFSiteTiles.Bounds(tiles);
        var left = min.X;
        var bottom = min.Y;
        var width = max.X - min.X + 1;
        var height = max.Y - min.Y + 1;

        // Counts of tiles in the set below and to the left, for each corner.
        var sums = new int[width + 1, height + 1];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var here = tiles.Contains(new Vector2i(left + x, bottom + y)) ? 1 : 0;
                sums[x + 1, y + 1] = here + sums[x, y + 1] + sums[x + 1, y] - sums[x, y];
            }
        }

        var best = new Box2i(left, bottom, left + 1, bottom + 1);
        var bestArea = 0;
        for (var x0 = 0; x0 < width; x0++)
        {
            for (var y0 = 0; y0 < height; y0++)
            {
                for (var x1 = x0 + 1; x1 <= width; x1++)
                {
                    for (var y1 = y0 + 1; y1 <= height; y1++)
                    {
                        var area = (x1 - x0) * (y1 - y0);
                        if (area <= bestArea)
                            continue;

                        var count = sums[x1, y1] - sums[x0, y1] - sums[x1, y0] + sums[x0, y0];
                        if (count != area)
                            continue;

                        bestArea = area;
                        best = new Box2i(left + x0, bottom + y0, left + x1, bottom + y1);
                    }
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Raises a building from a plan: each storey it draws laid on its level, the stairs and ladders it draws placed on
    /// every level with the tiles round them kept clear (a stair's ring, its hole's and its arrival's; a ladder's way
    /// up and its step-off), and each storey's floor fallen through here and there as a procedural storey's is, with
    /// what the plan furnishes left standing.
    /// </summary>
    private static void RaisePlan(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        CFSiteShape shape,
        System.Random random)
    {
        var material = building.Material;
        for (var depth = 1; depth < building.Storeys; depth++)
        {
            if (!shape.Levels.TryGetValue(depth, out var up))
                shape.Levels[depth] = up = new CFSiteShape { WallIn = false };

            Realize(gen, kinds, building.Levels[depth], material, up, holes: null, drawn: true, random);
        }

        for (var depth = 0; depth < building.Storeys - 1; depth++)
        {
            var level = depth == 0 ? building : building.Levels[depth];
            var on = depth == 0 ? shape : shape.Levels[depth];
            foreach (var stair in level.PlanStairs)
            {
                PlaceStair(shape, on, (stair.Tile, stair.Climb), depth, material.Stairs!.Value, drawn: true);
                KeepClear(building, depth, Around(stair.Tile));
                KeepClear(building, depth + 1, Around(stair.Tile));
                KeepClear(building, depth + 1, Around(stair.Tile + stair.Climb));
            }

            foreach (var ladder in level.PlanLadders)
            {
                PlaceLadder(shape, on, ladder, material.Ladder!.Value);
                KeepLadderClear(building, ladder);
            }
        }

        for (var depth = 1; depth < building.Storeys; depth++)
        {
            var below = depth == 1 ? building : building.Levels[depth - 1];
            var level = building.Levels[depth];
            var arrived = Climbs(below);
            var leaving = Climbs(level);
            var keep = new HashSet<Vector2i>(level.Furniture.Select(f => f.Tile));
            foreach (var (wall, inside) in level.Paintings)
            {
                keep.Add(wall + inside);
            }

            CutHoles(gen, level, shape.Levels[depth], arrived, leaving, keep, random);
        }
    }

    /// <summary>A level's stairs and ladders up as climbs: a ladder climbs toward its wall, and steps off over it.</summary>
    private static List<(Vector2i Tile, Vector2i Climb)> Climbs(Building level)
    {
        var climbs = new List<(Vector2i Tile, Vector2i Climb)>();
        foreach (var stair in level.PlanStairs)
        {
            climbs.Add((stair.Tile, stair.Climb));
        }

        foreach (var ladder in level.PlanLadders)
        {
            climbs.Add((ladder.Tile, ladder.Facing));
        }

        return climbs;
    }

    /// <summary>
    /// Furnishes a building from a plan where its plan draws things, on every level laid, and hangs its paintings from
    /// the floor in front of their walls. Nothing goes where the way must stay clear, nor on floor that has fallen
    /// away. Pieces are turned as <see cref="CFRoomDresser.DrawnFacing"/> says. The upper rooms are put in their level's shape here, as a procedural building's are.
    /// </summary>
    private static void DressPlan(
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        CFSiteShape shape,
        System.Random random)
    {
        var paintings = building.Plan.Legend.Painting;
        for (var depth = 0; depth < building.Storeys; depth++)
        {
            var level = depth == 0 ? building : building.Levels.GetValueOrDefault(depth);
            var on = depth == 0 ? shape : shape.Levels.GetValueOrDefault(depth);
            if (level == null || on == null)
                continue;

            var clear = building.Clear.GetValueOrDefault(depth) ?? new HashSet<Vector2i>();
            if (depth > 0)
            {
                foreach (var (bounds, kindId) in level.Rooms)
                {
                    kinds.TryGetValue(kindId, out var kind);
                    on.Rooms.Add(new CFSiteRoom(bounds, kind?.Encounter ?? true)
                    {
                        Kind = kindId,
                        LootCrate = kind?.LootCrate,
                        Back = -building.Front,
                    });
                }
            }

            PlaceDrawnFurniture(building, level, on, clear, random);

            if (paintings.Count == 0)
                continue;

            foreach (var (wall, inside) in level.Paintings.OrderBy(p => p.Key.X).ThenBy(p => p.Key.Y))
            {
                var tile = wall + inside;
                if (clear.Contains(tile) || !on.Floor.Contains(tile))
                    continue;

                on.Place(tile, paintings[random.Next(paintings.Count)], solid: false, CFSiteTiles.Facing(-inside));
            }
        }
    }

    /// <summary>
    /// Sets out what a plan draws on one level, where it is drawn: nothing where the way must stay clear, nor on floor
    /// that has fallen away. Each piece is turned as <see cref="CFRoomDresser.DrawnFacing"/> says: a chair faces the
    /// table beside it, or the building's back like a pew; a shelf, cabinet or furnace has its back to the wall; the rest
    /// are not turned.
    /// </summary>
    private static void PlaceDrawnFurniture(
        Building building,
        Building level,
        CFSiteShape on,
        HashSet<Vector2i> clear,
        System.Random random)
    {
        var tables = level.Furniture.Where(f => f.Mark == 'T').Select(f => f.Tile).ToHashSet();
        foreach (var piece in level.Furniture)
        {
            if (piece.Entities.Count == 0 || clear.Contains(piece.Tile) || !on.Walkable.Contains(piece.Tile)
                || on.Occupied.Contains(piece.Tile))
            {
                continue;
            }

            Vector2i? wall = null;
            foreach (var side in CFSiteTiles.Cardinal)
            {
                var next = piece.Tile + side;
                if (level.Walls.Contains(next) || level.InnerWalls.Contains(next))
                {
                    wall = side;
                    break;
                }
            }

            var rotation = CFRoomDresser.DrawnFacing(piece.Mark, piece.Tile, tables, -building.Front, wall);
            on.Place(piece.Tile, piece.Entities[random.Next(piece.Entities.Count)], solid: piece.Mark != '*', rotation);
        }
    }
}
