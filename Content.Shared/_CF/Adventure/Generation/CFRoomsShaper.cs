using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Lays out rooms and corridors (<see cref="CFRoomsGenerator"/>), after Bob Nystrom's "Rooms and Mazes"
/// (journal.stuffwithstuff.com, 2014; his game Hauberk is MIT licensed). Written fresh for CarpFinder.
/// <list type="number">
/// <item>Rooms are placed at random on a grid of cells, never touching.</item>
/// <item>The rock between is filled with winding passages, one maze per gap.</item>
/// <item>Each cell of rock between two parts is a possible way through. Starting from a room, ways are opened
/// until every part is joined, and a few more for loops.</item>
/// <item>Passages that lead nowhere are filled back in.</item>
/// </list>
/// A way through a room's wall is a doorway, with a door; one between passages is just floor.
/// Odd cells are <see cref="CFRoomsGenerator.CorridorWidth"/> tiles across and even cells one, so corridors are that
/// wide with walls one tile thick. Pure: the same seed gives the same layout.
/// </summary>
public static class CFRoomsShaper
{
    /// <summary>A hand-mapped room to stamp: which of the prefabs, and its bottom left tile.</summary>
    public readonly record struct Prefab(int Index, Vector2i Origin);

    private sealed class CoarseRoom
    {
        public int X, Y, W, H;
        public int Prefab = -1;
    }

    public static List<Prefab> Shape(
        CFRoomsGenerator gen,
        IReadOnlyList<CFSiteRoomPrototype> kinds,
        IReadOnlyList<Vector2i> prefabs,
        int seed,
        Vector2i middle,
        CFSiteShape shape)
    {
        var random = new System.Random(seed);
        var n = Math.Max(7, gen.Size | 1);
        var width = Math.Max(1, gen.CorridorWidth);

        var region = new int[n, n];
        for (var x = 0; x < n; x++)
        {
            for (var y = 0; y < n; y++)
            {
                region[x, y] = -1;
            }
        }

        var roomOf = new int[n, n];
        var regions = 0;
        var rooms = new List<CoarseRoom>();

        // Hand-mapped rooms first, so they get space, then rooms at random.
        var wantPrefabs = new List<int>();
        for (var i = 0; i < prefabs.Count; i++)
        {
            if (random.NextDouble() < gen.PrefabChance)
                wantPrefabs.Add(i);
        }

        CFRoomDresser.Shuffle(wantPrefabs, random);
        var prefabsPlaced = 0;
        foreach (var index in wantPrefabs)
        {
            if (prefabsPlaced >= gen.MaxPrefabs)
                break;

            var w = CellsFor(prefabs[index].X, width);
            var h = CellsFor(prefabs[index].Y, width);
            for (var attempt = 0; attempt < 30 && w <= n - 2 && h <= n - 2; attempt++)
            {
                if (TryRoom(region, roomOf, rooms, n, w, h, random, ref regions) is { } room)
                {
                    room.Prefab = index;
                    prefabsPlaced++;
                    break;
                }
            }
        }

        for (var attempt = 0; attempt < gen.RoomAttempts; attempt++)
        {
            var w = Odd(gen.MinRoom, gen.MaxRoom, random);
            var h = Odd(gen.MinRoom, gen.MaxRoom, random);
            if (w <= n - 2 && h <= n - 2)
                TryRoom(region, roomOf, rooms, n, w, h, random, ref regions);
        }

        for (var x = 1; x < n - 1; x += 2)
        {
            for (var y = 1; y < n - 1; y += 2)
            {
                if (region[x, y] == -1)
                    GrowMaze(region, n, x, y, gen.Winding, random, ref regions);
            }
        }

        var junctions = Connect(region, roomOf, n, gen, random, regions, rooms);
        RemoveDeadEnds(region, roomOf, n, junctions);

        Build(gen, kinds, prefabs, region, roomOf, rooms, junctions, n, width, middle, random, shape, out var placed);
        return placed;
    }

    /// <summary>The fewest cells (odd) whose tiles are at least <paramref name="tiles"/>.</summary>
    public static int CellsFor(int tiles, int width)
    {
        var cells = 1;
        while (TilesFor(cells, width) < tiles)
        {
            cells += 2;
        }

        return cells;
    }

    /// <summary>How many tiles a run of <paramref name="cells"/> cells (odd, starting on an odd cell) covers.</summary>
    public static int TilesFor(int cells, int width)
    {
        return (cells + 1) / 2 * width + (cells - 1) / 2;
    }

    private static int Start(int cell, int width)
    {
        return cell / 2 * (width + 1) + cell % 2;
    }

