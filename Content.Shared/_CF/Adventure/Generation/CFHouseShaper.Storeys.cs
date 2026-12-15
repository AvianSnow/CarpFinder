using System.Linq;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// The upper storeys of a raised building: floors, walls and rooms laid on a shape of their own per depth, and the stair
/// up from each storey. Pure, like the rest of the shaper.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>
    /// Raises every building that rolled more than one storey. Each storey is laid out like the ground floor (its rooms
    /// from the generator's upper room kinds, no front door and no fallen walls), and a stair joins each to the one
    /// below: in any room, ringed by a tile of empty floor on both storeys. Where no stair fits, a wall ladder does, if
    /// the material has one: on an inner wall (<see cref="LadderSpots"/>), else on a pillar of wall raised for it in a
    /// room (<see cref="PillarSpots"/>). A building with nowhere for either loses that storey and the
    /// ones above it, and is roofed flat later like any building of one storey. A building laid from a plan has the
    /// storeys, stairs and ladders its plan drew (<see cref="RaisePlan"/>).
    /// </summary>
    private static void Storeys(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        List<Building> buildings,
        CFSiteShape shape,
        System.Random random)
    {
        foreach (var building in buildings)
        {
            if (building.PlanId != null)
            {
                RaisePlan(gen, kinds, building, shape, random);
                continue;
            }

            var wanted = building.Storeys;
            if (wanted <= 1 || building.PrefabTag != null)
                continue;

            building.Storeys = 1;
            if ((building.Material.Stairs != null || building.Material.Ladder != null) && gen.UpperRooms.Count > 0)
                Raise(gen, kinds, building, wanted, shape, random);
        }
    }

    /// <summary>How many times an upper storey is laid again when no stair or ladder reaches it, before a last try as a loft.</summary>
    private const int UpperAttempts = 4;

    private static void Raise(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        int wanted,
        CFSiteShape shape,
        System.Random random)
    {
        // levels[0] is the ground floor. Nothing is furnished yet: each stair marks the tiles round it, and round the
        // hole and the arrival above it, to be left empty when the rooms are. A ladder's climb is the way to its wall,
        // so its arrival, Tile + Climb, is where the climber steps off.
        var levels = new List<Building> { building };
        var climbs = new List<(Vector2i Tile, Vector2i Climb)>();
        var ladders = new List<bool>();

        for (var s = 1; s < wanted; s++)
        {
            // The storey above is laid afresh a few times when nothing climbs to it: its walls fall elsewhere each time.
            // The last time it is one room, a loft, which in a small house leaves room for a ladder or a stair where
            // walls between little rooms left none.
            Building? upper = null;
            var spots = new List<(Vector2i Tile, Vector2i Climb)>();
            var ladder = false;
            var stairSpot = false;
            var pillar = false;
            for (var attempt = 0; attempt <= UpperAttempts && spots.Count == 0; attempt++)
            {
                // A layout that does not fit is tried again like one nothing climbs to, so the loft still gets its turn.
                if (LayUpper(gen, kinds, building, s < wanted - 1, random, loft: attempt == UpperAttempts) is not { } tried)
                    continue;

                upper = tried;
                ladder = false;
                if (building.Material.Stairs != null)
                    spots = StairSpots(building, levels[s - 1], upper, s - 1);

                stairSpot |= spots.Count > 0;
                if (spots.Count == 0 && building.Material.Ladder != null)
                {
                    spots = LadderSpots(building, levels[s - 1], upper, s - 1);
                    ladder = true;
                    pillar = false;
                    if (spots.Count == 0)
                    {
                        spots = PillarSpots(building, levels[s - 1], upper, s - 1, shape, s >= 2 ? ClimbOpening(climbs[s - 2], ladders[s - 2]) : null);
                        pillar = spots.Count > 0;
                    }
                }
            }

            if (upper == null || spots.Count == 0)
            {
                shape.Rises.Add(new CFHouseRise(building.Footprint, s - 1, stairSpot, CFHouseClimb.None));
                break;
            }

            shape.Rises.Add(new CFHouseRise(building.Footprint, s - 1, stairSpot, ladder ? CFHouseClimb.Ladder : CFHouseClimb.Stair));

            var spot = spots[random.Next(spots.Count)];
            if (ladder)
            {
                if (pillar)
                    RaisePillar(building, levels[s - 1], shape, spot.Tile + spot.Climb, s - 1);

                KeepLadderClear(building, new CFHouseLadder(spot.Tile, spot.Climb, s - 1));
            }
            else
            {
                // On its own storey the stair has a ring of empty floor round it. Above, the two-tile opening has its
                // ring, and the arrival its own, so there is room to walk off the top.
                KeepClear(building, s - 1, Around(spot.Tile));
                KeepClear(building, s, AroundOpening(spot.Tile, spot.Climb));
                KeepClear(building, s, Around(spot.Tile + spot.Climb));
            }

            levels.Add(upper);
            climbs.Add(spot);
            ladders.Add(ladder);
        }

        if (levels.Count == 1)
            return;

        building.Storeys = levels.Count;
        for (var s = 1; s < levels.Count; s++)
        {
            building.Levels[s] = levels[s];
        }

        PlaceClimb(shape, shape, building.Material, climbs[0], ladders[0], 0);

        for (var s = 1; s < levels.Count; s++)
        {
            if (!shape.Levels.TryGetValue(s, out var up))
                shape.Levels[s] = up = new CFSiteShape { WallIn = false };

            Realize(gen, kinds, levels[s], building.Material, up, ClimbOpening(climbs[s - 1], ladders[s - 1]), drawn: false, random);
            if (s < climbs.Count)
                PlaceClimb(shape, up, building.Material, climbs[s], ladders[s], s);

            var leaving = new List<(Vector2i Tile, Vector2i Climb)>();
            if (s < climbs.Count)
                leaving.Add(climbs[s]);

            CutHoles(gen, levels[s], up, new List<(Vector2i Tile, Vector2i Climb)> { climbs[s - 1] }, leaving, null, random);
        }
    }

    private static void PlaceClimb(
        CFSiteShape ground,
        CFSiteShape on,
        CFHouseMaterial material,
        (Vector2i Tile, Vector2i Climb) climb,
        bool ladder,
        int depth)
    {
        if (ladder)
            PlaceLadder(ground, on, new CFHouseLadder(climb.Tile, climb.Climb, depth), material.Ladder!.Value);
        else
            PlaceStair(ground, on, climb, depth, material.Stairs!.Value);
    }

    private static void PlaceLadder(CFSiteShape ground, CFSiteShape on, CFHouseLadder ladder, EntProtoId id)
    {
        on.Place(ladder.Tile, id, solid: false, CFSiteTiles.Facing(ladder.Facing));
        ground.Ladders.Add(ladder);
    }

    /// <summary>
    /// What a ladder needs left empty: on its own level its tile, the tile it is climbed from and the two at its sides;
    /// above, the tile the climber steps off onto, over the wall, and the two at its sides.
    /// </summary>
    private static void KeepLadderClear(Building building, CFHouseLadder ladder)
    {
        var side = new Vector2i(ladder.Facing.Y, -ladder.Facing.X);
        KeepClear(building, ladder.Depth, new[] { ladder.Tile, ladder.Approach, ladder.Tile + side, ladder.Tile - side });
        KeepClear(building, ladder.Depth + 1, new[] { ladder.Tile, ladder.StepOff, ladder.StepOff + side, ladder.StepOff - side });
    }

    /// <summary>
    /// Where a wall ladder from <paramref name="lo"/> up to <paramref name="hi"/> can go, for a building no stair fits:
    /// a tile of a room below with a wall at its facing, plain room floor before it and at its sides, and above the
    /// tile open to cut the hole in and plain room floor over the wall and at its sides to step off onto. An outer wall
    /// never fits, since above it is outer wall again, so a ladder hangs on an inner wall, or on a pillar
    /// (<see cref="PillarSpots"/>).
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> LadderSpots(Building building, Building lo, Building hi, int loDepth)
    {
        var loClear = building.Clear.GetValueOrDefault(loDepth) ?? new HashSet<Vector2i>();
        var spots = new List<(Vector2i, Vector2i)>();

        bool Below(Vector2i t) => lo.Inside.Contains(t) && !lo.Doorways.Contains(t) && !building.Gaps.Contains(t) && !loClear.Contains(t);
        bool Above(Vector2i t) => hi.Inside.Contains(t) && !hi.Doorways.Contains(t);

        for (var r = 0; r < lo.Rooms.Count; r++)
        {
            var bounds = lo.Rooms[r].Bounds;
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    foreach (var facing in CFSiteTiles.Cardinal)
                    {
                        var wall = tile + facing;
                        if (!lo.InnerWalls.Contains(wall) && !lo.Walls.Contains(wall))
                            continue;

                        var side = new Vector2i(facing.Y, -facing.X);
                        if (Below(tile) && Below(tile - facing) && Below(tile + side) && Below(tile - side)
                            && Above(tile) && Above(wall) && Above(wall + side) && Above(wall - side))
                        {
                            spots.Add((tile, facing));
                        }
                    }
                }
            }
        }

        return spots;
    }

    /// <summary>
    /// Where a ladder can go against a pillar of wall raised for it in a room below, for a building with no inner wall
    /// to hang one on, as a cellar's ladder does: the pillar and the ladder's tile on plain room floor outside every ring,
    /// the tile before it and the two at its sides plain room floor too (they may share a ring, being only kept empty),
    /// the room still joined round the pillar and the pillar beside no doorway or fallen wall; above, the tile open to
    /// cut the hole in and plain room floor over the pillar and at its sides to step off onto. A pillar is raised after
    /// the walls fell, so it never falls.
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> PillarSpots(
        Building building,
        Building lo,
        Building hi,
        int loDepth,
        CFSiteShape shape,
        Vector2i[]? holes)
    {
        var loClear = building.Clear.GetValueOrDefault(loDepth) ?? new HashSet<Vector2i>();
        var spots = new List<(Vector2i, Vector2i)>();

        // Plain floor: no hole (the opening the climb below comes up through, or on the ground one dug down to a basement).
        // The ladder and its pillar keep off every ring; the floor before the ladder and at its sides is only to be
        // left empty, so it may share another climb's ring, which is empty floor too.
        bool Plain(Vector2i t) => lo.Inside.Contains(t) && !lo.Doorways.Contains(t) && !building.Gaps.Contains(t)
            && (holes == null || Array.IndexOf(holes, t) < 0) && (loDepth != 0 || shape.Walkable.Contains(t));
        bool Below(Vector2i t) => Plain(t) && !loClear.Contains(t);
        bool Above(Vector2i t) => hi.Inside.Contains(t) && !hi.Doorways.Contains(t);

        // The fallen walls and the front door are the ground's; a storey's way in is the stair or ladder below.
        bool ByAWay(Vector2i t)
        {
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = t + step;
                if (lo.Doorways.Contains(next) || loDepth == 0 && (building.Gaps.Contains(next) || next == lo.Door))
                    return true;
            }

            return false;
        }

        for (var r = 0; r < lo.Rooms.Count; r++)
        {
            var bounds = lo.Rooms[r].Bounds;
            var room = new HashSet<Vector2i>();
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    if (lo.Inside.Contains(new Vector2i(x, y)))
                        room.Add(new Vector2i(x, y));
                }
            }

            foreach (var tile in CFSiteTiles.Sorted(room))
            {
                foreach (var facing in CFSiteTiles.Cardinal)
                {
                    var pillar = tile + facing;
                    var side = new Vector2i(facing.Y, -facing.X);
                    if (!room.Contains(pillar) || !Below(pillar) || ByAWay(pillar))
                        continue;

                    if (!(Below(tile) && Plain(tile - facing) && Plain(tile + side) && Plain(tile - side)))
                        continue;

                    if (!(Above(tile) && Above(pillar) && Above(pillar + side) && Above(pillar - side)))
                        continue;

                    if (!Joined(room, pillar))
                        continue;

                    spots.Add((tile, facing));
                }
            }
        }

        return spots;
    }

    /// <summary>
    /// Raises a ladder's pillar of wall on <paramref name="lo"/>. The ground is already laid, so there the wall goes
    /// straight into the shape; an upper storey is laid later, and lays it as an inner wall.
    /// </summary>
    private static void RaisePillar(Building building, Building lo, CFSiteShape shape, Vector2i pillar, int depth)
    {
        lo.Inside.Remove(pillar);
        lo.InnerWalls.Add(pillar);
        if (depth != 0)
            return;

        shape.Walkable.Remove(pillar);
        shape.Place(pillar, building.Material.Wall, solid: true);
    }

    /// <summary>
    /// Ruins an upper floor: each inside tile may fall away at <see cref="CFHousesGenerator.FloorHoleChance"/>, unless that
    /// would leave a room unreachable on foot from the arrival of the first stair or ladder below, or cut off a stair or
    /// ladder up. Nothing within a tile of any of their tiles or arrivals is touched, nor anything in
    /// <paramref name="keep"/>. A ladder's climb is the way to its wall, so its arrival is where the climber steps off.
    /// </summary>
    private static void CutHoles(
        CFHousesGenerator gen,
        Building level,
        CFSiteShape up,
        List<(Vector2i Tile, Vector2i Climb)> arrived,
        List<(Vector2i Tile, Vector2i Climb)> leaving,
        HashSet<Vector2i>? keep,
        System.Random random)
    {
        if (gen.FloorHoleChance <= 0 || arrived.Count == 0)
            return;

        var arrival = arrived[0].Tile + arrived[0].Climb;
        var protect = new HashSet<Vector2i>();
        // A stair's opening runs back from its tile to the tile before its foot, so that ring is kept too; for a
        // ladder, whose climb is the way to its wall, it is only a tile more left whole.
        foreach (var climb in arrived.Concat(leaving))
        {
            protect.UnionWith(AroundOpening(climb.Tile, climb.Climb));
            protect.UnionWith(Around(climb.Tile + climb.Climb));
        }

        if (keep != null)
            protect.UnionWith(keep);

        var stairs = leaving.Select(l => l.Tile).ToList();
        foreach (var tile in CFSiteTiles.Sorted(level.Inside))
        {
            if (protect.Contains(tile) || level.Doorways.Contains(tile) || !up.Floor.Contains(tile))
                continue;

            if (random.NextDouble() >= gen.FloorHoleChance)
                continue;

            if (!StillReaches(level, up, arrival, stairs, tile))
                continue;

            up.Floor.Remove(tile);
            up.Walkable.Remove(tile);
            up.Tiles.Remove(tile);
        }
    }

    /// <summary>
    /// Whether, without <paramref name="hole"/>, all the floor and every room of the level still has a tile reached on foot from
    /// <paramref name="arrival"/> and each stair or ladder up still has a reached tile beside it.
    /// </summary>
    private static bool StillReaches(Building level, CFSiteShape up, Vector2i arrival, List<Vector2i> stairs, Vector2i hole)
    {
        var reached = new HashSet<Vector2i> { arrival };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(arrival);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var next = at + step;
                if (next != hole && (up.Walkable.Contains(next) || up.Crossable.Contains(next)) && reached.Add(next))
                    queue.Enqueue(next);
            }
        }

        // No pocket of floor is left stranded behind a hole, either.
        foreach (var tile in level.Inside)
        {
            if (tile != hole && up.Walkable.Contains(tile) && !reached.Contains(tile))
                return false;
        }

        foreach (var (bounds, _) in level.Rooms)
        {
            var any = false;
            foreach (var tile in reached)
            {
                if (In(bounds, tile))
                {
                    any = true;
                    break;
                }
            }

            if (!any)
                return false;
        }

        foreach (var at2 in stairs)
        {
            var beside = false;
            foreach (var step in CFSiteTiles.Cardinal)
            {
                if (reached.Contains(at2 + step))
                    beside = true;
            }

            if (!beside)
                return false;
        }

        return true;
    }

    private static void PlaceStair(
        CFSiteShape ground,
        CFSiteShape on,
        (Vector2i Tile, Vector2i Climb) stair,
        int depth,
        EntProtoId id,
        bool drawn = false)
    {
        on.Place(stair.Tile, id, solid: true, Turn(-stair.Climb));
        ground.Stairs.Add(new CFHouseStair(stair.Tile, stair.Climb, depth, drawn));
    }

    /// <summary>
    /// Lays a rail round the opening above every stair the shaper placed, on the level above it, turned as the stair is
    /// so its open end faces the arrival. It goes on the stair's own tile and reaches back over the other open tile.
    /// A drawn stair's opening is one tile, which the rail would not fit, so it gets none.
    /// </summary>
    private static void OutlineStairs(CFSiteShape shape, EntProtoId outline)
    {
        foreach (var stair in shape.Stairs)
        {
            if (stair.Drawn)
                continue;

            var above = stair.Depth + 1;
            var on = above == 0 ? shape : shape.Levels.GetValueOrDefault(above);
            on?.Place(stair.Tile, outline, solid: false, Turn(-stair.Climb));
        }
    }

    /// <summary>
    /// The opening one level above a stair the shaper places:the stair's own tile and the one before its foot,
    /// <c>tile - climb</c>, so the opening runs two tiles along the way it climbs and whoever walks up it has the
    /// level above open over their head from the foot. The arrival, <c>tile + climb</c>, stays floor.
    /// </summary>
    public static Vector2i[] StairOpening(Vector2i tile, Vector2i climb)
    {
        return new[] { tile, tile - climb };
    }

    /// <summary>
    /// The tiles left open above a climb: a stair's two-tile opening, or the one tile over a ladder.
    /// </summary>
    private static Vector2i[] ClimbOpening((Vector2i Tile, Vector2i Climb) climb, bool ladder)
    {
        return ladder ? new[] { climb.Tile } : StairOpening(climb.Tile, climb.Climb);
    }

    /// <summary>The tiles round a stair's opening above it: the 3×4 block round both open tiles.</summary>
    private static IEnumerable<Vector2i> AroundOpening(Vector2i tile, Vector2i climb)
    {
        return Around(tile).Concat(Around(tile - climb)).Distinct();
    }

    /// <summary>The tile and the eight about it.</summary>
    private static IEnumerable<Vector2i> Around(Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                yield return tile + new Vector2i(x, y);
            }
        }
    }

    /// <summary>
    /// One upper storey's layout over the same footprint: the generator's upper rooms (two or three unless it is the top
    /// storey, which may be one, or one for a <paramref name="loft"/>), split as the ground floor is. It has no front door.
    /// </summary>
    private static Building? LayUpper(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building ground,
        bool needBack,
        System.Random random,
        bool loft = false)
    {
        var count = loft ? 1 : needBack ? 2 + random.Next(2) : 1 + random.Next(3);
        var rooms = new List<ProtoId<CFSiteRoomPrototype>>();
        for (var i = 0; i < count; i++)
        {
            rooms.Add(gen.UpperRooms[random.Next(gen.UpperRooms.Count)]);
        }

        var level = new Building
        {
            Footprint = ground.Footprint,
            Front = ground.Front,
            Type = ground.Type,
            Material = ground.Material,
        };

        if (!Lay(level, rooms, random, kinds))
            return null;

        level.Doorways.Remove(level.Door);
        return level;
    }

    /// <summary>
    /// Where a stair from <paramref name="lo"/> (at depth <paramref name="loDepth"/>) up to <paramref name="hi"/> can go:
    /// a tile in any room of the lower storey, climbing any way, with a ring of plain floor round it on both storeys.
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> StairSpots(Building building, Building lo, Building hi, int loDepth)
    {
        var loClear = building.Clear.GetValueOrDefault(loDepth) ?? new HashSet<Vector2i>();
        var spots = new List<(Vector2i, Vector2i)>();
        for (var r = 0; r < lo.Rooms.Count; r++)
        {
            var bounds = lo.Rooms[r].Bounds;
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    foreach (var climb in CFSiteTiles.Cardinal)
                    {
                        if (Fits(lo, hi, building.Gaps, loClear, tile, climb))
                            spots.Add((tile, climb));
                    }
                }
            }
        }

        return spots;
    }

    /// <summary>
    /// Whether a stair fits at <paramref name="tile"/> climbing <paramref name="climb"/>. Below, it and the eight
    /// round it are room floor: no doorway, no fallen wall, and clear of the hole and arrival of the stair below, as is
    /// the ring round the tile before its foot. Above, the two-tile opening (<see cref="StairOpening"/>) and the ten
    /// round it (the arrival among them) are room floor with no doorway, so the opening is ringed by floor and never
    /// reaches a wall.
    /// </summary>
    private static bool Fits(Building lo, Building hi, HashSet<Vector2i> gaps, HashSet<Vector2i> loClear, Vector2i tile, Vector2i climb)
    {
        foreach (var near in Around(tile))
        {
            if (!lo.Inside.Contains(near) || lo.Doorways.Contains(near) || gaps.Contains(near) || loClear.Contains(near))
                return false;
        }

        foreach (var near in AroundOpening(tile, climb))
        {
            if (loClear.Contains(near))
                return false;

            if (!hi.Inside.Contains(near) || hi.Doorways.Contains(near))
                return false;
        }

        foreach (var near in Around(tile + climb))
        {
            if (loClear.Contains(near) || lo.Doorways.Contains(near) || hi.Doorways.Contains(near))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Lays one upper storey: floors, doors in the doorways, walls with windows and frames, and the open
    /// <paramref name="holes"/> where the stair or ladder from below comes through.
    /// </summary>
    private static void Realize(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building level,
        CFHouseMaterial material,
        CFSiteShape up,
        Vector2i[]? holes,
        bool drawn,
        System.Random random)
    {
        LayLevel(gen, kinds, level, material, up, ground: false, drawn, holes, random);
    }
}
