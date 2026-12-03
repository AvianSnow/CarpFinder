using System.Linq;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Digs a cave's <see cref="CFCaveAnnex"/>es into the rock round it, once the cave is shaped and dressed. Each is tried
/// from tiles on the cave's edge in random order until one has room: everything it digs stays a wall away from the
/// cave and from the other annexes, apart from the one opening it is dug from. Pure, like the cave's shaper.
/// </summary>
public static class CFCaveAnnexShaper
{
    /// <summary>How many places on the cave's edge are tried for each annex before it is given up.</summary>
    private const int Tries = 80;

    /// <summary>A side gallery shorter than this, in tiles, is not dug.</summary>
    private const int ShortestGallery = 3;

    private static readonly Vector2i[] Cardinal = CFSiteTiles.Cardinal;
    private static readonly Vector2i[] Ring = CFSiteTiles.Ring;

    /// <summary>
    /// Digs each annex at its chance. <paramref name="kinds"/> holds the room kinds the buildings name, by id.
    /// Returns how many were dug.
    /// </summary>
    public static int Dig(
        CFCaveGenerator cave,
        CFSiteShape shape,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        System.Random random)
    {
        if (cave.Annexes.Count == 0)
            return 0;

        var mouths = Mouths(shape);
        var dug = 0;
        foreach (var annex in cave.Annexes)
        {
            if (random.NextDouble() >= annex.Chance)
                continue;

            CFRoomDresser.Shuffle(mouths, random);
            var tried = 0;
            foreach (var (mouth, outward) in mouths)
            {
                if (tried >= Tries)
                    break;

                // The cave's edge here may have been dug into by an annex already.
                if (!shape.Walkable.Contains(mouth) || shape.Occupied.Contains(mouth) || shape.Annexed.Contains(mouth)
                    || !Free(shape, mouth + outward))
                {
                    continue;
                }

                tried++;
                var done = annex switch
                {
                    CFMineshaftAnnex shaft => TryShaft(cave, shaft, shape, mouth, outward, random),
                    CFCaveBuildingAnnex building => TryBuilding(building, shape, kinds, mouth, outward, random),
                    _ => false,
                };

                if (done)
                {
                    dug++;
                    break;
                }
            }
        }

        return dug;
    }

    /// <summary>Cave floor a creature can stand on, beside rock it could be dug into, with the way out into that rock.</summary>
    private static List<(Vector2i Mouth, Vector2i Outward)> Mouths(CFSiteShape shape)
    {
        var mouths = new List<(Vector2i, Vector2i)>();
        foreach (var tile in CFSiteTiles.Sorted(shape.Walkable))
        {
            foreach (var outward in Cardinal)
            {
                if (Free(shape, tile + outward))
                    mouths.Add((tile, outward));
            }
        }

        return mouths;
    }

    /// <summary>Rock: no floor of the site and nothing shut inside it.</summary>
    private static bool Free(CFSiteShape shape, Vector2i tile)
    {
        return !shape.Floor.Contains(tile) && !shape.Rock.Contains(tile);
    }

    /// <summary>The way a quarter turn anticlockwise from <paramref name="way"/>.</summary>
    private static Vector2i Left(Vector2i way)
    {
        return new Vector2i(-way.Y, way.X);
    }

    /// <summary>Lays dug floor: walkable, part of the annex, and no longer anything the cave had there.</summary>
    private static void Open(CFSiteShape shape, Vector2i tile, ProtoId<ContentTileDefinition> floor, bool walkable = true)
    {
        shape.Tiles[tile] = floor;
        shape.Floor.Add(tile);
        shape.Annexed.Add(tile);
        if (walkable)
            shape.Walkable.Add(tile);

        shape.Cleared.Remove(tile);
        shape.WallOverrides.Remove(tile);
    }

    #region Mineshaft

    /// <summary>The four tiles of a 2 by 2 block of tunnel, by its lower left tile.</summary>
    private static IEnumerable<Vector2i> Block(Vector2i anchor)
    {
        yield return anchor;
        yield return anchor + new Vector2i(1, 0);
        yield return anchor + new Vector2i(0, 1);
        yield return anchor + new Vector2i(1, 1);
    }