    private static int Length(int cell, int width)
    {
        return cell % 2 == 1 ? width : 1;
    }

    private static int Odd(int min, int max, System.Random random)
    {
        min |= 1;
        max = Math.Max(min, max | 1);
        return min + 2 * random.Next((max - min) / 2 + 1);
    }

    private static CoarseRoom? TryRoom(int[,] region, int[,] roomOf, List<CoarseRoom> rooms, int n, int w, int h, System.Random random, ref int regions)
    {
        var x = 1 + 2 * random.Next(Math.Max(1, (n - w) / 2));
        var y = 1 + 2 * random.Next(Math.Max(1, (n - h) / 2));
        if (x + w > n - 1 || y + h > n - 1)
            return null;

        for (var cx = x - 1; cx <= x + w; cx++)
        {
            for (var cy = y - 1; cy <= y + h; cy++)
            {
                if (region[cx, cy] != -1)
                    return null;
            }
        }

        var id = regions++;
        var room = new CoarseRoom { X = x, Y = y, W = w, H = h };
        rooms.Add(room);
        for (var cx = x; cx < x + w; cx++)
        {
            for (var cy = y; cy < y + h; cy++)
            {
                region[cx, cy] = id;
                roomOf[cx, cy] = rooms.Count;
            }
        }

        return room;
    }

    /// <summary>A "growing tree" maze from one cell: it keeps on from the newest cell, turning at <paramref name="winding"/>.</summary>
    private static void GrowMaze(int[,] region, int n, int startX, int startY, float winding, System.Random random, ref int regions)
    {
        var id = regions++;
        region[startX, startY] = id;
        var cells = new List<Vector2i> { new(startX, startY) };
        Vector2i? last = null;
        var open = new List<Vector2i>(4);
        while (cells.Count > 0)
        {
            var cell = cells[^1];
            open.Clear();
            foreach (var step in CFSiteTiles.Cardinal)
            {
                var two = cell + step * 2;
                if (two.X >= 1 && two.X < n - 1 && two.Y >= 1 && two.Y < n - 1 && region[two.X, two.Y] == -1)
                    open.Add(step);
            }

            if (open.Count == 0)
            {
                cells.RemoveAt(cells.Count - 1);
                last = null;
                continue;
            }

            var dir = last is { } straight && open.Contains(straight) && random.NextDouble() > winding
                ? straight
                : open[random.Next(open.Count)];
            var one = cell + dir;
            var next = cell + dir * 2;
            region[one.X, one.Y] = id;
            region[next.X, next.Y] = id;
            cells.Add(next);
            last = dir;
        }
    }

    /// <summary>
    /// Opens ways through until every part is joined to the first room, then a few spare ones for loops.
    /// Returns each opened cell, with whether it is a doorway into a room.
    /// </summary>
    private static Dictionary<Vector2i, bool> Connect(
        int[,] region,
        int[,] roomOf,
        int n,
        CFRoomsGenerator gen,
        System.Random random,
        int regions,
        List<CoarseRoom> rooms)
    {
        var junctions = new Dictionary<Vector2i, bool>();
        var connectors = new List<(Vector2i Cell, List<int> Regions)>();
        for (var x = 1; x < n - 1; x++)
        {
            for (var y = 1; y < n - 1; y++)
            {
                if (region[x, y] != -1)
                    continue;

                var touching = new List<int>(4);
                foreach (var step in CFSiteTiles.Cardinal)
                {
                    var r = region[x + step.X, y + step.Y];
                    if (r != -1 && !touching.Contains(r))
                        touching.Add(r);
                }

                if (touching.Count >= 2)
                    connectors.Add((new Vector2i(x, y), touching));
            }
        }

        if (regions == 0)
            return junctions;

        var parent = new int[regions];
        for (var i = 0; i < regions; i++)
        {
            parent[i] = i;
        }

        int Find(int r)
        {
            while (parent[r] != r)
            {
                parent[r] = parent[parent[r]];
                r = parent[r];
            }

            return r;
        }

        var start = rooms.Count > 0 ? region[rooms[0].X, rooms[0].Y] : 0;
        var candidates = new List<int>();
        while (true)
        {
            var main = Find(start);
            candidates.Clear();
            for (var i = 0; i < connectors.Count; i++)
            {
                var touchesMain = false;
                var touchesOther = false;
                foreach (var r in connectors[i].Regions)
                {
                    if (Find(r) == main)
                        touchesMain = true;
                    else
                        touchesOther = true;
                }

                if (touchesMain && touchesOther)
                    candidates.Add(i);
            }

            if (candidates.Count == 0)
                break;

            var chosen = connectors[candidates[random.Next(candidates.Count)]];
            Open(chosen.Cell, region, roomOf, main, junctions);
            foreach (var r in chosen.Regions)
            {
                parent[Find(r)] = main;
            }
        }

        // Spare ways through, for loops, never right beside another.
        foreach (var (cell, _) in connectors)
        {
            if (junctions.ContainsKey(cell) || random.NextDouble() >= gen.ExtraConnection)
                continue;

            var crowded = false;
            foreach (var offset in CFSiteTiles.Ring)
            {
                if (junctions.ContainsKey(cell + offset))
                    crowded = true;
            }

            if (!crowded)
                Open(cell, region, roomOf, Find(start), junctions);
        }

        return junctions;
    }

