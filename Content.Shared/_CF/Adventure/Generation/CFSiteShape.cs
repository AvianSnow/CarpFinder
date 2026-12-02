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

    /// <summary>Wall tiles that get something other than the site's wall, such as a wall with ore in it.</summary>
    public readonly Dictionary<Vector2i, EntProtoId> WallOverrides = new();

    /// <summary>Everything spawned on the tiles: walls, doors, furniture, trees.</summary>
    public readonly List<CFSitePlacement> Entities = new();

    /// <summary>Tiles something solid stands on, so treasure crates are not put there.</summary>
    public readonly HashSet<Vector2i> Occupied = new();

    /// <summary>Rooms, if the layout has any. Encounters then go room by room.</summary>
    public readonly List<CFSiteRoom> Rooms = new();

    /// <summary>
    /// Whether the site gets a wall round every edge of its floor, as a cave or a dungeon does.
    /// Houses and forests stand on open ground and do not.
    /// </summary>
    public bool WallIn = true;

    /// <summary>Spawns <paramref name="id"/> on <paramref name="tile"/>, which counts as taken when <paramref name="solid"/>.</summary>
    public void Place(Vector2i tile, EntProtoId id, bool solid = true, Angle rotation = default)
    {
        Entities.Add(new CFSitePlacement(tile, id, rotation));
        if (solid)
            Occupied.Add(tile);
    }
}

/// <summary>One entity a site generator places.</summary>
public readonly record struct CFSitePlacement(Vector2i Tile, EntProtoId Id, Angle Rotation);

/// <summary>A room of a site: its floor, and whether monsters may wait in it.</summary>
public sealed class CFSiteRoom
{
    /// <summary>The room's floor, walls not included. Its right and top edges are exclusive.</summary>
    public Box2i Bounds;

    /// <summary>Whether an encounter can be placed here. A narrow cell or a hall that is only a way through says no.</summary>
    public bool Encounter = true;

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
