using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// What a site generator made, before anything is on the grid: tiles, where a creature can walk, what stands where,
/// and the rooms. The server lays it out in one go. It has no game state, so layouts can be tested without a map.
/// </summary>
public sealed class CFSiteShape
{
    /// <summary>The tile to lay at each position, in grid tiles. Tiles a stock layout already laid are not listed.</summary>
    public readonly Dictionary<Vector2i, ProtoId<ContentTileDefinition>> Tiles = new();

    /// <summary>
    /// Every tile that belongs to the site, walkable or not (water, a chasm). A walled-in site is walled round these.
    /// </summary>
    public readonly HashSet<Vector2i> Floor = new();

    /// <summary>Floor a creature can stand on. Encounters, treasure and the core only go here.</summary>
    public readonly HashSet<Vector2i> Walkable = new();

    /// <summary>
    /// Tiles a creature can cross but nothing is put on: shallow water, bridges. They join the site up,
    /// but no encounter, crate or core is placed there.
    /// </summary>
    public readonly HashSet<Vector2i> Crossable = new();

    /// <summary>
    /// Tiles shut inside the site that nobody can reach, such as a hole the floor goes round. A walled-in site fills
    /// them with its wall, so they read as solid rock rather than a patch of ground behind the walls.
    /// </summary>
    public readonly HashSet<Vector2i> Rock = new();

    /// <summary>
    /// Tiles a stock layout laid that are not part of the site after all. They go back to the ground the map had:
    /// the planet's own, or nothing on a map without one.
    /// </summary>
    public readonly HashSet<Vector2i> Cleared = new();

    /// <summary>
    /// Tiles left open on this level, holes down to the level below, such as the way down to a village's cellar. They
    /// are in none of the other sets, and the map's own ground is taken away there too, so a planet's grass is gone.
    /// </summary>
    public readonly HashSet<Vector2i> Holes = new();

    /// <summary>Wall tiles that get something other than the site's wall, such as a wall with ore in it.</summary>
    public readonly Dictionary<Vector2i, EntProtoId> WallOverrides = new();

    /// <summary>
    /// Open ground that belongs to the site, such as a yard between houses. It gets <see cref="Ground"/> only where the
    /// map has no tile there, so a planet keeps its own grass.
    /// </summary>
    public readonly HashSet<Vector2i> GroundTiles = new();

    /// <summary>The tile laid on <see cref="GroundTiles"/> where the map has none.</summary>
    public ProtoId<ContentTileDefinition>? Ground;

    /// <summary>
    /// The tiles the site covers, for a site with no wall round it: a planet keeps its trees and rocks out of these.
    /// Left null, it is the bounds of <see cref="Floor"/>.
    /// </summary>
    public Box2i? Extent;

    /// <summary>Everything spawned on the tiles: walls, doors, furniture, trees.</summary>
    public readonly List<CFSitePlacement> Entities = new();

    /// <summary>Tiles something solid stands on, so treasure crates are not put there.</summary>
    public readonly HashSet<Vector2i> Occupied = new();

    /// <summary>
    /// Floor dug off the main site, such as a mineshaft off a cave (<see cref="CFCaveAnnexShaper"/>). The entrance,
    /// the encounters and the core are kept out of it, so it stays a side trip.
    /// </summary>
    public readonly HashSet<Vector2i> Annexed = new();

    /// <summary>
    /// Floor on this level that must stay free of treasure crates and the dungeon core: the ring round each stair, its
    /// arrival and the hole above it (<see cref="CFHouseShaper"/>). Creatures may still stand there.
    /// </summary>
    public readonly HashSet<Vector2i> KeepClear = new();

    /// <summary>
    /// Wall tiles nothing can hang on, such as a bare frame: a torch or painting mounted there would find no wall and
    /// fall away, so <see cref="CFRoomDresser"/> hangs nothing on them.
    /// </summary>
    public readonly HashSet<Vector2i> Bare = new();

    /// <summary>
    /// Where a boss keeps its treasure, such as a lair's (<see cref="CFLairShaper"/>). It gets a severe encounter's
    /// treasure, on top of any encounters the site has.
    /// </summary>
    public Vector2i? Hoard;