    private static void Open(Vector2i cell, int[,] region, int[,] roomOf, int id, Dictionary<Vector2i, bool> junctions)
    {
        region[cell.X, cell.Y] = id;
        var door = false;
        foreach (var step in CFSiteTiles.Cardinal)
        {
            var next = cell + step;
            if (roomOf[next.X, next.Y] != 0)
                door = true;
        }

        junctions[cell] = door;
    }

    /// <summary>Fills in passage cells with one way out or none, over and over, until none are left.</summary>
    private static void RemoveDeadEnds(int[,] region, int[,] roomOf, int n, Dictionary<Vector2i, bool> junctions)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var x = 1; x < n - 1; x++)
            {
                for (var y = 1; y < n - 1; y++)
                {
                    if (region[x, y] == -1 || roomOf[x, y] != 0)
                        continue;

                    var exits = 0;
                    foreach (var step in CFSiteTiles.Cardinal)
                    {
                        if (region[x + step.X, y + step.Y] != -1)
                            exits++;
                    }

                    if (exits > 1)
                        continue;

                    region[x, y] = -1;
                    junctions.Remove(new Vector2i(x, y));
                    changed = true;
                }
            }
        }
    }

    /// <summary>Turns the cells into tiles, doors, rooms and their things.</summary>
    private static void Build(
        CFRoomsGenerator gen,
        IReadOnlyList<CFSiteRoomPrototype> kinds,
        IReadOnlyList<Vector2i> prefabSizes,
        int[,] region,
        int[,] roomOf,
        List<CoarseRoom> rooms,
        Dictionary<Vector2i, bool> junctions,
        int n,
        int width,
        Vector2i middle,
        System.Random random,
        CFSiteShape shape,
        out List<Prefab> prefabs)
    {
        prefabs = new List<Prefab>();
        var total = Start(n - 1, width) + Length(n - 1, width);
        var offset = middle - new Vector2i(total / 2, total / 2);
        var corridorFloor = gen.CorridorFloor ?? gen.Floor;

        // Which kind each room is, and its floor.
        var roomKinds = new CFSiteRoomPrototype?[rooms.Count];
        var roomTiles = new Box2i[rooms.Count];
        var roomFloors = new ProtoId<ContentTileDefinition>[rooms.Count];
        for (var i = 0; i < rooms.Count; i++)
        {
            var room = rooms[i];
            var left = Start(room.X, width);
            var bottom = Start(room.Y, width);
            var bounds = new Box2i(
                offset + new Vector2i(left, bottom),
                offset + new Vector2i(left + TilesFor(room.W, width), bottom + TilesFor(room.H, width)));
            roomTiles[i] = bounds;
            if (room.Prefab < 0)
                roomKinds[i] = PickKind(kinds, bounds, random);

            var floors = roomKinds[i] is { Floors.Count: > 0 } kind ? kind.Floors : gen.RoomFloors;
            roomFloors[i] = floors.Count > 0 ? floors[random.Next(floors.Count)] : gen.Floor;
        }

        var doorways = new Dictionary<Vector2i, Vector2i>();
        for (var x = 0; x < n; x++)
        {
            for (var y = 0; y < n; y++)
            {
                if (region[x, y] == -1)
                    continue;

                var cell = new Vector2i(x, y);
                var room = roomOf[x, y] - 1;
                var floor = room >= 0 ? roomFloors[room] : corridorFloor;
                var tiles = new List<Vector2i>();
                for (var tx = 0; tx < Length(x, width); tx++)
                {
                    for (var ty = 0; ty < Length(y, width); ty++)
                    {
                        tiles.Add(offset + new Vector2i(Start(x, width) + tx, Start(y, width) + ty));
                    }
                }

                if (junctions.TryGetValue(cell, out var isDoor) && isDoor && random.NextDouble() >= gen.OpenDoorwayChance)
                {
                    // A doorway: one tile of the gap gets a door, the rest stays wall.
                    var tile = tiles[random.Next(tiles.Count)];
                    shape.Floor.Add(tile);
                    shape.Crossable.Add(tile);
                    shape.Tiles[tile] = floor;
                    doorways[tile] = cell;
                    var door = gen.LockedDoors.Count > 0 && random.NextDouble() < gen.LockedChance
                        ? gen.LockedDoors[random.Next(gen.LockedDoors.Count)]
                        : gen.Doors.Count > 0 ? gen.Doors[random.Next(gen.Doors.Count)] : (EntProtoId?) null;
                    if (door is { } id)
                        shape.Place(tile, id, solid: false);
                    continue;
                }

                foreach (var tile in tiles)
                {
                    shape.Floor.Add(tile);
                    shape.Walkable.Add(tile);
                    shape.Tiles[tile] = floor;
                    if (junctions.ContainsKey(cell))
                        doorways[tile] = cell;
                }
            }
        }

        // Rooms, and their things.
        var hung = new HashSet<Vector2i>();
        for (var i = 0; i < rooms.Count; i++)
        {
            var bounds = roomTiles[i];
            var kind = roomKinds[i];
            var siteRoom = new CFSiteRoom(bounds, kind?.Encounter ?? true)
            {
                Kind = rooms[i].Prefab >= 0 ? "prefab" : kind?.ID,
                LootCrate = kind?.LootCrate,
            };
            shape.Rooms.Add(siteRoom);

            if (rooms[i].Prefab >= 0)
            {
                // Centred in its room, which is the smallest that fits it.
                var size = prefabSizes[rooms[i].Prefab];
                var margin = new Vector2i((bounds.Width - size.X) / 2, (bounds.Height - size.Y) / 2);
                prefabs.Add(new Prefab(rooms[i].Prefab, bounds.BottomLeft + margin));
                continue;
            }

            if (kind == null)
                continue;

            var near = new HashSet<Vector2i>();
            foreach (var tile in doorways.Keys)
            {
                if (tile.X >= bounds.Left - 1 && tile.X <= bounds.Right && tile.Y >= bounds.Bottom - 1 && tile.Y <= bounds.Top)
                    near.Add(tile);
            }

            if (gen.Pillars is { } pillars && kind.Pillars)
                CFRoomDresser.Pillars(shape, siteRoom, pillars, near, hung, random);

            CFRoomDresser.Dress(shape, siteRoom, kind, near, hung, random);
        }

        // Torches along the corridors.
        if (gen.Torch is { } torch)
        {
            foreach (var tile in CFSiteTiles.Sorted(shape.Walkable))
            {
                if (hung.Contains(tile) || doorways.ContainsKey(tile) || shape.Rooms.Exists(r => r.Contains(tile)))
                    continue;

                foreach (var side in CFSiteTiles.Cardinal)
                {
                    if (shape.Floor.Contains(tile + side) || random.NextDouble() >= gen.TorchChance)
                        continue;

                    hung.Add(tile);
                    shape.Place(tile, torch, solid: false, CFSiteTiles.Facing(side));
                    break;
                }
            }
        }

        // Older brick here and there, and solid rock in the gaps between.
        if (gen.WallVariants.Count > 0)
        {
            var edge = new HashSet<Vector2i>();
            foreach (var tile in shape.Floor)
            {
                foreach (var ring in CFSiteTiles.Ring)
                {
                    if (!shape.Floor.Contains(tile + ring))
                        edge.Add(tile + ring);
                }
            }

            foreach (var tile in CFSiteTiles.Sorted(edge))
            {
                if (random.NextDouble() < gen.WallVariantChance)
                    shape.WallOverrides[tile] = gen.WallVariants[random.Next(gen.WallVariants.Count)];
            }
        }

        CFSiteTiles.Enclosed(shape.Floor, shape.Rock);
    }

    /// <summary>A kind that fits the room's size, by weight. Null if none fits.</summary>
    private static CFSiteRoomPrototype? PickKind(IReadOnlyList<CFSiteRoomPrototype> kinds, Box2i bounds, System.Random random)
    {
        var shortSide = Math.Min(bounds.Width, bounds.Height);
        var longSide = Math.Max(bounds.Width, bounds.Height);
        var total = 0f;
        var fitting = new List<CFSiteRoomPrototype>();
        foreach (var kind in kinds)
        {
            if (shortSide < kind.MinSize || longSide > kind.MaxSize || kind.Weight <= 0)
                continue;

            fitting.Add(kind);
            total += kind.Weight;
        }

        var roll = random.NextDouble() * total;
        foreach (var kind in fitting)
        {
            roll -= kind.Weight;
            if (roll <= 0)
                return kind;
        }

        return fitting.Count > 0 ? fitting[^1] : null;
    }
}
