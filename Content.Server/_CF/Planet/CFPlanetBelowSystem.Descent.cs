using System.Linq;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Planet;

/// <summary>
/// Crypts and dungeons on the planet below go down three floors, one on each level under the surface, each the site
/// built as usual on a grid of its own dug out of the earth there. The stairs between floors are found where both floors
/// have room, and a stone building on the surface stands over the first.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>A level under the surface: breathable, with gravity, and unbreakable earth everywhere until dug.</summary>
    private EntityUid DeepMap()
    {
        var map = _maps.CreateMap(out _);
        _meta.SetEntityName(map, Loc.GetString("cf-planet-below-deep"));
        _outdoors.ApplySkyWorld(map);
        _sites.FillWithEarth(map);
        return map;
    }

    /// <summary>
    /// Builds a site that goes down: up to <paramref name="floors"/> floors on the levels under the surface, each the
    /// site built again a level harder, then the stairs between them, then <paramref name="hall"/> on the surface over
    /// the first. A floor below the last stair that fitted is thrown away. Null when not even the first floor and its
    /// way up could be built, with nothing left behind.
    /// </summary>
    public async Task<CFDescentResult?> BuildDescent(
        Entity<CFPlanetBelowComponent> ent,
        Vector2i region,
        int level,
        int seed,
        CFAdventureSitePrototype site,
        Vector2i middle,
        CFDescentHall hall,
        int floors,
        Vector2i? toward = null)
    {
        var comp = ent.Comp;
        var built = new List<(Entity<MapGridComponent> Grid, Vector2i Deepest)>();
        for (var i = 0; i < Math.Min(floors, comp.DeepMaps.Count); i++)
        {
            var map = comp.DeepMaps[i];
            if (TerminatingOrDeleted(map))
                break;

            var grid = LevelGrid(map);
            var gridComp = Comp<MapGridComponent>(grid);
            var layout = await _sites.GenerateOn(site, (grid, gridComp), middle, null,
                CFPlanetDescent.FloorLevel(level, i), CFEncounterRules.BaseParty, seed + 7919 * (i + 1));

            if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(map))
                break;

            if (layout is not { } laid)
            {
                QueueDel(grid);
                break;
            }

            _sites.DigOut(map, (grid, gridComp));
            built.Add(((grid, gridComp), laid.Deepest));
        }

        if (built.Count == 0 || comp.SurfaceMap is not { } surfaceMap || !TryComp(surfaceMap, out MapGridComponent? surfaceGrid))
        {
            foreach (var (grid, _) in built)
            {
                QueueDel(grid);
            }

            return null;
        }

        var free = built.Select(b => Free(b.Grid)).ToList();
        if (CFPlanetDescent.FindEntry(free[0], middle, toward) is not { } entry)
        {
            Log.Warning($"The {site.ID} in region {region} of the planet below has no room for its way up.");
            foreach (var (grid, _) in built)
            {
                QueueDel(grid);
            }

            return null;
        }

        SetStair(comp, built[0].Grid, free[0], entry);
        var record = new CFPlanetDescentBuilt { Region = region, Entry = entry };
        record.Floors.Add(built[0].Grid);

        var from = entry.Tile;
        var kept = 1;
        for (var i = 1; i < built.Count; i++)
        {
            if (CFPlanetDescent.FindStair(free[i - 1], free[i], from) is not { } stair)
            {
                Log.Warning($"Floor {i + 1} of the {site.ID} in region {region} of the planet below has no stair up, so it and those under it are left out.");
                for (var j = i; j < built.Count; j++)
                {
                    QueueDel(built[j].Grid);
                }

                break;
            }

            SetStair(comp, built[i].Grid, free[i], stair);
            Open(built[i - 1].Grid, stair);
            Place(comp.DescentRail, built[i - 1].Grid, stair.Tile, false, stair.Rotation);
            from = stair.Tile;
            record.Stairs.Add(stair);
            record.Floors.Add(built[i].Grid);
            kept++;
        }

        comp.Descents.Add(record);

        // The way down stays open: the ground's tiles are never laid over it.
        var plan = CFPlanetDescent.Hall(entry, hall);
        comp.Holes.UnionWith(entry.Opening);
        record.Hall = plan;
        SetHall(comp, (surfaceMap, surfaceGrid), hall, plan, entry);
        if (hall != CFDescentHall.CaveMouth && GridAt(comp, (surfaceMap, surfaceGrid), 1) is { } roofGrid)
            SetHallRoof(comp, roofGrid, plan);

        var deepest = built[kept - 1];
        return new CFDescentResult(entry, plan, deepest.Grid, deepest.Deepest, kept);
    }

    /// <summary>A built descent as a site's layout: the building's box is what the ground keeps clear.</summary>
    private static async Task<CFSiteLayout?> DescentLayout(Task<CFDescentResult?> building)
    {
        if (await building is not { } result)
            return null;

        return new CFSiteLayout(result.Entry.Arrival, result.Deepest, result.Hall.Bounds)
        {
            Areas = new List<Box2i> { result.Hall.Bounds },
        };
    }

    /// <summary>The tiles of a floor with floor on them and nothing anchored: where a stair can stand or be walked to.</summary>
    private HashSet<Vector2i> Free(Entity<MapGridComponent> grid)
    {
        var free = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tileRef))
        {
            var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tileRef.Value.GridIndices);
            if (!anchored.MoveNext(out _))
                free.Add(tileRef.Value.GridIndices);
        }

        return free;
    }

    /// <summary>Puts a stair on a floor, which is then no longer free where it stands and is walked onto from.</summary>
    private void SetStair(CFPlanetBelowComponent comp, Entity<MapGridComponent> grid, HashSet<Vector2i> free, CFDescentStair stair)
    {
        Place(comp.DescentStair, grid, stair.Tile, false, stair.Rotation);
        free.Remove(stair.Tile);
        free.Remove(stair.Approach);
    }

    /// <summary>Leaves a floor open over a stair, with nothing on the open tiles.</summary>
    private void Open(Entity<MapGridComponent> grid, CFDescentStair stair)
    {
        foreach (var tile in stair.Opening)
        {
            Clear(grid, tile);
        }

        _maps.SetTiles(grid, grid.Comp, stair.Opening.Select(tile => (tile, Tile.Empty)).ToList());
    }

    /// <summary>Deletes whatever is anchored on a tile.</summary>
    private void Clear(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
        var doomed = new List<EntityUid>();
        while (anchored.MoveNext(out var uid))
        {
            doomed.Add(uid.Value);
        }

        foreach (var uid in doomed)
        {
            Del(uid);
        }
    }

    /// <summary>
    /// Roofs the hall on the grid of the level above the ground: red roof tiles over its floor, walls and door, and a
    /// slope on each rim tile climbing in to a flat ridge, as a village house's roof is laid. The level grid is made
    /// with the world, so it is there whenever this region is built.
    /// </summary>
    private void SetHallRoof(CFPlanetBelowComponent comp, Entity<MapGridComponent> roof, CFDescentHallPlan hall)
    {
        var footprint = new HashSet<Vector2i>(hall.Floor.Concat(hall.Walls)) { hall.Door };
        var box = hall.Bounds;
        var ridge = new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1);

        bool InRidge(Vector2i t) => t.X >= ridge.Left && t.X < ridge.Right && t.Y >= ridge.Bottom && t.Y < ridge.Top;

        var tile = new Tile(_tiles[comp.HallRoofTile].TileId);
        foreach (var index in footprint)
        {
            Clear(roof, index);
        }

        _maps.SetTiles(roof, roof.Comp, footprint.Select(index => (index, tile)).ToList());

        var rim = footprint.Where(t => !InRidge(t)).ToList();
        foreach (var piece in CFCliffRim.Pieces(InRidge, rim))
        {
            var id = piece.Piece switch
            {
                CFCliffPiece.Straight => comp.HallRoofRamp,
                CFCliffPiece.OuterCorner => comp.HallRoofRampCorner,
                _ => comp.HallRoofRampInner,
            };

            var on = CFCliffRim.DrawnOn(piece);
            if (!footprint.Contains(on))
                continue;

            Place(id, roof, on, false, new Angle(CFHouseShaper.RampTurns(piece) * Math.PI / 2));
        }
    }

    /// <summary>
    /// Sets the building over the way down on the surface, over whatever grew there: its floor and walls, its door,
    /// the opening over the stair, and the rail round it.
    /// </summary>
    private void SetHall(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFDescentHall kind,
        CFDescentHallPlan hall, CFDescentStair entry)
    {
        var (floorId, wall) = kind switch
        {
            CFDescentHall.Temple => (comp.TempleFloor, comp.TempleWall),
            CFDescentHall.CaveMouth => (comp.CaveFloor, comp.CaveWall),
            _ => (comp.HallFloor, comp.HallWall),
        };
        var floor = new Tile(_tiles[floorId].TileId);

        for (var x = hall.Bounds.Left; x < hall.Bounds.Right; x++)
        {
            for (var y = hall.Bounds.Bottom; y < hall.Bounds.Top; y++)
            {
                Clear(surface, new Vector2i(x, y));
            }
        }

        var laid = hall.Floor.Concat(hall.Walls).Append(hall.Door).Select(tile => (tile, floor)).ToList();
        _maps.SetTiles(surface, surface.Comp, laid);

        foreach (var tile in hall.Walls)
        {
            Place(wall, surface, tile, false);
        }

        // A cave's mouth is only a way in, with no door.
        if (kind != CFDescentHall.CaveMouth)
            Place(comp.HallDoor, surface, hall.Door, false, entry.Rotation);

        Open(surface, entry);
        Place(comp.DescentRail, surface, entry.Tile, false, entry.Rotation);
    }
}

/// <summary>
/// A site built under the planet: the stair up from its first floor, the building over it, and the deepest floor kept,
/// with the site's deepest point on it, where the dungeon core goes.
/// </summary>
public sealed record CFDescentResult(CFDescentStair Entry, CFDescentHallPlan Hall, EntityUid DeepestGrid, Vector2i Deepest, int Floors);
