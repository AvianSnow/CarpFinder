using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.CF.Outdoors;
using Content.Server.CF.WorldSending;
using Content.Server.CF.ZLevels.Core;
using Content.Server.Parallax;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Builds a planet for an airship to land on: a map whose ground is a biome, a clear landing pad in the middle,
/// and an adventure site some way off, its encounters set for the level the crew picked.
/// A planet is a map-grid, so stock switches an airship that lands on it off until it jumps away again.
/// </summary>
public sealed partial class CFPlanetSystem : EntitySystem
{
    /// <summary>The radius of the cleared landing pad, in tiles. The airship lands at its middle.</summary>
    public const int LandingRadius = 15;

    /// <summary>What a random adventure puts at its deepest point.</summary>
    public static readonly EntProtoId DungeonCore = "CFDungeonCore";

    /// <summary>Half the width of the ground cleared around the road, in tiles.</summary>
    private const float PathHalfWidth = 2.5f;

    /// <summary>The road is this many tiles either side of its middle: 1 makes it three wide.</summary>
    private const int RoadHalfWidth = 1;

    /// <summary>The tile of the road from the landing pad to the site's entrance.</summary>
    private static readonly ProtoId<ContentTileDefinition> Road = "CFFloorCobblestone";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private CFAdventureSiteSystem _sites = default!;
    [Dependency] private CFOutdoorsSystem _outdoors = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFZLevelsSystem _zLevels = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private CFWorldSendingSystem _sending = default!;

    /// <summary>
    /// Loads a player-made adventure's map. On a map whose ground is the map itself (a planet), the airship lands at
    /// the map's <see cref="CFAirshipLandingComponent"/> marker, or else the adventure's <c>landing</c> point.
    /// On a sky map with islands it arrives beside the largest island. Returns null if the file does not load.
    /// </summary>
    public CFDestination? LoadMade(CFAdventurePrototype adventure)
    {
        if (adventure.Map is not { } path)
            return null;

        var options = new DeserializationOptions { InitializeMaps = true };
        if (!_loader.TryLoadMap(path, out var loaded, out var grids, options))
        {
            Log.Error($"Adventure {adventure.ID} could not load {path}.");
            return null;
        }

        var map = loaded.Value.Owner;
        _maps.SetPaused(map, false);

        // A gameMap's station links its levels at round start (CFStationZLevels). An adventure is no station,
        // so its levels are loaded and linked here, the same way.
        EntityUid? network = null;
        if (adventure.MapsAbove.Count > 0 || adventure.MapsBelow.Count > 0)
        {
            network = LinkLevels(adventure, map);
            if (network == null)
            {
                Del(map);
                return null;
            }
        }

        var levels = network is { } net ? Comp<CFZMapNetworkComponent>(net).ZLevelByEntity.Keys.ToList() : [];
        _sites.FillMapped(levels.Append(map).ToHashSet(), adventure.Level);
        _sending.Hide(map, network is { } linked ? Comp<CFZMapNetworkComponent>(linked).ZLevelByEntity.Keys : [], network);

        var landings = EntityQueryEnumerator<CFAirshipLandingComponent, TransformComponent>();
        while (landings.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == map)
                return new CFDestination(map, xform.Coordinates, null, network);
        }

        if (HasComp<MapGridComponent>(map))
            return new CFDestination(map, new EntityCoordinates(map, adventure.Landing), null, network);

        EntityUid? largest = null;
        var area = -1f;
        foreach (var grid in grids)
        {
            var size = grid.Comp.LocalAABB.Size.X * grid.Comp.LocalAABB.Size.Y;
            if (size > area)
            {
                largest = grid;
                area = size;
            }
        }

        if (largest == null)
        {
            Log.Error($"Adventure {adventure.ID}'s map {path} has no ground to arrive at.");
            DeleteDestination(map, network);
            return null;
        }