    /// <summary>Where a lair's boss spawner stands (<see cref="CFLairShaper"/>): a paced mega dungeon fills its core fight there.</summary>
    public Vector2i? Boss;

    /// <summary>
    /// Where a party coming down a stair from the floor above must land, such as a lair's landing before its rest room
    /// (<see cref="CFLairShaper"/>). Such a landing is the site's entrance: walled all round but for its way on.
    /// Empty for a site that can be come into anywhere.
    /// </summary>
    public readonly HashSet<Vector2i> Arrivals = new();

    /// <summary>
    /// More places a stair from the floor above may come down, each a chamber of its own off the site, such as the side
    /// chambers of a lair with several ways in (<see cref="CFLairShaper.SideChambers"/>). Empty for most sites.
    /// </summary>
    public readonly List<HashSet<Vector2i>> MoreArrivals = new();

    /// <summary>The tiles of a forest's trail (<see cref="CFForestShaper"/>), from its edge to its goal. Empty for any other site.</summary>
    public readonly HashSet<Vector2i> Trail = new();

    /// <summary>
    /// Where the way in should be, such as the start of a forest's trail. Left null, or not on free floor the site's
    /// walk reaches, the server picks the tile nearest the party's approach.
    /// </summary>
    public Vector2i? Entrance;

    /// <summary>
    /// The mouths of a village's streets (<see cref="CFHouseShaper"/>): the middle tile of each street where it meets the
    /// village's edge, and the way out of the village there. With no <see cref="Entrance"/>, the server takes the way in
    /// at one of these, and the road from the landing pad comes in down that street.
    /// </summary>
    public readonly List<(Vector2i Tile, Vector2i Out)> Gates = new();

    /// <summary>For a stage of a mega dungeon, where its way out on the far side should be, such as a trail's end.</summary>
    public Vector2i? Exit;

    /// <summary>
    /// Where the dungeon core should go, such as the clearing a forest's trail leads to. The room holding it is then the
    /// last to get an encounter. Left null, the core goes to the deepest room by walking distance.
    /// </summary>
    public Vector2i? Goal;

    /// <summary>Whether an encounter's monsters stand spread about their room, not all on one tile.</summary>
    public bool Spread;

    /// <summary>The way the outside lies from the entrance, where the site has a way in of its own to walk in by.</summary>
    public Vector2i? WayOut;

    /// <summary>Rooms, if the layout has any. Encounters then go room by room.</summary>
    public readonly List<CFSiteRoom> Rooms = new();

    /// <summary>
    /// Whether the site gets a wall round every edge of its floor, as a cave or a dungeon does.
    /// Houses and forests stand on open ground and do not.
    /// </summary>
    public bool WallIn = true;

    /// <summary>
    /// The levels of a building other than the ground, by depth (1 is the first storey up, -1 the first below), in ground grid
    /// coordinates. An upper shape has <see cref="WallIn"/> off and no <see cref="Ground"/>.
    /// </summary>
    public readonly Dictionary<int, CFSiteShape> Levels = new();

    /// <summary>Every stair that climbs from one storey of a raised building to the next, on every level.</summary>
    public readonly List<CFHouseStair> Stairs = new();

    /// <summary>Every wall ladder that climbs from one storey of a building to the next, on every level.</summary>
    public readonly List<CFHouseLadder> Ladders = new();

    /// <summary>
    /// Each storey a procedural building was rolled to rise to, in order: whether a stair could go anywhere, and what
    /// climbs to it in the end. A storey the building lost is listed with nothing, and the ones above it are not.
    /// </summary>
    public readonly List<CFHouseRise> Rises = new();

    /// <summary>The buildings laid from a hand-drawn plan (<see cref="CFBuildingPlanPrototype"/>), in ground grid tiles.</summary>
    public readonly List<CFPlacedPlan> Plans = new();

    /// <summary>The tiles of every bridge between two upper storeys, in order from one end to the other, with the level they are on. A tile left out by a hole is still listed.</summary>
    public readonly List<(int Depth, List<Vector2i> Tiles)> Bridges = new();

    /// <summary>The tiles of every balcony hung over the street, with the level they are on.</summary>
    public readonly List<(int Depth, List<Vector2i> Tiles)> Balconies = new();

