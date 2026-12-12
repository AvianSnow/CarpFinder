// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say. Roofs and weather are carried
// down from every anchored grid of a level by world tile, as a level may be a map holding grids.

using System.Linq;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Roof;
using Content.Shared.Light.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.ZLevels.Roof;

/// <summary>
/// Server-only roof calculation. Clients must not recalculate networked roof data on their own:
/// they receive grid chunks of different z-levels in arbitrary order and would overwrite
/// server state with results computed from partial data.
/// </summary>
public sealed partial class CFZLevelsRoofSystem : CFSharedZLevelsRoofSystem
{
    private readonly HashSet<Vector2i> _roofMap = new();
    private readonly HashSet<Vector2i> _weatherMap = new();

    [SubscribeLocalEvent]
    private void OnMapNetworkUpdated(CFZLevelMapNetworkUpdatedEvent args)
    {
        if (!TryComp<CFZMapNetworkComponent>(args.Network, out var network))
            return;

        RecalculateMapRoofs((args.Network, network));
    }

    /// <summary>
    /// The marker can be (re)created after the network was built, e.g. when z-network components are added
    /// on MapInit of a map that was uninitialized at network creation, wiping the weather mask.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnZLevelRoofStartup(Entity<CFZLevelRoofComponent> ent, ref ComponentStartup args)
    {
        if (!ZMapQuery.HasComp(ent) || !ZLevel.TryGetMapNetwork(ent.Owner, out var network))
            return;

        RecalculateMapRoofs(network);
    }

    /// <summary>
    /// Propagates roof and weather state down through the z-map network.
    /// CarpFinder: a broadcast, so a tile changed on any grid of a level counts, not only on a level that is itself a
    /// grid with the roof marker: a level in the sky is a map holding a grid. Tiles are carried down by where they are
    /// in the world, so the grids of two levels need not line up.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (args.Changes.Length == 0)
            return;

        var grid = args.Entity;
        if (TerminatingOrDeleted(grid.Owner))
            return;

        if (!XformQuery.TryComp(grid.Owner, out var xform) || xform.MapUid is not { } map)
            return;
        if (TerminatingOrDeleted(map))
            return;
        if (!ZMapQuery.TryComp(map, out var zLevelMapComp) || !Shelters(grid.Owner, map))
            return;

        var mapsBelow = ZLevel.GetAllMapsBelow((map, zLevelMapComp));
        if (mapsBelow.Count == 0)
            return;

        RoofQuery.TryComp(grid, out var currentRoof);
        var covers = new (Vector2i World, bool Shadow, bool Weather)[args.Changes.Length];
        for (var i = 0; i < args.Changes.Length; i++)
        {
            var change = args.Changes[i];
            var shadow = currentRoof != null && Roof.IsRooved((grid, grid.Comp, currentRoof), change.GridIndices) ||
                         CastsShadow(change.NewTile);
            var weather = IsWeatherBlocked(grid.Owner, change.GridIndices) ||
                          BlocksWeather(change.NewTile);
            covers[i] = (WorldTile(grid, grid.Comp, change.GridIndices), shadow, weather);
        }

