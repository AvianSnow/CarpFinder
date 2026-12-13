using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Basements: one level below the ground, under a building, reached by a stair that stands below and climbs to the
/// ground floor, its hole an open tile of the ground floor. A plan that draws a basement has the one it draws; any other
/// building of a type with a <see cref="CFBuildingType.BasementChance"/> may get a cellar dug under it, one room the
/// size of its inside, walled with the generator's <see cref="CFHousesGenerator.BasementMaterial"/>. The stair keeps
/// the rings it keeps between storeys: plain floor round it below, and round its hole and its arrival on the ground.
/// Where no stair fits, a wall ladder does, hung on a pillar in the cellar. Only where the village is raised. Pure, like
/// the rest of the shaper.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>The depth of a basement.</summary>
    private const int BasementDepth = -1;

    /// <summary>
    /// Lays every building's basement: the one its plan draws, or at its type's chance a cellar dug under it. A
    /// hand-mapped building gets none, and nor does one whose basement material has neither a stair nor a ladder.
    /// </summary>
    private static void Basements(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        List<Building> buildings,
        CFSiteShape shape,
        System.Random random)
    {
        foreach (var building in buildings)
        {
            if (building.PrefabTag != null)
                continue;

            var material = BasementMaterial(gen, building);
            if (material.Stairs == null && material.Ladder == null)
                continue;

            if (building.DrawnBasement is { } drawn)
            {
                LayDrawnBasement(gen, kinds, building, drawn, material, shape, random);
                continue;
            }

            var chance = building.Type.BasementChance;
            if (chance <= 0f || random.NextDouble() >= chance)
                continue;

            DigCellar(gen, kinds, building, material, shape, random);
        }
    }

    /// <summary>
    /// What a building's basement is built of: the generator's basement material, filled in from the building's own
    /// where it leaves something out. It has no frames, windows or roof, which a wall under the ground never shows.
    /// </summary>
    private static CFHouseMaterial BasementMaterial(CFHousesGenerator gen, Building building)
    {
        var own = building.Material;
        var under = gen.BasementMaterial;
        return new CFHouseMaterial
        {
            Name = under?.Name ?? own.Name,
            Wall = under?.Wall ?? own.Wall,
            Doors = under is { Doors.Count: > 0 } ? under.Doors : own.Doors,
            Floors = under is { Floors.Count: > 0 } ? under.Floors : own.Floors,
            BrokenFloors = under != null ? under.BrokenFloors : own.BrokenFloors,
            Stairs = under?.Stairs ?? own.Stairs,
            Ladder = under?.Ladder ?? own.Ladder,
        };
    }

    /// <summary>The level below the ground, made the first time a basement needs it.</summary>
    private static CFSiteShape Underground(CFSiteShape shape)
    {
        if (!shape.Levels.TryGetValue(BasementDepth, out var under))
            shape.Levels[BasementDepth] = under = new CFSiteShape { WallIn = false };

        return under;
    }

    /// <summary>
    /// Lays the basement a plan draws, with its stairs and ladders, if the basement material has what it climbs by.
    /// Their holes on the ground floor, laid as floor with the rest, are dug open.
    /// </summary>
    private static void LayDrawnBasement(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        Building level,
        CFHouseMaterial material,
        CFSiteShape shape,
        System.Random random)
    {
        if (level.PlanStairs.Count > 0 && material.Stairs == null || level.PlanLadders.Count > 0 && material.Ladder == null)
            return;

        level.Material = material;
        var under = Underground(shape);
        LayLevel(gen, kinds, level, material, under, ground: false, drawn: true, holes: null, random);

        foreach (var stair in level.PlanStairs)
        {
            PlaceStair(shape, under, (stair.Tile, stair.Climb), BasementDepth, material.Stairs!.Value, drawn: true);
            KeepBasementStairClear(building, stair.Tile, stair.Climb, drawn: true);
            Dig(shape, stair.Tile);
        }

        foreach (var ladder in level.PlanLadders)
        {
            PlaceLadder(shape, under, ladder, material.Ladder!.Value);
            KeepLadderClear(building, ladder);
            Dig(shape, ladder.Tile);
        }

        building.Basement = level;
    }

    /// <summary>
    /// Digs a cellar under a building: one room under its inside, walled round, with a stair up to the ground floor
    /// where one fits with its rings, or else a wall ladder on a pillar. Nothing is dug where neither fits.
    /// </summary>
    private static void DigCellar(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        CFHouseMaterial material,
        CFSiteShape shape,
        System.Random random)
    {
        var cellar = CellarTiles(building);
        var stairs = material.Stairs != null ? CellarStairSpots(building, cellar) : new List<(Vector2i Tile, Vector2i Climb)>();
        var ladders = stairs.Count == 0 && material.Ladder != null
            ? CellarLadderSpots(building, cellar)
            : new List<(Vector2i Tile, Vector2i Climb)>();

        // A building that always has a basement (a tavern, a temple) still gets one where even the ladder's sides on
        // the ground floor are taken: then only its hole and the floor stepped off onto must be plain.
        if (stairs.Count == 0 && ladders.Count == 0 && material.Ladder != null && building.Type.BasementChance >= 1f)
            ladders = CellarLadderSpots(building, cellar, narrow: true);
        if (stairs.Count == 0 && ladders.Count == 0)
            return;

        var level = new Building
        {
            Footprint = building.Footprint,
            Front = building.Front,
            Type = building.Type,
            Material = material,
        };

        level.Inside.UnionWith(cellar);
        foreach (var tile in cellar)
        {
            foreach (var near in Around(tile))
            {
                if (!cellar.Contains(near))
                    level.Walls.Add(near);
            }
        }

        (Vector2i Tile, Vector2i Climb) spot;
        var ladder = stairs.Count == 0;
        if (ladder)
        {
            // The ladder hangs on a pillar of wall in the cellar, under the floor the climber steps off onto.
            spot = ladders[random.Next(ladders.Count)];
            var pillar = spot.Tile + spot.Climb;
            level.Inside.Remove(pillar);
            level.InnerWalls.Add(pillar);
        }
        else
        {
            spot = stairs[random.Next(stairs.Count)];
        }

        var kind = building.Type.Basement ?? building.Type.Rooms[^1];
        var room = new HashSet<Vector2i>(level.Inside);
        level.RoomTiles.Add(room);
        level.Rooms.Add((LargestRect(room), kind));

        var under = Underground(shape);
        LayLevel(gen, kinds, level, material, under, ground: false, drawn: true, holes: null, random);
        if (ladder)
        {
            var placed = new CFHouseLadder(spot.Tile, spot.Climb, BasementDepth);
            PlaceLadder(shape, under, placed, material.Ladder!.Value);
            KeepLadderClear(building, placed);
        }
        else
        {
            PlaceStair(shape, under, spot, BasementDepth, material.Stairs!.Value);
            KeepBasementStairClear(building, spot.Tile, spot.Climb);
        }

        // A ladder comes up through its one tile, a stair through its two-tile opening.
        foreach (var open in ClimbOpening(spot, ladder))
        {
            Dig(shape, open);
        }
        building.Basement = level;
    }

    /// <summary>
    /// A basement stair's rings: round it below, and round its opening and its arrival on the ground. A drawn stair's
    /// opening is the one tile its plan drew; any other's is two tiles (<see cref="StairOpening"/>).
    /// </summary>
    private static void KeepBasementStairClear(Building building, Vector2i tile, Vector2i climb, bool drawn = false)
    {
        KeepClear(building, BasementDepth, Around(tile));
        KeepClear(building, 0, drawn ? Around(tile) : AroundOpening(tile, climb));
        KeepClear(building, 0, Around(tile + climb));
    }

    /// <summary>Opens a tile of the ground floor: no floor, no ground, nothing to stand on.</summary>
    private static void Dig(CFSiteShape shape, Vector2i tile)
    {
        shape.Tiles.Remove(tile);
        shape.Floor.Remove(tile);
        shape.Walkable.Remove(tile);
        shape.Crossable.Remove(tile);
        shape.GroundTiles.Remove(tile);
        shape.Holes.Add(tile);
    }

    /// <summary>
    /// The tiles a cellar under the building takes: its footprint less the outer wall ring, and for a plan only what
    /// the drawing builds on, so a cellar under a building that is not a rectangle keeps under it.
    /// </summary>
    private static HashSet<Vector2i> CellarTiles(Building building)
    {
        var box = building.Footprint;
        var tiles = new HashSet<Vector2i>();
        for (var x = box.Left + 1; x < box.Right - 1; x++)
        {
            for (var y = box.Bottom + 1; y < box.Top - 1; y++)
            {
                var tile = new Vector2i(x, y);
                if (building.PlanId != null && (!building.Built.Contains(tile) || building.Walls.Contains(tile)))
                    continue;

                tiles.Add(tile);
            }
        }

        return tiles;
    }

    /// <summary>
    /// What a hole down to the cellar must keep off on the ground floor: whatever is kept clear already, what a plan
    /// sets out or hangs, the ring of a stair it draws, and the way up to a ladder it draws.
    /// </summary>
    private static HashSet<Vector2i> GroundBlocked(Building building)
    {
        var blocked = new HashSet<Vector2i>(building.Clear.GetValueOrDefault(0) ?? new HashSet<Vector2i>());
        blocked.UnionWith(building.CellarHoles);
        foreach (var piece in building.Furniture)
        {
            blocked.Add(piece.Tile);
        }

        foreach (var (wall, inside) in building.Paintings)
        {
            blocked.Add(wall + inside);
        }

        foreach (var stair in building.PlanStairs)
        {
            blocked.UnionWith(Around(stair.Tile));
        }

        foreach (var ladder in building.PlanLadders)
        {
            var side = new Vector2i(ladder.Facing.Y, -ladder.Facing.X);
            blocked.UnionWith(new[] { ladder.Tile, ladder.Approach, ladder.Tile + side, ladder.Tile - side });
        }

        return blocked;
    }

    /// <summary>
    /// Where a stair up from a cellar can go: a tile whose ring is in the cellar, and whose ring on the ground floor is
    /// plain room floor, clear of doorways, fallen walls and anything kept clear, climbing any way whose arrival's ring
    /// keeps off what is kept clear and the doorways, and whose opening's far ring, round the tile before its foot, is
    /// plain room floor too.
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> CellarStairSpots(Building building, HashSet<Vector2i> cellar)
    {
        var blocked = GroundBlocked(building);
        var spots = new List<(Vector2i Tile, Vector2i Climb)>();
        foreach (var tile in CFSiteTiles.Sorted(cellar))
        {
            if (!Around(tile).All(t => cellar.Contains(t) && PlainGround(building, blocked, t)))
                continue;

            foreach (var climb in CFSiteTiles.Cardinal)
            {
                if (Around(tile + climb).Any(t => blocked.Contains(t) || building.Doorways.Contains(t)))
                    continue;

                // The two-tile opening on the ground floor is ringed by plain room floor, so it never reaches a wall.
                if (!Around(tile - climb).All(t => PlainGround(building, blocked, t)))
                    continue;

                spots.Add((tile, climb));
            }
        }

        return spots;
    }

    /// <summary>
    /// Where a wall ladder up from a cellar can go, where no stair fits: a tile of the cellar with cellar before it, at
    /// its sides and at its facing, where a pillar of wall is set to hang it on, so long as the pillar cuts no part of
    /// the cellar off. On the ground floor its hole, and the tile over the pillar the climber steps off onto with the two
    /// at its sides, are plain room floor; when <paramref name="narrow"/>, the hole and the tile stepped off onto alone.
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> CellarLadderSpots(
        Building building,
        HashSet<Vector2i> cellar,
        bool narrow = false)
    {
        var blocked = GroundBlocked(building);
        var spots = new List<(Vector2i Tile, Vector2i Climb)>();
        foreach (var tile in CFSiteTiles.Sorted(cellar))
        {
            foreach (var facing in CFSiteTiles.Cardinal)
            {
                var side = new Vector2i(facing.Y, -facing.X);
                var pillar = tile + facing;
                var below = new[] { tile, tile - facing, tile + side, tile - side, pillar };
                var above = narrow ? new[] { tile, pillar } : new[] { tile, pillar, pillar + side, pillar - side };
                if (!below.All(cellar.Contains) || !above.All(t => PlainGround(building, blocked, t)))
                    continue;

                if (!Joined(cellar, pillar))
                    continue;

                spots.Add((tile, facing));
            }
        }

        return spots;
    }

    /// <summary>Whether a ground tile is plain room floor, kept off by nothing.</summary>
    private static bool PlainGround(Building building, HashSet<Vector2i> blocked, Vector2i tile)
    {
        return building.Inside.Contains(tile) && !building.Doorways.Contains(tile) && !building.Gaps.Contains(tile)
            && !blocked.Contains(tile);
    }

    /// <summary>Whether the tiles stay joined, walking side to side, with <paramref name="without"/> taken out.</summary>
    private static bool Joined(HashSet<Vector2i> tiles, Vector2i without)
    {
        var start = tiles.FirstOrDefault(t => t != without);
        var reached = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var at))
        {
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = at + step;
                if (next != without && tiles.Contains(next) && reached.Add(next))
                    queue.Enqueue(next);
            }
        }

        return reached.Count == tiles.Count - 1;
    }

    /// <summary>A place a tunnel can open into a basement: the wall tile left open, the way out through it, and the floor inside.</summary>
    private readonly record struct TunnelDoor(Building Building, Vector2i Wall, Vector2i Out, Vector2i Inside);

    /// <summary>
    /// Digs up to <see cref="CFHousesGenerator.BasementTunnels"/> tunnels between basements, each joining the two whose
    /// doorways are nearest of those not yet joined, so a basement is in one tunnel at most. A tunnel is three tiles
    /// wide, of the generator's tunnel floor, straight or with one bend, and opens at each end through a gap in a straight
    /// stretch of a cellar's outer wall. It keeps off every basement, every hole, everything kept clear below (the rings
    /// of the stairs, the ladders' clearances) and every other tunnel and its sides; a pair no tunnel fits between gets
    /// none. Its floor is kept clear, so no crate or encounter is put there, and it is in no room. It needs no wall of
    /// its own: the level's earth stands beside it. Deterministic, so it draws on no random stream.
    /// </summary>
    private static void Tunnels(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape)
    {
        if (gen.BasementTunnels <= 0 || !shape.Levels.TryGetValue(BasementDepth, out var under))
            return;

        var cellars = buildings.Where(b => b.Basement != null).ToList();
        if (cellars.Count < 2)
            return;

        var blocked = new HashSet<Vector2i>(shape.Holes);
        blocked.UnionWith(under.Floor);
        blocked.UnionWith(under.Tiles.Keys);
        blocked.UnionWith(under.Occupied);
        blocked.UnionWith(under.KeepClear);
        foreach (var placed in under.Entities)
        {
            blocked.Add(placed.Tile);
        }

        foreach (var building in buildings)
        {
            if (building.Clear.TryGetValue(BasementDepth, out var clear))
                blocked.UnionWith(clear);

            if (building.Basement is { } level)
            {
                blocked.UnionWith(level.Inside);
                blocked.UnionWith(level.Walls);
                blocked.UnionWith(level.InnerWalls);
            }
        }

        var doors = cellars.Select(b => TunnelDoors(b, under)).ToList();
        var joined = new HashSet<int>();
        for (var dug = 0; dug < gen.BasementTunnels; dug++)
        {
            (int Length, int A, int B, TunnelDoor From, TunnelDoor To, List<Vector2i> Tiles)? best = null;
            for (var a = 0; a < cellars.Count; a++)
            {
                if (joined.Contains(a))
                    continue;

                for (var b = a + 1; b < cellars.Count; b++)
                {
                    if (joined.Contains(b))
                        continue;

                    foreach (var from in doors[a])
                    {
                        foreach (var to in doors[b])
                        {
                            // Nearest doorways first: no route can be shorter than the walk between them.
                            var apart = Math.Abs(from.Wall.X - to.Wall.X) + Math.Abs(from.Wall.Y - to.Wall.Y);
                            if (best is { } so && apart >= so.Length)
                                continue;

                            if (TunnelRoute(from, to, blocked, shape) is { } tiles && (best == null || tiles.Count < best.Value.Length))
                                best = (tiles.Count, a, b, from, to, tiles);
                        }
                    }
                }
            }

            if (best is not { } found)
                return;

            joined.Add(found.A);
            joined.Add(found.B);
            DigTunnel(gen, under, found.From, found.To, found.Tiles, shape);

            // A later tunnel keeps a tile of earth from this one, and off its doorways.
            foreach (var tile in found.Tiles.Concat(new[] { found.From.Wall, found.To.Wall }))
            {
                blocked.UnionWith(Around(tile));
            }
        }
    }

    /// <summary>
    /// Where a tunnel can open into a basement: a tile of its outer wall in a straight stretch, with nothing beyond it
    /// that is the basement's, and plain floor of one of its rooms just inside, kept clear of nothing and no doorway.
    /// </summary>
    private static List<TunnelDoor> TunnelDoors(Building building, CFSiteShape under)
    {
        var level = building.Basement!;
        var clear = building.Clear.GetValueOrDefault(BasementDepth) ?? new HashSet<Vector2i>();
        var doors = new List<TunnelDoor>();
        foreach (var wall in CFSiteTiles.Sorted(level.Walls))
        {
            if (level.Paintings.ContainsKey(wall) || level.Doorways.Contains(wall))
                continue;

            foreach (var outward in CFSiteTiles.Cardinal)
            {
                var inside = wall - outward;
                var beyond = wall + outward;
                var side = new Vector2i(outward.Y, -outward.X);
                if (!level.Inside.Contains(inside) || level.Doorways.Contains(inside) || clear.Contains(inside)
                    || !under.Walkable.Contains(inside) || under.Occupied.Contains(inside)
                    || !level.Rooms.Any(r => In(r.Bounds, inside)))
                {
                    continue;
                }

                if (level.Inside.Contains(beyond) || level.Walls.Contains(beyond) || level.InnerWalls.Contains(beyond))
                    continue;

                if (!level.Walls.Contains(wall + side) || !level.Walls.Contains(wall - side))
                    continue;

                doors.Add(new TunnelDoor(building, wall, outward, inside));
            }
        }

        return doors;
    }

    /// <summary>
    /// The floor of a tunnel three wide from one doorway to another, straight where they face each other in line, or
    /// with one bend where they face across each other, each end running straight out of its doorway first. Null where
    /// neither fits, or a tile of it is blocked or outside the village.
    /// </summary>
    private static List<Vector2i>? TunnelRoute(TunnelDoor from, TunnelDoor to, HashSet<Vector2i> blocked, CFSiteShape shape)
    {
        var start = from.Wall + from.Out;
        var end = to.Wall + to.Out;
        var tiles = new HashSet<Vector2i>();

        void Segment(Vector2i a, Vector2i b, Vector2i step)
        {
            var side = new Vector2i(step.Y, -step.X);
            for (var at = a; ; at += step)
            {
                tiles.Add(at - side);
                tiles.Add(at);
                tiles.Add(at + side);
                if (at == b)
                    break;
            }
        }

        static int Dot(Vector2i a, Vector2i b) => a.X * b.X + a.Y * b.Y;

        if (from.Out == -to.Out)
        {
            // Straight: the two doorways face each other on one line.
            var offset = end - start;
            if (Dot(offset, new Vector2i(from.Out.Y, -from.Out.X)) != 0 || Dot(offset, from.Out) < 0)
                return null;

            Segment(start, end, from.Out);
        }
        else if (Dot(from.Out, to.Out) == 0)
        {
            // One bend: out of each doorway at least a tile, to the corner where the two lines meet.
            var corner = from.Out.X != 0 ? new Vector2i(end.X, start.Y) : new Vector2i(start.X, end.Y);
            if (Dot(corner - start, from.Out) < 1 || Dot(corner - end, to.Out) < 1)
                return null;

            Segment(start, corner, from.Out);
            Segment(end, corner, to.Out);
            tiles.UnionWith(Around(corner));
        }
        else
        {
            return null;
        }

        foreach (var tile in tiles)
        {
            if (blocked.Contains(tile) || shape.Extent is { } area && !In(area, tile))
                return null;
        }

        return CFSiteTiles.Sorted(tiles);
    }

    /// <summary>
    /// Digs a tunnel: its floor laid and kept clear, and at each end the wall tile taken away for a plain gap, with the
    /// floor just inside kept clear so nothing is set in the way.
    /// </summary>
    private static void DigTunnel(
        CFHousesGenerator gen,
        CFSiteShape under,
        TunnelDoor from,
        TunnelDoor to,
        List<Vector2i> tiles,
        CFSiteShape shape)
    {
        foreach (var tile in tiles)
        {
            under.Tiles[tile] = gen.TunnelFloor;
            under.Floor.Add(tile);
            under.Walkable.Add(tile);
            under.KeepClear.Add(tile);
        }

        foreach (var door in new[] { from, to })
        {
            under.Entities.RemoveAll(e => e.Tile == door.Wall);
            under.Occupied.Remove(door.Wall);
            under.Tiles[door.Wall] = gen.TunnelFloor;
            under.Floor.Add(door.Wall);
            under.Walkable.Add(door.Wall);
            door.Building.Basement!.Doorways.Add(door.Wall);
            KeepClear(door.Building, BasementDepth, new[] { door.Wall, door.Inside });
        }

        shape.Tunnels.Add(new CFSiteTunnel(BasementDepth, tiles, from.Wall, to.Wall));
    }

    /// <summary>
    /// Furnishes a building's basement: what its plan draws there first, then its room kind's things, leaving the
    /// rings round its stair and the way to its ladder empty. Its rooms go into the level's shape here.
    /// </summary>
    private static void DressBasement(
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        CFSiteShape shape,
        System.Random random)
    {
        if (building.Basement is not { } level || !shape.Levels.TryGetValue(BasementDepth, out var under))
            return;

        var clear = building.Clear.GetValueOrDefault(BasementDepth) ?? new HashSet<Vector2i>();
        PlaceDrawnFurniture(building, level, under, clear, random);

        var hung = new HashSet<Vector2i>();
        foreach (var (bounds, kindId) in level.Rooms)
        {
            kinds.TryGetValue(kindId, out var kind);
            var room = new CFSiteRoom(bounds, kind?.Encounter ?? true)
            {
                Kind = kindId,
                LootCrate = kind?.LootCrate,
                Back = -building.Front,
            };
            under.Rooms.Add(room);
            if (kind != null)
                CFRoomDresser.Dress(under, room, kind, level.Doorways, hung, random, clear);
        }
    }
}
