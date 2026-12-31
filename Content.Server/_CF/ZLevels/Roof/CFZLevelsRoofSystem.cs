// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say. Roofs and weather are carried
// down from every anchored grid of a level by world tile, as a level may be a map holding grids. Each lower grid
// remembers the roofs it was cast (CFZLevelCastRoofComponent), and only those are taken away, so a roof a site laid
// itself stays; a grid whose bounds do not reach a tile gets neither its roof nor its weather. A level that leaves its
// network loses the roofs cast on it.

using Content.Shared.CF.Adventure;
using System.Linq;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Roof;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Vector2 = System.Numerics.Vector2;

namespace Content.Server.CF.ZLevels.Roof;

/// <summary>
/// Server-only roof calculation. Clients must not recalculate networked roof data on their own:
/// they receive grid chunks of different z-levels in arbitrary order and would overwrite
/// server state with results computed from partial data.
/// </summary>
public sealed partial class CFZLevelsRoofSystem : CFSharedZLevelsRoofSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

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
    /// in the world, so the grids of two levels need not line up. A roof is cast with <see cref="CastRoof"/> and taken
    /// away with <see cref="UncastRoof"/>, so a roof this system did not lay is never cleared, and a grid whose bounds
    /// do not reach the tile is left alone (<see cref="ReachBox"/>).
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
                         Shadows(grid.Owner, change.GridIndices, change.NewTile);
            var weather = IsWeatherBlocked(grid.Owner, change.GridIndices) ||
                          BlocksWeather(change.NewTile);
            covers[i] = (WorldTile(grid, grid.Comp, change.GridIndices), shadow, weather);
        }

        // Nearest first: each level's own tile re-shields everything further down.
        var grids = new List<Entity<MapGridComponent>>();
        var boxes = new List<Box2?>();
        foreach (var mapBelow in mapsBelow)
        {
            // A level being deleted, as a planet is when the airship goes home, is left alone.
            if (TerminatingOrDeleted(mapBelow))
                continue;

            LevelGrids(mapBelow, grids);
            boxes.Clear();
            foreach (var below in grids)
            {
                boxes.Add(ReachBox(below));
            }

            for (var i = 0; i < covers.Length; i++)
            {
                ref var cover = ref covers[i];
                var shadowBelow = false;
                var weatherBelow = false;
                for (var g = 0; g < grids.Count; g++)
                {
                    var below = grids[g];
                    if (TerminatingOrDeleted(below) || !Reaches(boxes[g], cover.World))
                        continue;

                    var index = GridTile(below, cover.World);
                    if (cover.Shadow)
                        CastRoof(below, index);
                    else
                        UncastRoof(below, index);

                    if (ZRoofQuery.TryComp(below, out var zRoofBelow))
                        SetWeatherBlocked((below, zRoofBelow), index, cover.Weather);

                    if (!Map.TryGetTile(below.Comp, index, out var tile))
                        continue;

                    shadowBelow |= Shadows(below, index, tile);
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

    /// <summary>
    /// CarpFinder: anything with <see cref="IsRoofComponent"/> on a tile is a roof over it already, for drawing and
    /// for the rules, and every wall has it. A roof kept in <see cref="RoofComponent"/> as well is sent to clients
    /// again, whole, each time a tile of it changes, and under a hill nearly every tile holds a wall. So a cast roof
    /// is not kept where such a thing stands: it is taken off as one is set there, and laid when the last of them
    /// leaves a tile that something above still shades, so a tunnel dug into a hill is as dark as the hill was.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnRoofAnchorChanged(Entity<IsRoofComponent> ent, ref AnchorStateChangedEvent args)
    {
        var xform = args.Transform;
        if (xform.GridUid is not { } gridUid || TerminatingOrDeleted(gridUid) || !GridQuery.TryComp(gridUid, out var gridComp))
            return;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var index = Map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
        if (args.Anchored)
        {
            if (ent.Comp.Enabled)
                UncastRoof(grid, index);

            return;
        }

        if (!XformQuery.TryComp(gridUid, out var gridXform) || gridXform.MapUid is not { } map || TerminatingOrDeleted(map))
            return;

        if (!ZMapQuery.TryComp(map, out var level) || !Shelters(gridUid, map))
            return;

        // Another wall or roof still on the tile keeps it roofed.
        foreach (var other in Map.GetAnchoredEntities(gridUid, gridComp, index))
        {
            if (other != ent.Owner && TryComp(other, out IsRoofComponent? otherRoof) && otherRoof.Enabled)
                return;
        }

        if (!ShadedFromAbove((map, level), WorldTile(gridUid, gridComp, index)))
            return;

        var roof = EnsureComp<RoofComponent>(gridUid);
        if (HasRoofBit(roof, index))
            return;

        Roof.SetRoof((gridUid, gridComp, roof), index, true);
        EnsureComp<CFZLevelCastRoofComponent>(gridUid).Cast.Add(index);
    }

    /// <summary>CarpFinder: whether a floor on any level above keeps daylight off a world tile of this level.</summary>
    private bool ShadedFromAbove(Entity<CFZMapComponent> map, Vector2i world)
    {
        var centre = new Vector2(world.X + 0.5f, world.Y + 0.5f);
        var current = map;
        while (ZLevel.TryMapUp((current.Owner, current.Comp), out var above))
        {
            current = above;
            if (TerminatingOrDeleted(above) || !TryComp(above, out MapComponent? mapComp))
                continue;

            // The level itself, when it is a grid, and the grid of the world over the spot, if there is one.
            if (GridQuery.TryComp(above, out var ownGrid) && ShadesAt((above.Owner, ownGrid), world))
                return true;

            if (Map.TryFindGridAt(mapComp.MapId, centre, out var found, out var foundGrid) &&
                found != above.Owner && Shelters(found, above) && ShadesAt((found, foundGrid), world))
            {
                return true;
            }
        }

        return false;
    }

    private bool ShadesAt(Entity<MapGridComponent> grid, Vector2i world)
    {
        if (TerminatingOrDeleted(grid))
            return false;

        var index = GridTile(grid, world);
        if (RoofQuery.TryComp(grid, out var roof) && Roof.IsRooved((grid, grid.Comp, roof), index))
            return true;

        return Map.TryGetTile(grid.Comp, index, out var tile) && Shadows(grid, index, tile);
    }

    /// <summary>CarpFinder: whether the roof's own data has a tile, leaving out what stands on it.</summary>
    private static bool HasRoofBit(RoofComponent roof, Vector2i index)
    {
        var origin = SharedMapSystem.GetChunkIndices(index, RoofComponent.ChunkSize);
        if (!roof.Data.TryGetValue(origin, out var mask))
            return false;

        var relative = SharedMapSystem.GetChunkRelative(index, RoofComponent.ChunkSize);
        return (mask & ((ulong) 1 << (relative.X + relative.Y * RoofComponent.ChunkSize))) != 0;
    }

    /// <summary>
    /// CarpFinder: roofs a tile for a level above and remembers it in <see cref="CFZLevelCastRoofComponent"/>. A tile
    /// already roofed, by a generated site or anything else, is left as it is and not remembered, so it is never
    /// taken away by <see cref="UncastRoof"/>.
    /// </summary>
    private void CastRoof(Entity<MapGridComponent> grid, Vector2i index)
    {
        var roof = EnsureComp<RoofComponent>(grid);
        if (Roof.IsRooved((grid, grid.Comp, roof), index))
            return;

        Roof.SetRoof((grid, grid.Comp, roof), index, true);
        EnsureComp<CFZLevelCastRoofComponent>(grid).Cast.Add(index);
    }

    /// <summary>CarpFinder: takes away a roof only when <see cref="CastRoof"/> laid it.</summary>
    private void UncastRoof(Entity<MapGridComponent> grid, Vector2i index)
    {
        if (!TryComp<CFZLevelCastRoofComponent>(grid, out var cast) || !cast.Cast.Remove(index))
            return;

        if (RoofQuery.TryComp(grid, out var roof))
            Roof.SetRoof((grid, grid.Comp, roof), index, false);
    }

    /// <summary>
    /// CarpFinder: un-roofs everything cast on the grids of a level that leaves its network, as nothing above it can
    /// roof it any more. The recalculation that follows only reaches the levels still in the network.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnRemovedFromNetwork(Entity<MapComponent> ent, ref CFMapRemovedFromZNetworkEvent args)
    {
        var grids = new List<Entity<MapGridComponent>>();
        LevelGrids(ent.Owner, grids);
        foreach (var grid in grids)
        {
            if (TerminatingOrDeleted(grid) || !TryComp<CFZLevelCastRoofComponent>(grid, out var cast) || cast.Cast.Count == 0)
                continue;

            if (RoofQuery.TryComp(grid, out var roof))
            {
                foreach (var index in cast.Cast)
                {
                    Roof.SetRoof((grid, grid.Comp, roof), index, false);
                }
            }

            cast.Cast.Clear();
        }
    }

    /// <summary>
    /// CarpFinder: the world box a grid's bounds cover, worked out once per grid per pass, or null for a level that is
    /// itself a grid (a planet), which reaches everywhere: its bounds only cover the chunks loaded so far, and a biome
    /// loads the ground under a village's storeys after they are built.
    /// </summary>
    private Box2? ReachBox(Entity<MapGridComponent> grid)
    {
        if (HasComp<MapComponent>(grid))
            return null;

        return _transform.GetWorldMatrix(grid).TransformBox(grid.Comp.LocalAABB);
    }

    /// <summary>
    /// CarpFinder: whether a grid's tile keeps daylight off the levels below: any floor that is not transparent, but
    /// for the tiles the grid lists as letting light through (<see cref="CFZLevelLightThroughComponent"/>).
    /// </summary>
    private bool Shadows(EntityUid grid, Vector2i index, Tile tile)
    {
        return CastsShadow(tile) &&
               !(TryComp(grid, out CFZLevelLightThroughComponent? through) && through.Tiles.Contains(index));
    }

    /// <summary>
    /// CarpFinder: whether a grid's world box (<see cref="ReachBox"/>) reaches a world tile's centre. A grid elsewhere on
    /// the level, such as another island far off, is neither roofed nor shielded from weather by a floor it does not
    /// lie under.
    /// </summary>
    private static bool Reaches(Box2? box, Vector2i world)
    {
        return box is not { } bounds || bounds.Contains(new Vector2(world.X + 0.5f, world.Y + 0.5f));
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
        return Map.WorldToTile(grid, grid.Comp, new Vector2(world.X + 0.5f, world.Y + 0.5f));
    }

    /// <summary>
    /// Recomputes every level's roof and weather mask from the levels above it.
    /// CarpFinder: every grid of a level counts (see <see cref="LevelGrids"/>), carried down by world tile. Every roof
    /// this system cast before (<see cref="CFZLevelCastRoofComponent"/>) is taken away first and then cast again, so a
    /// level or grid that is gone leaves no roof behind, while a roof a generated site laid itself (its caves and
    /// crypts on the planet under a village's storeys) is never touched. A grid whose bounds do not reach a tile gets
    /// neither roof nor weather from it (<see cref="ReachBox"/>).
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

        // Take back every roof cast before, on every level, before casting afresh.
        foreach (var map in sortedMaps)
        {
            LevelGrids(map, grids);
            foreach (var grid in grids)
            {
                if (!TryComp<CFZLevelCastRoofComponent>(grid, out var cast) || cast.Cast.Count == 0)
                    continue;

                if (RoofQuery.TryComp(grid, out var oldRoof))
                {
                    foreach (var index in cast.Cast)
                    {
                        Roof.SetRoof((grid, grid.Comp, oldRoof), index, false);
                    }
                }

                cast.Cast.Clear();
            }
        }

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
                var box = ReachBox(grid);
                var roofComp = EnsureComp<RoofComponent>(grid);
                foreach (var world in _roofMap)
                {
                    if (Reaches(box, world))
                        CastRoof(grid, GridTile(grid, world));
                }

                Dirty(grid, roofComp);

                if (ZRoofQuery.TryComp(grid, out var zRoof))
                {
                    zRoof.WeatherData.Clear();
                    Dirty(grid, zRoof);
                    foreach (var world in _weatherMap)
                    {
                        if (Reaches(box, world))
                            SetWeatherBlocked((grid, zRoof), GridTile(grid, world), true);
                    }
                }

                var enumerator = Map.GetAllTiles(grid, grid.Comp);
                while (enumerator.MoveNext(out var tileRef))
                {
                    var world = WorldTile(grid, grid.Comp, tileRef.Value.GridIndices);
                    if (Shadows(grid, tileRef.Value.GridIndices, tileRef.Value.Tile))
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