        // Nearest first: each level's own tile re-shields everything further down.
        var grids = new List<Entity<MapGridComponent>>();
        foreach (var mapBelow in mapsBelow)
        {
            LevelGrids(mapBelow, grids);
            for (var i = 0; i < covers.Length; i++)
            {
                ref var cover = ref covers[i];
                var shadowBelow = false;
                var weatherBelow = false;
                foreach (var below in grids)
                {
                    var index = GridTile(below, cover.World);
                    var roofBelow = EnsureComp<RoofComponent>(below);
                    Roof.SetRoof((below, below.Comp, roofBelow), index, cover.Shadow);
                    if (ZRoofQuery.TryComp(below, out var zRoofBelow))
                        SetWeatherBlocked((below, zRoofBelow), index, cover.Weather);

                    if (!Map.TryGetTile(below.Comp, index, out var tile))
                        continue;

                    shadowBelow |= CastsShadow(tile);
                    weatherBelow |= BlocksWeather(tile);
                }

                cover.Shadow |= shadowBelow;
                cover.Weather |= weatherBelow;
            }
        }
    }

    /// <summary>
    /// CarpFinder: the grids of a level that roof the levels below and are roofed by those above: the level itself
    /// when it is a grid (a planet), and every grid on it that is part of the world (<see cref="CFAnchoredGridComponent"/>).
    /// An airship moves, so it neither casts a roof nor keeps one.
    /// </summary>
    private void LevelGrids(EntityUid map, List<Entity<MapGridComponent>> grids)
    {
        grids.Clear();
        if (GridQuery.TryComp(map, out var mapGrid))
            grids.Add((map, mapGrid));

        var query = AllEntityQuery<MapGridComponent, CFAnchoredGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out _, out var xform))
        {
            if (uid != map && xform.MapUid == map)
                grids.Add((uid, grid));
        }
    }

    private bool Shelters(EntityUid grid, EntityUid map)
    {
        return grid == map || HasComp<CFAnchoredGridComponent>(grid);
    }

    /// <summary>CarpFinder: the world tile a grid's tile lies on.</summary>
    private Vector2i WorldTile(EntityUid grid, MapGridComponent comp, Vector2i index)
    {
        var centre = Map.GridTileToWorldPos(grid, comp, index);
        return new Vector2i((int) MathF.Floor(centre.X), (int) MathF.Floor(centre.Y));
    }

    /// <summary>CarpFinder: the tile of a grid that lies on a world tile.</summary>
    private Vector2i GridTile(Entity<MapGridComponent> grid, Vector2i world)
    {
        return Map.WorldToTile(grid, grid.Comp, new System.Numerics.Vector2(world.X + 0.5f, world.Y + 0.5f));
    }

    /// <summary>
    /// Recomputes every level's roof and weather mask from the levels above it.
    /// CarpFinder: every grid of a level counts (see <see cref="LevelGrids"/>), carried down by world tile, and a roof
    /// is only ever added here, never cleared: a generated site roofs its own caves and crypts on the planet below a
    /// village's storeys, and clearing the planet's roof would light them up. A tile taken away above is handled by
    /// <see cref="OnTileChanged"/>.
    /// </summary>
    private void RecalculateMapRoofs(Entity<CFZMapNetworkComponent> network)
    {
        _roofMap.Clear();
        _weatherMap.Clear();

        List<EntityUid> sortedMaps = new();
        foreach (var mapUid in network.Comp.ZLevels
                     .OrderByDescending(kv => kv.Key) // depth sorting
                     .Select(kv => kv.Value))
        {
            sortedMaps.Add(mapUid);
        }

        var grids = new List<Entity<MapGridComponent>>();
        var roofed = new List<Vector2i>();
        var shielded = new List<Vector2i>();
        foreach (var map in sortedMaps)
        {
            LevelGrids(map, grids);
            roofed.Clear();
            shielded.Clear();
            foreach (var grid in grids)
            {
                // Everything accumulated from the levels above covers this one, including its empty tiles
                // (e.g. an atrium hole under a glass roof).
                var roofComp = EnsureComp<RoofComponent>(grid);
                foreach (var world in _roofMap)
                {
                    Roof.SetRoof((grid, grid.Comp, roofComp), GridTile(grid, world), true);
                }

                Dirty(grid, roofComp);

                if (ZRoofQuery.TryComp(grid, out var zRoof))
                {
                    zRoof.WeatherData.Clear();
                    Dirty(grid, zRoof);
                    foreach (var world in _weatherMap)
                    {
                        SetWeatherBlocked((grid, zRoof), GridTile(grid, world), true);
                    }
                }

                var enumerator = Map.GetAllTiles(grid, grid.Comp);
                while (enumerator.MoveNext(out var tileRef))
                {
                    var world = WorldTile(grid, grid.Comp, tileRef.Value.GridIndices);
                    if (CastsShadow(tileRef.Value.Tile))
                        roofed.Add(world);

                    if (BlocksWeather(tileRef.Value.Tile))
                        shielded.Add(world);
                }
            }

            // Added after the level is done, so one grid of a level does not roof another beside it.
            _roofMap.UnionWith(roofed);
            _weatherMap.UnionWith(shielded);
        }
    }
}