    /// <summary>
    /// Whether a block of tunnel can be dug: rock, and with no floor round it but the tunnel's own last few blocks,
    /// so the tunnel neither breaks into the cave nor runs back beside itself. The first block may touch the cave,
    /// which is how it opens into it, but no other annex.
    /// </summary>
    private static bool CanDig(CFSiteShape shape, Vector2i anchor, HashSet<Vector2i> tunnel, HashSet<Vector2i> near, bool first)
    {
        foreach (var tile in Block(anchor))
        {
            if (!Free(shape, tile))
                return false;

            foreach (var offset in Ring)
            {
                var next = tile + offset;
                if (first ? shape.Annexed.Contains(next) : !Free(shape, next))
                    return false;

                if (tunnel.Contains(next) && !near.Contains(next))
                    return false;
            }
        }

        return true;
    }

    /// <summary>The tiles of the blocks from <paramref name="from"/> to <paramref name="to"/>, inclusive, as far as there are any.</summary>
    private static HashSet<Vector2i> Tiles(List<Vector2i> blocks, int from, int to)
    {
        var tiles = new HashSet<Vector2i>();
        for (var i = Math.Max(0, from); i <= Math.Min(blocks.Count - 1, to); i++)
        {
            tiles.UnionWith(Block(blocks[i]));
        }

        return tiles;
    }