    /// <summary>
    /// Every tunnel dug between two basements (<see cref="CFHouseShaper"/>), with the level it is on: its floor, and
    /// the doorway it opens through in each cellar's wall. Its tiles are also on that level's floor.
    /// </summary>
    public readonly List<CFSiteTunnel> Tunnels = new();

    /// <summary>Whether a creature can stand on or cross the tile, with nothing in the way.</summary>
    public bool Open(Vector2i tile)
    {
        return (Walkable.Contains(tile) || Crossable.Contains(tile)) && !Occupied.Contains(tile);
    }

    /// <summary>
    /// Whether something solid on <paramref name="tile"/> leaves the open tiles around it joined round the ring,
    /// so nothing that could be walked past before is cut off by it.
    /// </summary>
    public bool SafeToBlock(Vector2i tile)
    {
        if (!Walkable.Contains(tile) || Occupied.Contains(tile))
            return false;

        var ring = CFSiteTiles.Ring;
        var runs = 0;
        var any = false;
        for (var i = 0; i < ring.Length; i++)
        {
            var here = Open(tile + ring[i]);
            var before = Open(tile + ring[(i + ring.Length - 1) % ring.Length]);
            any |= here;
            if (here && !before)
                runs++;
        }

        return any && runs <= 1;
    }

    /// <summary>A tile in a passage one or two tiles wide, across or along.</summary>
    public bool Narrow(Vector2i tile)
    {
        return Span(tile, new Vector2i(1, 0)) <= 2 || Span(tile, new Vector2i(0, 1)) <= 2;
    }

