namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Balconies hung over the street and one-tile bridges between the upper storeys of two buildings. Pure, like the rest of
/// the shaper. There are no railings: the edges are open.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>
    /// Hangs a balcony on the street side of an upper storey, at <see cref="CFHousesGenerator.BalconyChance"/> for each
    /// storey: 1 or 2 tiles deep and 3 to 5 long, centred on a doorway opened in that wall. It stays off every
    /// building, every other balcony and the edge of the village.
    /// </summary>
    private static void Balconies(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape, System.Random random)
    {
        var taken = new HashSet<Vector2i>();
        foreach (var building in buildings)
        {
            AddRect(taken, building.Footprint);
        }

        var balconies = new HashSet<Vector2i>();
        foreach (var building in buildings)
        {
            if (building.PrefabTag != null || building.Storeys <= 1)
                continue;

            for (var depth = 1; depth < building.Storeys; depth++)
            {
                if (random.NextDouble() >= gen.BalconyChance || !building.Levels.TryGetValue(depth, out var level))
                    continue;

                var up = shape.Levels[depth];
                var front = building.Front;
                var along = new Vector2i(front.Y, front.X);
                var spots = new List<Vector2i>();
                foreach (var tile in CFSiteTiles.Sorted(level.Walls))
                {
                    if (In(building.Footprint, tile + front) || !CanOpen(building, level, up, shape, depth, tile, out _))
                        continue;

                    spots.Add(tile);
                }

                if (spots.Count == 0)
                    continue;

                var wall = spots[random.Next(spots.Count)];
                var deep = 1 + random.Next(2);
                var length = 3 + random.Next(3);
                var tiles = new List<Vector2i>();
                var clear = true;
                for (var j = 0; j < length && clear; j++)
                {
                    for (var k = 1; k <= deep && clear; k++)
                    {
                        var tile = wall + front * k + along * (j - length / 2);
                        if (taken.Contains(tile) || balconies.Contains(tile) || !InArea(shape, tile))
                            clear = false;
                        else
                            tiles.Add(tile);
                    }
                }

                if (!clear)
                    continue;

                OpenDoorway(building, up, depth, wall, random);
                var floors = building.Material.Floors;
                foreach (var tile in tiles)
                {
                    up.Tiles[tile] = floors[random.Next(floors.Count)];
                    up.Floor.Add(tile);
                    up.Walkable.Add(tile);
                    balconies.Add(tile);
                }

                shape.Balconies.Add((depth, tiles));
                if (!building.Balconies.TryGetValue(depth, out var own))
                    building.Balconies[depth] = own = new HashSet<Vector2i>();

                own.UnionWith(tiles);
            }
        }
    }

    /// <summary>
    /// Bridges raised buildings whose upper storeys face each other across open air, a straight run of
    /// planks one tile wide. Pairs are taken nearest first, up to a random count between
    /// <see cref="CFHousesGenerator.MinBridges"/> and <see cref="CFHousesGenerator.MaxBridges"/>, each bridge
    /// on a row both buildings have a doorway-able wall on. A bridge never crosses a building or a balcony, and now
    /// and then loses a plank from its middle. A bridge may also run from a building's wall to another building's
    /// balcony, a straight walk of at least 2 open tiles that opens a doorway only at its own end. Who hung a balcony is
    /// recorded on its building (<see cref="Building.Balconies"/>), so a bridge never lands on its own building's.
    /// </summary>
    private static void Bridges(CFHousesGenerator gen, List<Building> buildings, CFSiteShape shape, System.Random random)
    {
        if (gen.BridgeTiles.Count == 0)
            return;

        var taken = new HashSet<Vector2i>();
        foreach (var building in buildings)
        {
            AddRect(taken, building.Footprint);
        }

        // Every balcony tile, and the building that hung it.
        var balconies = new HashSet<(int, Vector2i)>();
        var owners = new Dictionary<(int, Vector2i), Building>();
        var depths = new SortedSet<int>();
        foreach (var building in buildings)
        {
            foreach (var (depth, tiles) in building.Balconies)
            {
                depths.Add(depth);
                foreach (var tile in tiles)
                {
                    balconies.Add((depth, tile));
                    owners[(depth, tile)] = building;
                }
            }
        }

        var raised = new List<Building>();
        foreach (var building in buildings)
        {
            if (building.PrefabTag == null && building.Storeys > 1)
                raised.Add(building);
        }

        // Every pair that faces across a gap: the west or south building is lo, the east or north one hi.
        var options = new List<BridgeOption>();
        foreach (var lo in raised)
        {
            foreach (var hi in raised)
            {
                if (lo == hi)
                    continue;

                var eastWest = lo.Footprint.Right <= hi.Footprint.Left;
                var northSouth = lo.Footprint.Top <= hi.Footprint.Bottom;
                if (eastWest)
                    AddOptions(options, lo, hi, hi.Footprint.Left - lo.Footprint.Right, true, gen);

                if (northSouth)
                    AddOptions(options, lo, hi, hi.Footprint.Bottom - lo.Footprint.Top, false, gen);
            }
        }

        // Every walk from a raised building's wall out to a balcony another building hung.
        foreach (var lo in raised)
        {
            foreach (var depth in depths)
            {
                if (!lo.Levels.TryGetValue(depth, out var loLevel) || !shape.Levels.TryGetValue(depth, out var up))
                    continue;

                foreach (var wall in CFSiteTiles.Sorted(loLevel.Walls))
                {
                    if (!CanOpen(lo, loLevel, up, shape, depth, wall, out var outward))
                        continue;

                    var open = 0;
                    var at = wall + outward;
                    var landed = false;
                    while (open <= gen.BridgeMaxLength)
                    {
                        if (owners.TryGetValue((depth, at), out var owner))
                        {
                            landed = owner != lo;
                            break;
                        }

                        if (taken.Contains(at) || !InArea(shape, at))
                            break;

                        open++;
                        at += outward;
                    }

                    if (landed && open >= 2 && open <= gen.BridgeMaxLength)
                        options.Add(new BridgeOption(options.Count, open, depth, lo, null, false, wall, outward));
                }
            }
        }

        // Shortest first; between two of a length, the one found first.
        options.Sort((a, b) => a.Gap != b.Gap ? a.Gap.CompareTo(b.Gap) : a.Order.CompareTo(b.Order));

        var wanted = gen.MinBridges + random.Next(Math.Max(0, gen.MaxBridges - gen.MinBridges) + 1);
        var used = new HashSet<(int, Vector2i)>();
        var count = 0;
        foreach (var option in options)
        {
            if (count >= wanted)
                break;

            var ok = option.Hi != null
                ? TryBridge(gen, shape, option, taken, balconies, used, random)
                : TryBalconyBridge(gen, shape, option, taken, balconies, used, random);
            if (ok)
                count++;
        }
    }

    /// <summary>
    /// A bridge that could be laid: between two buildings facing across a gap (<see cref="Hi"/> set, along
    /// <see cref="EastWest"/>), or from <see cref="Wall"/> of <see cref="Lo"/> out along <see cref="Out"/> to another
    /// building's balcony (<see cref="Hi"/> null). <see cref="Gap"/> is its length in open tiles, and
    /// <see cref="Order"/> the order it was found in.
    /// </summary>
    private readonly record struct BridgeOption(
        int Order,
        int Gap,
        int Depth,
        Building Lo,
        Building? Hi,
        bool EastWest,
        Vector2i Wall,
        Vector2i Out);

    private static bool TryBalconyBridge(
        CFHousesGenerator gen,
        CFSiteShape shape,
        BridgeOption option,
        HashSet<Vector2i> taken,
        HashSet<(int, Vector2i)> balconies,
        HashSet<(int, Vector2i)> used,
        System.Random random)
    {
        var (depth, lo, wall, outward) = (option.Depth, option.Lo, option.Wall, option.Out);
        var up = shape.Levels[depth];
        var line = new List<Vector2i>();
        var at = wall + outward;
        while (!balconies.Contains((depth, at)))
        {
            if (taken.Contains(at) || used.Contains((depth, at)) || !InArea(shape, at))
                return false;

            line.Add(at);
            at += outward;
        }

        if (line.Count < 2)
            return false;

        OpenDoorway(lo, up, depth, wall, random);
        var missing = line.Count >= 3 && random.NextDouble() < gen.BridgeHoleChance ? 1 + random.Next(line.Count - 2) : -1;
        for (var i = 0; i < line.Count; i++)
        {
            used.Add((depth, line[i]));
            if (i == missing)
                continue;

            up.Tiles[line[i]] = gen.BridgeTiles[random.Next(gen.BridgeTiles.Count)];
            up.Floor.Add(line[i]);
            up.Crossable.Add(line[i]);
        }

        shape.Bridges.Add((depth, line));
        return true;
    }

    private static void AddOptions(
        List<BridgeOption> options,
        Building lo,
        Building hi,
        int gap,
        bool eastWest,
        CFHousesGenerator gen)
    {
        if (gap < 2 || gap > gen.BridgeMaxLength)
            return;

        var shared = Math.Min(lo.Storeys, hi.Storeys);
        for (var depth = 1; depth < shared; depth++)
        {
            options.Add(new BridgeOption(options.Count, gap, depth, lo, hi, eastWest, default, default));
        }
    }

    private static bool TryBridge(
        CFHousesGenerator gen,
        CFSiteShape shape,
        BridgeOption option,
        HashSet<Vector2i> taken,
        HashSet<(int, Vector2i)> balconies,
        HashSet<(int, Vector2i)> used,
        System.Random random)
    {
        var (depth, lo, eastWest) = (option.Depth, option.Lo, option.EastWest);
        if (option.Hi is not { } hi)
            return false;

        if (!lo.Levels.TryGetValue(depth, out var loLevel) || !hi.Levels.TryGetValue(depth, out var hiLevel))
            return false;

        var up = shape.Levels[depth];
        var step = eastWest ? new Vector2i(1, 0) : new Vector2i(0, 1);

        // The rows (or columns) both buildings reach, and the walls on them that can take a doorway.
        var rows = new List<int>();
        var from = eastWest ? Math.Max(lo.Footprint.Bottom, hi.Footprint.Bottom) : Math.Max(lo.Footprint.Left, hi.Footprint.Left);
        var to = eastWest ? Math.Min(lo.Footprint.Top, hi.Footprint.Top) : Math.Min(lo.Footprint.Right, hi.Footprint.Right);
        for (var row = from; row < to; row++)
        {
            var start = eastWest
                ? new Vector2i(lo.Footprint.Right - 1, row)
                : new Vector2i(row, lo.Footprint.Top - 1);
            var end = eastWest
                ? new Vector2i(hi.Footprint.Left, row)
                : new Vector2i(row, hi.Footprint.Bottom);

            if (!CanOpen(lo, loLevel, up, shape, depth, start, out var outLo) || outLo != step
                || !CanOpen(hi, hiLevel, up, shape, depth, end, out var outHi) || outHi != -step)
            {
                continue;
            }

            var clear = true;
            for (var at = start + step; at != end && clear; at += step)
            {
                if (taken.Contains(at) || balconies.Contains((depth, at)) || used.Contains((depth, at)) || !InArea(shape, at))
                    clear = false;
            }

            if (clear)
                rows.Add(row);
        }

        if (rows.Count == 0)
            return false;

        var pick = rows[random.Next(rows.Count)];
        var first = eastWest ? new Vector2i(lo.Footprint.Right - 1, pick) : new Vector2i(pick, lo.Footprint.Top - 1);
        var last = eastWest ? new Vector2i(hi.Footprint.Left, pick) : new Vector2i(pick, hi.Footprint.Bottom);

        OpenDoorway(lo, up, depth, first, random);
        OpenDoorway(hi, up, depth, last, random);

        var line = new List<Vector2i>();
        for (var at = first + step; at != last; at += step)
        {
            line.Add(at);
        }

        var missing = line.Count >= 3 && random.NextDouble() < gen.BridgeHoleChance ? 1 + random.Next(line.Count - 2) : -1;
        for (var i = 0; i < line.Count; i++)
        {
            used.Add((depth, line[i]));
            if (i == missing)
                continue;

            up.Tiles[line[i]] = gen.BridgeTiles[random.Next(gen.BridgeTiles.Count)];
            up.Floor.Add(line[i]);
            up.Crossable.Add(line[i]);
        }

        shape.Bridges.Add((depth, line));
        return true;
    }

    private static bool InArea(CFSiteShape shape, Vector2i tile)
    {
        return shape.Extent is not { } area || In(area, tile);
    }

    /// <summary>
    /// Whether a doorway can be cut in an outer wall tile of an upper storey: a straight stretch of wall, with floor on
    /// the tile just inside (nothing is furnished yet, and that tile is kept clear when it is), and clear of the
    /// stairs. <paramref name="outward"/> is the way out of the building through it.
    /// </summary>
    private static bool CanOpen(
        Building building,
        Building level,
        CFSiteShape up,
        CFSiteShape ground,
        int depth,
        Vector2i wall,
        out Vector2i outward)
    {
        outward = default;
        if (!level.Walls.Contains(wall) || !Straight(level, wall) || level.Paintings.ContainsKey(wall))
            return false;

        var found = 0;
        foreach (var side in CFSiteTiles.Cardinal)
        {
            if (!In(building.Footprint, wall + side))
            {
                outward = side;
                found++;
            }
        }

        if (found != 1)
            return false;

        var inside = wall - outward;
        if (!level.Inside.Contains(inside) || level.Doorways.Contains(inside)
            || !up.Walkable.Contains(inside))
        {
            return false;
        }

        foreach (var stair in ground.Stairs)
        {
            if (stair.Depth != depth - 1 && stair.Depth != depth)
                continue;

            var arrival = stair.Tile + stair.Climb;
            foreach (var near in Around(wall))
            {
                // A stair's ring must be inside its building, so a stair never stands beside an outer wall and only
                // the arrival test can refuse a doorway now. The stair test is kept in case that rule ever loosens.
                if (near == arrival || Array.IndexOf(stair.Opening, near) >= 0)
                    return false;
            }
        }

        foreach (var ladder in ground.Ladders)
        {
            if (ladder.Depth != depth - 1 && ladder.Depth != depth)
                continue;

            foreach (var near in Around(wall))
            {
                if (near == ladder.Tile || near == ladder.StepOff)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Cuts the doorway: the wall (or window) goes, the floor stays, and half the time a door stands in it. Nothing is
    /// furnished yet, so nothing else is taken away: the doorway and the tile just inside it are kept clear for when
    /// the rooms are.
    /// </summary>
    private static void OpenDoorway(Building building, CFSiteShape up, int depth, Vector2i wall, System.Random random)
    {
        // The wall entity itself, laid with the storey, is what the doorway replaces.
        up.Entities.RemoveAll(e => e.Tile == wall);
        up.Occupied.Remove(wall);
        KeepClear(building, depth, new[] { wall });
        foreach (var side in CFSiteTiles.Cardinal)
        {
            if (!In(building.Footprint, wall + side))
                KeepClear(building, depth, new[] { wall - side });
        }

        up.Floor.Add(wall);

        var doors = building.Material.Doors;
        if (doors.Count > 0 && random.NextDouble() < 0.5)
        {
            up.Crossable.Add(wall);
            up.Place(wall, doors[random.Next(doors.Count)], solid: false);
        }
        else
        {
            up.Walkable.Add(wall);
        }
    }
}
