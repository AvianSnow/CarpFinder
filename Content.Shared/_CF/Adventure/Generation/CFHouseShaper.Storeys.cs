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
    /// below: in a back room, against an inner wall, climbing away from it. A building with nowhere for a stair loses
    /// that storey and the ones above it.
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
            var wanted = building.Storeys;
            if (wanted <= 1 || building.PrefabTag != null)
                continue;

            building.Storeys = 1;
            if (building.Material.Stairs is { } stairs && gen.UpperRooms.Count > 0)
                Raise(gen, kinds, building, wanted, stairs, shape, random);

            // A building that could not rise had its roof left off, so it gets one now.
            if (building.Storeys == 1)
                Reroof(gen, building, shape, random);
        }
    }

    private static void Reroof(CFHousesGenerator gen, Building building, CFSiteShape shape, System.Random random)
    {
        if (building.Material.Roof is not { } roof)
            return;

        var box = building.Footprint;
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                if (random.NextDouble() >= gen.RoofHoleChance)
                    shape.Place(new Vector2i(x, y), roof, solid: false);
            }
        }
    }

    private static void Raise(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        int wanted,
        EntProtoId stairs,
        CFSiteShape shape,
        System.Random random)
    {
        // levels[0] is the ground floor. clears[n] are the tiles of level n that nothing may be set on.
        var levels = new List<Building> { building };
        var clears = new List<HashSet<Vector2i>> { new() };
        var climbs = new List<(Vector2i Tile, Vector2i Climb)>();

        for (var s = 1; s < wanted; s++)
        {
            if (LayUpper(gen, building, s < wanted - 1, random) is not { } upper)
                break;

            var lo = levels[s - 1];
            var spots = StairSpots(lo, upper, s == 1 ? shape : null, clears[s - 1]);
            if (spots.Count == 0)
                break;

            var spot = spots[random.Next(spots.Count)];
            var around = new HashSet<Vector2i>(Around(spot.Tile));
            around.UnionWith(Around(spot.Tile + spot.Climb));

            // The ground floor is already furnished: what stands in the stair's way is taken away.
            if (s == 1)
            {
                shape.Entities.RemoveAll(e => around.Contains(e.Tile) && lo.Inside.Contains(e.Tile));
                foreach (var near in around)
                {
                    if (lo.Inside.Contains(near))
                        shape.Occupied.Remove(near);
                }
            }

            clears[s - 1].UnionWith(around);
            levels.Add(upper);
            clears.Add(new HashSet<Vector2i>(around));
            climbs.Add(spot);
        }

        if (levels.Count == 1)
            return;

        building.Storeys = levels.Count;

        // The stair on the ground, now the ground is dressed and the spot is known to be free.
        PlaceStair(shape, shape, climbs[0], 0, stairs);

        for (var s = 1; s < levels.Count; s++)
        {
            if (!shape.Upper.TryGetValue(s, out var up))
                shape.Upper[s] = up = new CFSiteShape { WallIn = false };

            Realize(gen, kinds, levels[s], building.Material, up, climbs[s - 1].Tile, random);
            if (s < climbs.Count)
                PlaceStair(shape, up, climbs[s], s, stairs);

            var hung = new HashSet<Vector2i>();
            foreach (var (bounds, kindId) in levels[s].Rooms)
            {
                kinds.TryGetValue(kindId, out var kind);
                var room = new CFSiteRoom(bounds, kind?.Encounter ?? true)
                {
                    Kind = kindId,
                    LootCrate = kind?.LootCrate,
                    Back = -building.Front,
                };
                up.Rooms.Add(room);
                if (kind != null)
                    CFRoomDresser.Dress(up, room, kind, levels[s].Doorways, hung, random, clears[s]);
            }
        }
    }

    private static void PlaceStair(CFSiteShape ground, CFSiteShape on, (Vector2i Tile, Vector2i Climb) stair, int depth, EntProtoId id)
    {
        on.Place(stair.Tile, id, solid: true, Turn(-stair.Climb));
        ground.Stairs.Add(new CFHouseStair(stair.Tile, stair.Climb, depth));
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
    /// storey, which may be one), split as the ground floor is. It has no front door.
    /// </summary>
    private static Building? LayUpper(CFHousesGenerator gen, Building ground, bool needBack, System.Random random)
    {
        var count = needBack ? 2 + random.Next(2) : 1 + random.Next(3);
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

        if (!Lay(level, rooms, random))
            return null;

        level.Doorways.Remove(level.Door);
        return level;
    }

    /// <summary>
    /// Where a stair from <paramref name="lo"/> up to <paramref name="hi"/> can go: a tile in a back room of the lower
    /// storey against an inner wall, climbing away from it, with its arrival tile above and only floor or wall in
    /// the tiles round either (the ground floor's furniture there is cleared once a spot is chosen). <paramref name="ground"/> is the shape of the lower storey if it is already dressed.
    /// </summary>
    private static List<(Vector2i Tile, Vector2i Climb)> StairSpots(Building lo, Building hi, CFSiteShape? ground, HashSet<Vector2i> loClear)
    {
        var spots = new List<(Vector2i, Vector2i)>();
        for (var r = 1; r < lo.Rooms.Count; r++)
        {
            var bounds = lo.Rooms[r].Bounds;
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    foreach (var climb in CFSiteTiles.Cardinal)
                    {
                        if (lo.InnerWalls.Contains(tile - climb) && Fits(lo, hi, ground, loClear, tile, climb))
                            spots.Add((tile, climb));
                    }
                }
            }
        }

        return spots;
    }

    private static bool Fits(Building lo, Building hi, CFSiteShape? ground, HashSet<Vector2i> loClear, Vector2i tile, Vector2i climb)
    {
        var arrival = tile + climb;
        bool Floor(Building level, Vector2i t) => level.Inside.Contains(t) && !level.Doorways.Contains(t);

        if (!Floor(lo, tile) || !Floor(lo, arrival) || !Floor(hi, tile) || !Floor(hi, arrival))
            return false;

        var side = new Vector2i(climb.Y, climb.X);
        bool Open(Vector2i t) => Floor(lo, t) && (ground == null || ground.Walkable.Contains(t));
        if (!Open(tile + side) && !Open(tile - side))
            return false;

        if (ground != null
            && (!ground.Walkable.Contains(tile) || !ground.Walkable.Contains(arrival)))
        {
            return false;
        }

        foreach (var near in Around(tile).Concat(Around(arrival)))
        {
            if (loClear.Contains(near) || lo.Doorways.Contains(near) || hi.Doorways.Contains(near))
                return false;

            if (ground != null && !lo.Walls.Contains(near) && !lo.InnerWalls.Contains(near) && !ground.Walkable.Contains(near))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Lays one upper storey: floors, doors in the doorways, walls with windows and frames, and the open hole where the
    /// stair from below comes through.
    /// </summary>
    private static void Realize(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building level,
        CFHouseMaterial material,
        CFSiteShape up,
        Vector2i hole,
        System.Random random)
    {
        var floor = material.Floors[random.Next(material.Floors.Count)];

        ProtoId<ContentTileDefinition> FloorTile(ProtoId<ContentTileDefinition> whole)
        {
            return material.BrokenFloors.Count > 0 && random.NextDouble() < gen.BrokenFloorChance
                ? material.BrokenFloors[random.Next(material.BrokenFloors.Count)]
                : whole;
        }

        var roomFloors = new Dictionary<Box2i, ProtoId<ContentTileDefinition>>();
        foreach (var (bounds, kindId) in level.Rooms)
        {
            roomFloors[bounds] = kinds.TryGetValue(kindId, out var kind) && kind.Floors.Count > 0
                ? kind.Floors[random.Next(kind.Floors.Count)]
                : floor;
        }

        foreach (var tile in CFSiteTiles.Sorted(level.Inside))
        {
            if (tile == hole || level.Doorways.Contains(tile))
                continue;

            var whole = floor;
            foreach (var (bounds, tileFloor) in roomFloors)
            {
                if (In(bounds, tile))
                    whole = tileFloor;
            }

            up.Tiles[tile] = FloorTile(whole);
            up.Floor.Add(tile);
            up.Walkable.Add(tile);
        }

        foreach (var tile in CFSiteTiles.Sorted(level.Doorways))
        {
            up.Tiles[tile] = floor;
            up.Floor.Add(tile);
            if (material.Doors.Count > 0)
            {
                up.Crossable.Add(tile);
                up.Place(tile, material.Doors[random.Next(material.Doors.Count)], solid: false);
            }
            else
            {
                up.Walkable.Add(tile);
            }
        }

        foreach (var tile in CFSiteTiles.Sorted(level.Walls))
        {
            up.Tiles[tile] = floor;
            var straight = Straight(level, tile);
            var roll = random.NextDouble();
            EntProtoId wall;
            if (straight && material.Frame is { } frame && roll < gen.FrameChance)
                wall = frame;
            else if (straight && material.Window is { } window && roll < gen.FrameChance + gen.WindowChance)
                wall = material.BrokenWindow is { } broken && random.NextDouble() < gen.BrokenWindowChance ? broken : window;
            else
                wall = material.Wall;

            up.Place(tile, wall, solid: true);
        }

        foreach (var tile in CFSiteTiles.Sorted(level.InnerWalls))
        {
            up.Tiles[tile] = floor;
            up.Place(tile, material.Wall, solid: true);
        }
    }
}