    /// <summary>How many open tiles in a row pass through <paramref name="tile"/> along <paramref name="axis"/>, up to 5.</summary>
    private int Span(Vector2i tile, Vector2i axis)
    {
        var count = 1;
        for (var k = 1; k <= 2 && Open(tile + axis * k); k++)
        {
            count++;
        }

        for (var k = 1; k <= 2 && Open(tile - axis * k); k++)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// How to turn a door on <paramref name="tile"/> so it sits in its wall. A door's sprite shows its face at no turn,
    /// which suits a wall running east and west, with the way through north and south. With the way through east and
    /// west instead, the wall runs north and south, and the door is turned a quarter so its side shows. The way through
    /// is the axis with more open tiles beside the door, so a door with floor on one side only still turns right.
    /// </summary>
    public Angle DoorRotation(Vector2i tile)
    {
        var eastWest = OpenBeside(tile + new Vector2i(1, 0)) + OpenBeside(tile + new Vector2i(-1, 0));
        var northSouth = OpenBeside(tile + new Vector2i(0, 1)) + OpenBeside(tile + new Vector2i(0, -1));
        return eastWest > northSouth ? Angle.FromDegrees(90) : Angle.Zero;
    }

    /// <summary>
    /// Whether a tile beside a door can be walked into: floor, ground or a crossing, with no wall on it. A wall a
    /// shaper placed on a floor tile, as a house's are, is solid and on no walkable list; furniture keeps its tile
    /// walkable, so it does not count as wall.
    /// </summary>
    private int OpenBeside(Vector2i tile)
    {
        if (WallOverrides.ContainsKey(tile))
            return 0;

        var walkable = Walkable.Contains(tile) || Crossable.Contains(tile);
        if (Occupied.Contains(tile) && !walkable)
            return 0;

        return walkable || Floor.Contains(tile) || GroundTiles.Contains(tile) ? 1 : 0;
    }

    /// <summary>Spawns <paramref name="id"/> on <paramref name="tile"/>, which counts as taken when <paramref name="solid"/>.</summary>
    public void Place(Vector2i tile, EntProtoId id, bool solid = true, Angle rotation = default)
    {
        Entities.Add(new CFSitePlacement(tile, id, rotation));
        if (solid)
            Occupied.Add(tile);
    }
}

/// <summary>
/// A stair up: the tile it stands on, the way it climbs (the creature arrives on <c>Tile + Climb</c> one level up),
/// and the storey it stands on (0 for the ground). <paramref name="Drawn"/> when a building plan drew it: its opening
/// above is the <c>v</c> the plan drew.
/// </summary>
public readonly record struct CFHouseStair(Vector2i Tile, Vector2i Climb, int Depth, bool Drawn = false)
{
    /// <summary>
    /// The tiles left open one level up: the stair's own and, for one the shaper placed, the tile before its foot, so
    /// the opening runs two tiles along the way it climbs (<see cref="CFHouseShaper.StairOpening"/>). The arrival,
    /// <c>Tile + Climb</c>, is never open: it is stepped off onto.
    /// </summary>
    public Vector2i[] Opening => Drawn ? new[] { Tile } : CFHouseShaper.StairOpening(Tile, Climb);
}

/// <summary>
/// A wall ladder: the tile it stands on, the way to the wall it hangs on, and the depth of the level it stands on. The
/// tile above it on the next level is open; a climber comes over the top onto <see cref="StepOff"/>, the tile above the
/// wall, because it climbs by walking into the wall (<see cref="Content.Shared.CF.ZLevels.Ladder.CFLadderSystem"/>).
/// </summary>
public readonly record struct CFHouseLadder(Vector2i Tile, Vector2i Facing, int Depth)
{
    /// <summary>Where the climber steps off, on the level above.</summary>
    public Vector2i StepOff => Tile + Facing;

    /// <summary>Where the climber comes to the ladder from, on its own level.</summary>
    public Vector2i Approach => Tile - Facing;
}

/// <summary>
/// One storey a procedural building was rolled to rise to: its footprint, the depth climbed from, whether any try found a
/// stair spot, and what climbs to it: a stair, a ladder, or nothing (the storey was lost).
/// </summary>
public readonly record struct CFHouseRise(Box2i Footprint, int Depth, bool StairSpot, CFHouseClimb Climb);

/// <summary>What climbs to a storey of a raised building.</summary>
public enum CFHouseClimb : byte
{
    None,
    Stair,
    Ladder,
}

/// <summary>
/// A tunnel between two basements: the level it is on, its floor tiles, and the doorway it opens through at each end,
/// a tile of a cellar's wall left open.
/// </summary>
public readonly record struct CFSiteTunnel(int Depth, IReadOnlyList<Vector2i> Tiles, Vector2i From, Vector2i To);

/// <summary>
/// A building laid from a plan: its plan's id, the tiles it covers, the way from it to its street, and its front door.
/// </summary>
public readonly record struct CFPlacedPlan(string Id, Box2i Footprint, Vector2i Front, Vector2i Door);

/// <summary>One entity a site generator places.</summary>
public readonly record struct CFSitePlacement(Vector2i Tile, EntProtoId Id, Angle Rotation);

/// <summary>A room of a site: its floor, and whether monsters may wait in it.</summary>
public sealed class CFSiteRoom
{
    /// <summary>The room's floor, walls not included. Its right and top edges are exclusive.</summary>
    public Box2i Bounds;

    /// <summary>Whether an encounter can be placed here. A narrow cell or a hall that is only a way through says no.</summary>
    public bool Encounter = true;

    /// <summary>The crate an encounter's treasure is put in here, in place of the site's.</summary>
    public EntProtoId? LootCrate;

    /// <summary>The kind it was furnished as, if any.</summary>
    public string? Kind;

    /// <summary>
    /// The way to the room's back wall, where rows stand (a bar, pews, an altar). Left null, a side is picked at random.
    /// </summary>
    public Vector2i? Back;

    /// <summary>Whether it was furnished from one of its kind's layouts rather than its items.</summary>
    public bool LaidOut;

    /// <summary>Where it was laid out from, the index of the drawing in its kind's layouts. Null when not laid out.</summary>
    public int? Layout;

    public CFSiteRoom(Box2i bounds, bool encounter = true)
    {
        Bounds = bounds;
        Encounter = encounter;
    }

    /// <summary>The floor tile nearest the room's middle.</summary>
    public Vector2i Centre => new((Bounds.Left + Bounds.Right - 1) / 2, (Bounds.Bottom + Bounds.Top - 1) / 2);

    public bool Contains(Vector2i tile)
    {
        return tile.X >= Bounds.Left && tile.X < Bounds.Right && tile.Y >= Bounds.Bottom && tile.Y < Bounds.Top;
    }
}
