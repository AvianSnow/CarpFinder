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
        LayLevel(gen, kinds, level, material, under, ground: false, drawn: true, hole: null, random);

        foreach (var stair in level.PlanStairs)
        {
            PlaceStair(shape, under, (stair.Tile, stair.Climb), BasementDepth, material.Stairs!.Value);
            KeepBasementStairClear(building, stair.Tile, stair.Climb);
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
        LayLevel(gen, kinds, level, material, under, ground: false, drawn: true, hole: null, random);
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

        Dig(shape, spot.Tile);
        building.Basement = level;
    }

    /// <summary>A basement stair's rings: round it below, and round its hole and its arrival on the ground.</summary>
    private static void KeepBasementStairClear(Building building, Vector2i tile, Vector2i climb)
    {
        KeepClear(building, BasementDepth, Around(tile));
        KeepClear(building, 0, Around(tile));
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
    /// keeps off what is kept clear and the doorways.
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
