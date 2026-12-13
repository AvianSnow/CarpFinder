using System.Linq;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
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
    /// Builds a site that goes down: each floor, then the stairs, from the bottom of the first floor up. Returns the
    /// surface building's box as the site's, for the ground to keep clear, or null when not even the first floor and
    /// its way up could be built. A floor below the last stair that fitted is thrown away.
    /// </summary>
    private async Task<CFSiteLayout?> BuildDescent(
        CFPlanetBelowComponent comp,
        CFPlanetRegionJob job,
        CFAdventureSitePrototype site,
        Vector2i middle)
    {
        var floors = new List<Entity<MapGridComponent>>();
        for (var i = 0; i < comp.DeepMaps.Count; i++)
        {
            var map = comp.DeepMaps[i];
            if (TerminatingOrDeleted(map))
                break;

            var grid = LevelGrid(map);
            var gridComp = Comp<MapGridComponent>(grid);
            var layout = await _sites.GenerateOn(site, (grid, gridComp), middle, null,
                CFPlanetDescent.FloorLevel(job.Level, i), CFEncounterRules.BaseParty, job.Seed + 7919 * (i + 1));

            if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(map))
                break;

            if (layout == null)
            {
                QueueDel(grid);
                break;
            }

            _sites.DigOut(map, (grid, gridComp));
            floors.Add((grid, gridComp));
        }

        if (floors.Count == 0)
            return null;

        var free = floors.Select(Free).ToList();
        if (CFPlanetDescent.FindEntry(free[0], middle) is not { } entry)
        {
            Log.Warning($"The crypt in region {job.Region} of the planet below has no room for its way up.");
            foreach (var floor in floors)
            {
                QueueDel(floor);
            }

            return null;
        }

        SetStair(comp, floors[0], free[0], entry);
        var built = new CFPlanetDescentBuilt { Region = job.Region, Entry = entry };
        built.Floors.Add(floors[0]);

        var from = entry.Tile;
        for (var i = 1; i < floors.Count; i++)
        {
            if (CFPlanetDescent.FindStair(free[i - 1], free[i], from) is not { } stair)
            {
                Log.Warning($"Floor {i + 1} of the crypt in region {job.Region} of the planet below has no stair up, so it and those under it are left out.");
                for (var j = i; j < floors.Count; j++)
                {
                    QueueDel(floors[j]);
                }

                break;
            }

            SetStair(comp, floors[i], free[i], stair);
            Open(floors[i - 1], stair);
            Place(comp.DescentRail, floors[i - 1], stair.Tile, false, stair.Rotation);
            from = stair.Tile;
            built.Stairs.Add(stair);
            built.Floors.Add(floors[i]);
        }

        comp.Descents.Add(built);

        job.Entry = entry;
        job.Hall = CFPlanetDescent.Hall(entry, job.HallKind);
        return new CFSiteLayout(entry.Arrival, from, job.Hall.Bounds)
        {
            Areas = new List<Box2i> { job.Hall.Bounds },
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
    /// Sets the building over the way down on the surface, over whatever grew there: its floor and walls, its door,
    /// the opening over the stair, and the rail round it.
    /// </summary>
    private void SetHall(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFDescentHall kind,
        CFDescentHallPlan hall, CFDescentStair entry)
    {
        var temple = kind == CFDescentHall.Temple;
        var floor = new Tile(_tiles[temple ? comp.TempleFloor : comp.HallFloor].TileId);
        var wall = temple ? comp.TempleWall : comp.HallWall;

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

        Place(comp.HallDoor, surface, hall.Door, false, entry.Rotation);
        Open(surface, entry);
        Place(comp.DescentRail, surface, entry.Tile, false, entry.Rotation);
    }
}