    private static bool TryShaft(
        CFCaveGenerator cave,
        CFMineshaftAnnex shaft,
        CFSiteShape shape,
        Vector2i mouth,
        Vector2i outward,
        System.Random random)
    {
        // A block is named by its lower left tile, so one dug west or south starts a tile farther out. It may sit
        // either side of the mouth along the cave's edge.
        var start = mouth + outward + (outward.X < 0 || outward.Y < 0 ? outward : Vector2i.Zero);
        var across = new Vector2i(Math.Abs(outward.Y), Math.Abs(outward.X));
        start -= across * random.Next(2);

        var tunnel = new HashSet<Vector2i>();
        if (!CanDig(shape, start, tunnel, tunnel, first: true))
            return false;

        // The main tunnel: straight stretches, turning when a stretch is done or the rock runs out ahead.
        var blocks = new List<Vector2i> { start };
        var ways = new List<Vector2i> { outward };
        var corners = new List<int>();
        tunnel.UnionWith(Block(start));

        var length = random.Next(shaft.MinLength, Math.Max(shaft.MinLength, shaft.MaxLength) + 1) - 1;
        var way = outward;
        var run = 1;
        var runLength = random.Next(shaft.MinRun, Math.Max(shaft.MinRun, shaft.MaxRun) + 1);
        while (blocks.Count < length)
        {
            var turns = new List<Vector2i> { Left(way), -Left(way) };
            CFRoomDresser.Shuffle(turns, random);
            var options = new List<Vector2i>();
            if (run < runLength)
                options.Add(way);

            // Never two turns in a row, which would leave a tunnel three wide.
            if (run >= 2)
                options.AddRange(turns);

            if (run >= runLength)
                options.Add(way);

            var near = Tiles(blocks, blocks.Count - 3, blocks.Count - 1);
            Vector2i? chosen = null;
            foreach (var option in options)
            {
                if (CanDig(shape, blocks[^1] + option, tunnel, near, first: false))
                {
                    chosen = option;
                    break;
                }
            }

            if (chosen is not { } next)
                break;

            if (next != way)
            {
                corners.Add(blocks.Count - 1);
                way = next;
                run = 0;
                runLength = random.Next(shaft.MinRun, Math.Max(shaft.MinRun, shaft.MaxRun) + 1);
            }

            blocks.Add(blocks[^1] + way);
            ways.Add(way);
            tunnel.UnionWith(Block(blocks[^1]));
            run++;
        }

        // A block is two tiles long, and each after it adds one more.
        if (blocks.Count + 1 < shaft.MinLength)
            return false;

        var main = blocks.Count;

        // A side gallery, straight on from one of the turns the other way.
        if (corners.Count > 0 && random.NextDouble() < shaft.BranchChance)
        {
            var corner = corners[random.Next(corners.Count)];
            var branchWay = -ways[corner + 1];
            var wanted = random.Next(shaft.MinRun, Math.Max(shaft.MinRun, shaft.MaxRun) + 1);
            var branch = new List<Vector2i>();
            var anchor = blocks[corner];
            var around = Tiles(blocks, corner - 2, corner + 2);
            while (branch.Count < wanted)
            {
                var near = new HashSet<Vector2i>(around);
                near.UnionWith(Tiles(branch, branch.Count - 3, branch.Count - 1));
                var next = anchor + branchWay;
                if (!CanDig(shape, next, tunnel, near, first: false))
                    break;

                branch.Add(next);
                tunnel.UnionWith(Block(next));
                anchor = next;
            }

            if (branch.Count + 1 < ShortestGallery)
            {
                foreach (var block in branch)
                {
                    tunnel.ExceptWith(Block(block));
                }

                // The main tunnel's own tiles stay.
                tunnel.UnionWith(Tiles(blocks, 0, blocks.Count - 1));
            }
            else
            {
                blocks.AddRange(branch);
                foreach (var _ in branch)
                {
                    ways.Add(branchWay);
                }
            }
        }

        foreach (var tile in CFSiteTiles.Sorted(tunnel))
        {
            Open(shape, tile, shaft.Floor);
        }

        Shore(shaft, shape, tunnel, blocks, ways, main, random);
        OreIn(cave, shaft, shape, tunnel, random);

        // Where the last miner stopped, then what lies about, then the sign at the mouth.
        var end = CFSiteTiles.Sorted(Tiles(blocks, main - 3, main - 1));
        CFRoomDresser.Shuffle(end, random);
        foreach (var item in shaft.End)
        {
            if (item.Entities.Count == 0 || random.NextDouble() >= item.Chance)
                continue;

            foreach (var tile in end)
            {
                if (shape.Occupied.Contains(tile) || item.Solid && !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, item.Entities[random.Next(item.Entities.Count)], item.Solid);
                if (!item.Solid)
                    shape.Occupied.Add(tile);

                break;
            }
        }

        var mouthTiles = new HashSet<Vector2i>(Block(start));
        foreach (var tile in CFSiteTiles.Sorted(tunnel))
        {
            if (mouthTiles.Contains(tile) || shape.Occupied.Contains(tile))
                continue;

            foreach (var scatter in shaft.Props)
            {
                if (scatter.Entities.Count == 0 || random.NextDouble() >= scatter.Chance)
                    continue;

                if (scatter.Solid && !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, scatter.Entities[random.Next(scatter.Entities.Count)], scatter.Solid);
                break;
            }
        }

        if (shaft.Signs.Count > 0)
        {
            foreach (var tile in CFSiteTiles.Sorted(mouthTiles))
            {
                if (!shape.Occupied.Contains(tile) && shape.SafeToBlock(tile))
                {
                    shape.Place(tile, shaft.Signs[random.Next(shaft.Signs.Count)]);
                    break;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Timber in both walls every few tiles along a straight stretch, across the tunnel's leading edge. Not at a turn,
    /// where the walls do not run straight.
    /// </summary>
    private static void Shore(
        CFMineshaftAnnex shaft,
        CFSiteShape shape,
        HashSet<Vector2i> tunnel,
        List<Vector2i> blocks,
        List<Vector2i> ways,
        int main,
        System.Random random)
    {
        if (shaft.Support is not { } support || shaft.SupportEvery <= 0)
            return;

        var run = 0;
        for (var i = 1; i < blocks.Count; i++)
        {
            // The side gallery starts a stretch of its own.
            run = ways[i] == ways[i - 1] && i != main ? run + 1 : 0;
            if (run == 0 || run % shaft.SupportEvery != 0 || i + 1 >= blocks.Count || ways[i + 1] != ways[i])
                continue;

            var way = ways[i];
            var side = Left(way);
            var tiles = Block(blocks[i]).ToList();
            var lead = tiles.Max(tile => Along(tile, way));
            foreach (var tile in tiles)
            {
                if (Along(tile, way) != lead)
                    continue;

                foreach (var sideWay in new[] { side, -side })
                {
                    var wall = tile + sideWay;
                    if (tunnel.Contains(wall) || !Free(shape, wall))
                        continue;

                    shape.WallOverrides[wall] = shaft.BrokenSupport is { } broken && random.NextDouble() < shaft.BrokenChance
                        ? broken
                        : support;
                }
            }
        }
    }

    /// <summary>How far a tile lies along a way.</summary>
    private static int Along(Vector2i tile, Vector2i way)
    {
        return tile.X * way.X + tile.Y * way.Y;
    }

    /// <summary>Ore in the tunnel's walls, much richer than the cave's: it is why the miners dug here.</summary>
    private static void OreIn(CFCaveGenerator cave, CFMineshaftAnnex shaft, CFSiteShape shape, HashSet<Vector2i> tunnel, System.Random random)
    {
        var ore = shaft.Ore.Count > 0 ? shaft.Ore : cave.Ore;
        if (ore.Count == 0 || shaft.OreChance <= 0)
            return;

        var walls = new HashSet<Vector2i>();
        foreach (var tile in tunnel)
        {
            foreach (var offset in Ring)
            {
                var next = tile + offset;
                if (!tunnel.Contains(next) && Free(shape, next) && !shape.WallOverrides.ContainsKey(next))
                    walls.Add(next);
            }
        }

        foreach (var tile in CFSiteTiles.Sorted(walls))
        {
            if (random.NextDouble() < shaft.OreChance)
                shape.WallOverrides[tile] = ore[random.Next(ore.Count)];
        }
    }

    #endregion

    #region Building

    private static bool TryBuilding(
        CFCaveBuildingAnnex annex,
        CFSiteShape shape,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Vector2i mouth,
        Vector2i outward,
        System.Random random)
    {
        // Laid out across the building (u) and away from the cave (v). The front wall is v = 0, the interior runs
        // from u = 0 and v = 1, and the walls are one tile outside it all round.
        var count = random.Next(annex.MinRooms, Math.Max(annex.MinRooms, annex.MaxRooms) + 1);
        if (count < 1)
            return false;

        var widths = new List<int>();
        for (var i = 0; i < count; i++)
        {
            widths.Add(random.Next(annex.MinRoomWidth, Math.Max(annex.MinRoomWidth, annex.MaxRoomWidth) + 1));
        }

        var depth = random.Next(annex.MinDepth, Math.Max(annex.MinDepth, annex.MaxDepth) + 1);
        var hall = Math.Max(0, annex.Hall);
        var inside = hall > 0 ? hall + 1 + depth : depth;
        var width = widths.Sum() + count - 1;

        // Where each room starts across the building, and the column the front door is in.
        var starts = new List<int>();
        var u0 = 0;
        foreach (var w in widths)
        {
            starts.Add(u0);
            u0 += w + 1;
        }

        int doorColumn;
        if (hall > 0)
        {
            doorColumn = random.Next(width);
        }
        else
        {
            var room = random.Next(count);
            doorColumn = starts[room] + random.Next(widths[room]);
        }

        for (var passage = 1; passage <= Math.Max(1, annex.MaxPassage); passage++)
        {
            var door = mouth + outward * (passage + 1);
            var side = Left(outward);
            Vector2i At(int u, int v) => door + side * (u - doorColumn) + outward * v;

            if (!Fits(shape, mouth, outward, passage, width, inside, At))
                continue;

            Build(annex, shape, kinds, mouth, outward, passage, width, inside, hall, starts, widths, doorColumn, At, random);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the building, its walls and a tile of stone round them, and the passage to it, are all in rock, with
    /// no floor beside the passage but where it leaves the cave.
    /// </summary>
    private static bool Fits(
        CFSiteShape shape,
        Vector2i mouth,
        Vector2i outward,
        int passage,
        int width,
        int inside,
        Func<int, int, Vector2i> at)
    {
        for (var u = -2; u <= width + 1; u++)
        {
            for (var v = -1; v <= inside + 2; v++)
            {
                if (!Free(shape, at(u, v)))
                    return false;
            }
        }

        var side = Left(outward);
        for (var k = 1; k <= passage; k++)
        {
            var tile = mouth + outward * k;
            if (!Free(shape, tile) || !Free(shape, tile + side) || !Free(shape, tile - side))
                return false;

            if (k < 2)
                continue;

            foreach (var offset in Ring)
            {
                if (!Free(shape, tile + offset))
                    return false;
            }
        }

        return true;
    }

    private static void Build(
        CFCaveBuildingAnnex annex,
        CFSiteShape shape,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Vector2i mouth,
        Vector2i outward,
        int passage,
        int width,
        int inside,
        int hall,
        List<int> starts,
        List<int> widths,
        int doorColumn,
        Func<int, int, Vector2i> at,
        System.Random random)
    {
        for (var k = 1; k <= passage; k++)
        {
            Open(shape, mouth + outward * k, annex.Floor);
        }

        // The stone round it, so it sits in the rock and not on whatever lies past the cave.
        for (var u = -2; u <= width + 1; u++)
        {
            for (var v = -1; v <= inside + 2; v++)
            {
                var tile = at(u, v);
                var ring = u == -2 || u == width + 1 || v == -1 || v == inside + 2;
                if (ring && tile != mouth + outward * passage)
                {
                    shape.Rock.Add(tile);
                    shape.Cleared.Remove(tile);
                }
            }
        }

        // Its walls, and the floor inside.
        for (var u = -1; u <= width; u++)
        {
            for (var v = 0; v <= inside + 1; v++)
            {
                var tile = at(u, v);
                shape.Cleared.Remove(tile);
                if (u == -1 || u == width || v == 0 || v == inside + 1)
                    shape.WallOverrides[tile] = annex.Wall;
                else
                    Open(shape, tile, annex.Floor);
            }
        }

        var doorways = new HashSet<Vector2i>();
        var front = at(doorColumn, 0);
        Doorway(shape, front, annex.Floor, annex.Doors, random);
        doorways.Add(front);

        // Inner walls: across behind the hall, and between the rooms, each room with its own doorway.
        var roomFrom = hall > 0 ? hall + 2 : 1;
        for (var i = 0; i < starts.Count; i++)
        {
            if (hall > 0)
            {
                var doorway = at(starts[i] + random.Next(widths[i]), hall + 1);
                for (var u = starts[i] - (i == 0 ? 0 : 1); u < starts[i] + widths[i]; u++)
                {
                    Wall(shape, at(u, hall + 1), annex.Wall);
                }

                Doorway(shape, doorway, annex.Floor, annex.InnerDoors, random);
                doorways.Add(doorway);
            }

            if (i == 0)
                continue;

            var column = starts[i] - 1;
            for (var v = roomFrom; v <= inside; v++)
            {
                Wall(shape, at(column, v), annex.Wall);
            }

            if (hall == 0)
            {
                var doorway = at(column, 1 + random.Next(inside));
                Doorway(shape, doorway, annex.Floor, annex.InnerDoors, random);
                doorways.Add(doorway);
            }
        }

        // The rooms, furnished, with their backs to the rock away from the cave.
        var hung = new HashSet<Vector2i>();
        if (hall > 0)
            Furnish(shape, Rect(at, 0, 1, width - 1, hall), annex.HallKind is { } hallKind ? Kind(kinds, hallKind) : null, outward, doorways, hung, random);

        var left = new List<CFSiteRoomPrototype>();
        foreach (var id in annex.Rooms)
        {
            if (Kind(kinds, id) is { } kind)
                left.Add(kind);
        }

        var all = new List<CFSiteRoomPrototype>(left);
        for (var i = 0; i < starts.Count; i++)
        {
            var bounds = Rect(at, starts[i], roomFrom, starts[i] + widths[i] - 1, inside);
            var kind = CFRoomDresser.PickKind(left, bounds, random) ?? CFRoomDresser.PickKind(all, bounds, random);
            if (kind != null)
                left.Remove(kind);

            Furnish(shape, bounds, kind, outward, doorways, hung, random);
        }
    }

    private static CFSiteRoomPrototype? Kind(IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds, string id)
    {
        return kinds.TryGetValue(id, out var kind) ? kind : null;
    }

    /// <summary>The grid box covering a rectangle of the building's own layout, corners included.</summary>
    private static Box2i Rect(Func<int, int, Vector2i> at, int u1, int v1, int u2, int v2)
    {
        var a = at(u1, v1);
        var b = at(u2, v2);
        var min = new Vector2i(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
        var max = new Vector2i(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        return new Box2i(min, max + Vector2i.One);
    }

    /// <summary>An inner wall: the building's own, on a tile that is no longer floor.</summary>
    private static void Wall(CFSiteShape shape, Vector2i tile, EntProtoId wall)
    {
        shape.Floor.Remove(tile);
        shape.Walkable.Remove(tile);
        shape.Annexed.Remove(tile);
        shape.Tiles.Remove(tile);
        shape.WallOverrides[tile] = wall;
    }

    /// <summary>A gap in a wall, with a door in it when there are any to pick from.</summary>
    private static void Doorway(CFSiteShape shape, Vector2i tile, ProtoId<ContentTileDefinition> floor, List<EntProtoId> doors, System.Random random)
    {
        Open(shape, tile, floor, walkable: doors.Count == 0);
        if (doors.Count == 0)
            return;

        shape.Crossable.Add(tile);
        shape.Place(tile, doors[random.Next(doors.Count)], solid: false);
    }

    private static void Furnish(
        CFSiteShape shape,
        Box2i bounds,
        CFSiteRoomPrototype? kind,
        Vector2i back,
        HashSet<Vector2i> doorways,
        HashSet<Vector2i> hung,
        System.Random random)
    {
        var room = new CFSiteRoom(bounds, encounter: false)
        {
            Kind = kind?.ID,
            LootCrate = kind?.LootCrate,
            Back = back,
        };
        shape.Rooms.Add(room);
        if (kind == null)
            return;

        if (kind.Floors.Count > 0)
        {
            var floor = kind.Floors[random.Next(kind.Floors.Count)];
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    shape.Tiles[new Vector2i(x, y)] = floor;
                }
            }
        }

        CFRoomDresser.Dress(shape, room, kind, doorways, hung, random);
    }

    #endregion
}