        return new CFDestination(map, null, largest, network);
    }

    /// <summary>
    /// Loads an adventure's floors above and below its ground and links all of them into one z-network,
    /// with the ground at depth 0. Returns the network, or null with everything it loaded deleted.
    /// </summary>
    private EntityUid? LinkLevels(CFAdventurePrototype adventure, EntityUid ground)
    {
        var levels = new Dictionary<EntityUid, int> { { ground, 0 } };
        var options = new DeserializationOptions { InitializeMaps = true };
        var name = Name(ground);

        bool Load(ResPath path, int depth)
        {
            if (!_loader.TryLoadMap(path, out var level, out _, options))
            {
                Log.Error($"Adventure {adventure.ID} could not load its level {depth}, {path}.");
                return false;
            }

            _maps.SetPaused(level.Value.Owner, false);
            _meta.SetEntityName(level.Value.Owner, $"{name} [{depth}]");
            levels.Add(level.Value.Owner, depth);
            return true;
        }

        var ok = true;
        var below = -adventure.MapsBelow.Count;
        foreach (var path in adventure.MapsBelow)
        {
            ok &= Load(path, below++);
        }

        var above = 1;
        foreach (var path in adventure.MapsAbove)
        {
            ok &= Load(path, above++);
        }

        var network = _zLevels.CreateMapNetwork();
        _meta.SetEntityName(network, $"Adventure z-network: {adventure.ID}");
        if (ok && _zLevels.TryAddMapsIntoNetwork(network, levels))
            return network;

        Log.Error($"Adventure {adventure.ID}'s levels could not be linked.");
        foreach (var level in levels.Keys)
        {
            if (level != ground)
                Del(level);
        }

        Del(network);
        return null;
    }

    /// <summary>Deletes an adventure's map, and every other level of its z-network if it has one.</summary>
    public void DeleteDestination(EntityUid map, EntityUid? network)
    {
        if (network is { } linked && !TerminatingOrDeleted(linked))
            _zLevels.DeleteMapNetwork(linked);
        else if (!TerminatingOrDeleted(map))
            QueueDel(map);
    }

    /// <summary>
    /// Removes everything anchored to the ground under an airship that has just set down on a map-grid, and one tile
    /// around it: the hull crushes rocks and plants as it lands. Mobs and loose items are left alone. With
    /// <paramref name="floraOnly"/>, only what the planet below grew (<see cref="CFPlanetFloraComponent"/>) is crushed:
    /// anything players or a site put there stays.
    /// </summary>
    public void ClearLanding(EntityUid airship, EntityUid map, bool floraOnly = false)
    {
        if (!TryComp(map, out MapGridComponent? ground) || !TryComp(airship, out MapGridComponent? hull))
            return;

        var matrix = _transform.GetWorldMatrix(airship);
        var under = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTiles(airship, hull);
        while (tiles.MoveNext(out var tile))
        {
            var centre = Vector2.Transform(new Vector2(tile!.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f), matrix);
            var below = _maps.WorldToTile(map, ground, centre);
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    under.Add(below + new Vector2i(x, y));
                }
            }
        }

        var crushed = new List<EntityUid>();
        foreach (var index in under)
        {
            var anchored = _maps.GetAnchoredEntities(map, ground, index);
            while (anchored.MoveNext(out var uid))
            {
                if (!floraOnly || HasComp<CFPlanetFloraComponent>(uid))
                    crushed.Add(uid.Value);
            }
        }

        foreach (var uid in crushed)
        {
            QueueDel(uid);
        }
    }

    /// <summary>
    /// Keeps a planet's biome from growing trees, rocks and plants inside a ship that has come down on its ground: each
    /// tile under the hull is reserved, as the landing pad is. Nothing already standing there is touched.
    /// </summary>
    public void ReserveUnder(EntityUid airship, EntityUid map)
    {
        if (!TryComp(map, out MapGridComponent? ground) || !HasComp<BiomeComponent>(map) ||
            !TryComp(airship, out MapGridComponent? hull))
        {
            return;
        }

        var matrix = _transform.GetWorldMatrix(airship);
        var tiles = _maps.GetAllTiles(airship, hull);
        var reserved = new List<(Vector2i, Tile)>();
        while (tiles.MoveNext(out var tile))
        {
            var centre = Vector2.Transform(new Vector2(tile!.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f), matrix);
            reserved.Clear();
            _biome.ReserveTiles(map, Box2.CenteredAround(centre, new Vector2(0.5f)), reserved, mapGrid: ground);
        }
    }

    /// <summary>
    /// Builds the planet on a new map, with the planet's own site, or <paramref name="siteId"/> in its place.
    /// Returns null, with the map deleted, if its site came out too small.
    /// </summary>
    public async Task<CFPlanet?> Generate(
        CFPlanetSitePrototype planet,
        int level,
        int partySize,
        int seed,
        ProtoId<CFAdventureSitePrototype>? siteId = null,
        bool paced = false,
        CFMuster? muster = null)
    {
        var map = _maps.CreateMap(out _);
        _meta.SetEntityName(map, Loc.GetString(planet.Name));
        _sending.Hide(map, []);

        // Sky air first, as every CF map generator does; the biome's planet setup then adds the ground and gravity.
        _outdoors.ApplySkyWorld(map);
        _biome.EnsurePlanet(map, _prototypes.Index(planet.Biome), seed, mapLight: planet.Light);
        var grid = Comp<MapGridComponent>(map);

        // Everything reserved is kept clear of the biome's plants, rocks and decals, so it is strewn with decals later.
        var cleared = new HashSet<Vector2i>();
        Reserve(map, grid, Box2.CenteredAround(Vector2.Zero, new Vector2(LandingRadius * 2)), cleared);

        var direction = new Angle(_random.NextDouble() * Math.Tau).ToVec();
        var middle = (direction * planet.SiteDistance).Floored();
        var site = _prototypes.Index(siteId ?? planet.Site);
        // A voyage's site is paced: one floor, its rooms climbing to a severe core (CFEncounterPacing).
        var layout = await _sites.GenerateOn(site, (map, grid), middle, Vector2i.Zero, level, partySize, seed, upperLevels: true,
            pacing: paced ? new CFDungeonPacing(CFDungeonKind.Standard, 0, 1, muster) : null);

        if (TerminatingOrDeleted(map))
        {
            _sites.DeleteLevels(layout?.LevelMaps);
            return null;
        }

        if (layout is not { } built)
        {
            Del(map);
            return null;
        }

        // A raised village's storeys and roofs are levels above the planet.
        EntityUid? network = null;
        if (built.LevelMaps is { Count: > 0 } upper)
        {
            network = LinkLevels(map, upper);
            if (network == null)
            {
                Del(map);
                return null;
            }

            _sending.Hide(map, upper.Values, network);
        }

        // The biome spawns its plants and rocks on any tile not marked as changed, floor or not.
        // Mark the whole site, and a road from the pad to the entrance, so nothing grows in the way.
        // A site in parts (a mega dungeon) keeps only its parts and the ways between them clear, not the ground between.
        foreach (var part in built.Areas ?? new List<Box2i> { built.Bounds })
        {
            Reserve(map, grid, new Box2(part.Left, part.Bottom, part.Right, part.Top), cleared);
        }

        ClearPath(map, grid, Vector2.Zero, built.Entrance, cleared, built.ArriveFrom, built.Floor);

        // The holes down to a village's basements: reserving fills an empty tile with the biome's ground, so each is
        // reserved and then opened again. Reserved, the biome never grows it back.
        if (built.Holes is { Count: > 0 } holes)
        {
            foreach (var hole in holes)
            {
                Reserve(map, grid, new Box2(hole.X + 0.25f, hole.Y + 0.25f, hole.X + 0.75f, hole.Y + 0.75f), cleared);
            }

            _maps.SetTiles(map, grid, holes.Select(hole => (hole, Tile.Empty)).ToList());
            cleared.ExceptWith(holes);

            // Dug on purpose: on a planet these are the only empty tiles a body falls through.
            var dug = EnsureComp<CFZLevelDugHolesComponent>(map);
            dug.Holes.UnionWith(holes);
            Dirty(map, dug);
        }

        var ownDecals = built.Decorated
            ?? (!site.Roofed && site.Decals != null ? new List<Box2i> { built.Bounds } : new List<Box2i>());
        if (planet.Decals is { } decals)
            _sites.Decorate((map, grid), decals, Bare((map, grid), cleared, ownDecals), seed + 2);

        // The goal: break it at the end of the dungeon for the adventure's XP.
        SpawnAtPosition(DungeonCore, _maps.GridTileToLocal(map, grid, built.Deepest));

        return new CFPlanet(
            map,
            new EntityCoordinates(map, Vector2.Zero),
            _maps.GridTileToLocal(map, grid, built.Entrance),
            _maps.GridTileToLocal(map, grid, built.Deepest),
            network);
    }

    /// <summary>
    /// Links a planet and the other levels its site raised into one z-network, the planet at depth 0, its storeys above
    /// and its basements below.
    /// Returns the network, or null with the upper levels and the network deleted.
    /// </summary>
    private EntityUid? LinkLevels(EntityUid planet, Dictionary<int, EntityUid> upper)
    {
        var name = Name(planet);
        var levels = new Dictionary<EntityUid, int> { { planet, 0 } };
        foreach (var (depth, level) in upper)
        {
            _meta.SetEntityName(level, $"{name} [{depth}]");
            levels[level] = depth;
        }

        var network = _zLevels.CreateMapNetwork();
        _meta.SetEntityName(network, $"Adventure z-network: {name}");
        if (_zLevels.TryAddMapsIntoNetwork(network, levels))
            return network;

        Log.Error($"Planet {name}'s upper levels could not be linked.");
        _sites.DeleteLevels(upper);
        Del(network);
        return null;
    }

    private void Reserve(EntityUid map, MapGridComponent grid, Box2 area, HashSet<Vector2i> cleared)
    {
        _biome.ReserveTiles(map, area, new List<(Vector2i, Tile)>(), mapGrid: grid);
        foreach (var tile in _maps.GetLocalTilesIntersecting(map, grid, area, false))
        {
            cleared.Add(tile.GridIndices);
        }
    }

    /// <summary>
    /// The ground kept clear that nothing else decorates: not under a site's roof, and not inside a site that is open
    /// to the sky and strews its own decals over itself (<paramref name="ownDecals"/>).
    /// </summary>
    private IEnumerable<Vector2i> Bare(Entity<MapGridComponent> grid, HashSet<Vector2i> cleared, List<Box2i> ownDecals)
    {
        TryComp(grid, out RoofComponent? roof);
        foreach (var tile in cleared)
        {
            if (roof != null && _roof.IsRooved((grid, grid.Comp, roof), tile))
                continue;

            if (ownDecals.Any(box => box.Contains(tile)))
                continue;

            yield return tile;
        }
    }

    /// <summary>How far out from a street's mouth a road turns to come straight in down the street.</summary>
    private const int RoadLeadIn = 8;

    /// <summary>
    /// Lays a cobblestone road from <paramref name="from"/>, where the airship lands, to the tile <paramref name="to"/>,
    /// the site's entrance, so the party can follow it. The ground either side is reserved too, so nothing grows on it.
    /// With <paramref name="arriveFrom"/>, the way out of a village at the street the entrance is on, the road goes to a
    /// point <see cref="RoadLeadIn"/> tiles out that way and then straight in, so it meets the street end to end. It lays
    /// nothing on <paramref name="keepOff"/>, the site's own floor.
    /// </summary>
    private void ClearPath(
        EntityUid map,
        MapGridComponent grid,
        Vector2 from,
        Vector2i to,
        HashSet<Vector2i> cleared,
        Vector2i? arriveFrom = null,
        HashSet<Vector2i>? keepOff = null)
    {
        var end = new Vector2(to.X + 0.5f, to.Y + 0.5f);
        var points = new List<Vector2> { from };
        if (arriveFrom is { } way)
            points.Add(end + new Vector2(way.X, way.Y) * RoadLeadIn);
        points.Add(end);

        var road = new HashSet<Vector2i>();
        for (var leg = 1; leg < points.Count; leg++)
        {
            var start = points[leg - 1];
            var stop = points[leg];
            var steps = (int) MathF.Ceiling((stop - start).Length());
            for (var i = 0; i <= steps; i++)
            {
                var point = Vector2.Lerp(start, stop, i / (float) Math.Max(1, steps));
                Reserve(map, grid, Box2.CenteredAround(point, new Vector2(PathHalfWidth * 2)), cleared);

                var centre = new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
                for (var x = -RoadHalfWidth; x <= RoadHalfWidth; x++)
                {
                    for (var y = -RoadHalfWidth; y <= RoadHalfWidth; y++)
                    {
                        road.Add(centre + new Vector2i(x, y));
                    }
                }
            }
        }

        var cobblestone = new Tile(_tiles[Road].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        foreach (var index in road)
        {
            if (keepOff != null && keepOff.Contains(index))
                continue;

            tiles.Add((index, cobblestone));
        }

        _maps.SetTiles(map, grid, tiles);
    }
}

/// <summary>
/// Where an adventure's airship goes: its map, and either a point to land at or a grid to arrive beside
/// (stock docks with it, or else finds open sky next to it). A map with levels has the z-network that links them.
/// </summary>
public readonly record struct CFDestination(EntityUid Map, EntityCoordinates? Landing, EntityUid? Beside, EntityUid? Network = null);

/// <summary>
/// A built planet: its map, where an airship lands, the site's entrance, its deepest point, and the z-network that links
/// it to the upper levels of a raised village, if its site raised one.
/// </summary>
public readonly record struct CFPlanet(
    EntityUid Map,
    EntityCoordinates Landing,
    EntityCoordinates Entrance,
    EntityCoordinates Deepest,
    EntityUid? Network = null);
