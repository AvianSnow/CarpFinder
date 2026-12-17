using Content.Shared.CF.Lighting;
using System.Linq;
using System.Numerics;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Server.CF.ZLevels.Core;
using Content.Server.CF.ZLevels.Core.Components;
using Content.Server.Decals;
using Content.Server.Station.Events;
using Content.Shared.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.CF;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Planet;

/// <summary>
/// Builds the planet below a station that has <see cref="CFPlanetBelowComponent"/>: two maps of open sky under the
/// station's own, then a surface whose ground is laid region by region as players come near, from the tiles, plants,
/// rocks and decals of a biome template, with no biome on the map. A region away from the station may hold a site,
/// built flat with its encounters at the region's level, which goes by its distance from the spot under the station.
/// Built regions stay for the round.
/// </summary>
public sealed partial class CFPlanetBelowSystem : EntitySystem
{
    /// <summary>The side of a chunk of ground laid in one tick.</summary>
    public const int ChunkSize = 32;

    /// <summary>Tiles round a site that the ground's plants and rocks keep clear of.</summary>
    private const int SiteMargin = 2;

    private static readonly TimeSpan ScanEvery = TimeSpan.FromSeconds(1);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedBiomeSystem _biome = default!;
    [Dependency] private CFAdventureSiteSystem _sites = default!;
    [Dependency] private CFOutdoorsSystem _outdoors = default!;
    [Dependency] private CFZLevelsSystem _zLevels = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private CFAnchoredGridSystem _anchored = default!;

    [SubscribeLocalEvent(after: [typeof(CFZLevelsSystem)])]
    private void OnStationPostInit(Entity<CFPlanetBelowComponent> ent, ref StationPostInitEvent args)
    {
        if (!_cfg.GetCVar(CFCVars.PlanetBelow))
            return;

        if (_station.GetLargestGrid(ent.Owner) is not { } grid || Transform(grid).MapUid is not { } map ||
            !TryComp(grid, out MapGridComponent? gridComp))
        {
            Log.Error($"Station {ToPrettyString(ent)} has no grid to put a planet under.");
            return;
        }

        var centre = _transform.GetWorldMatrix(grid).TransformBox(gridComp.LocalAABB).Center;
        var network = TryComp(ent, out CFStationZLevelsComponent? levels) ? levels.ZNetworkEntity : null;
        Begin(ent, map, centre, _random.Next(), network);
    }

    /// <summary>
    /// Puts the planet under <paramref name="stationMap"/>, which is depth 0 of <paramref name="network"/>, or of a new
    /// network when there is none. The regions round the spot under <paramref name="centre"/> are queued at once.
    /// </summary>
    public void Begin(Entity<CFPlanetBelowComponent> ent, EntityUid stationMap, Vector2 centre, int seed, EntityUid? network = null)
    {
        var comp = ent.Comp;
        comp.Seed = seed;
        comp.Centre = new Vector2i((int) MathF.Floor(centre.X), (int) MathF.Floor(centre.Y));

        Entity<CFZMapNetworkComponent> net;
        if (network is { } existing && TryComp(existing, out CFZMapNetworkComponent? netComp))
        {
            net = (existing, netComp);
        }
        else
        {
            net = _zLevels.CreateMapNetwork();
            _zLevels.TryAddMapsIntoNetwork(net, new Dictionary<EntityUid, int> { { stationMap, 0 } });
        }

        comp.Network = net;
        var levels = new Dictionary<EntityUid, int>();
        var grids = new SortedDictionary<int, EntityUid>();
        for (var depth = -1; depth > comp.SurfaceDepth; depth--)
        {
            var sky = _maps.CreateMap(out _);
            _meta.SetEntityName(sky, Loc.GetString("cf-planet-below-sky"));
            _outdoors.ApplySkyWorld(sky);

            Daylight(sky, comp.Light);

            // The first level under the station stands for the long drop to the ground.
            if (depth == -1 && comp.LongDrop)
                EnsureComp<CFLongDropComponent>(sky);

            // The hills' tiers and trees' crowns stand on grids of their own on the levels just above the ground.
            if (depth - comp.SurfaceDepth <= GridLevels(comp))
                grids[depth - comp.SurfaceDepth] = LevelGrid(sky);

            levels[sky] = depth;
        }

        comp.LevelGrids = new List<EntityUid>(grids.Values);

        // Under the surface, earth for crypts and dungeons to be dug into.
        comp.DeepMaps.Clear();
        for (var floor = 1; floor <= comp.DescentFloors; floor++)
        {
            var deep = DeepMap();
            comp.DeepMaps.Add(deep);
            levels[deep] = comp.SurfaceDepth - floor;
        }

        var surface = CreateSurface(comp);
        levels[surface] = comp.SurfaceDepth;
        comp.SurfaceMap = surface;

        if (!_zLevels.TryAddMapsIntoNetwork(net, levels))
            Log.Error($"Could not put the planet below under {ToPrettyString(stationMap)}: its depths are taken.");

        if (comp.QueueOnBegin)
            Queue(ent, centre);
    }

    /// <summary>
    /// The planet's own levels by depth from its surface, for a site's storeys and basements: 1 up to one for each level
    /// grid above the surface, and -1 down to the deepest level of earth.
    /// </summary>
    public static Dictionary<int, EntityUid> WorldLevels(CFPlanetBelowComponent comp, IEntityManager entities)
    {
        var levels = new Dictionary<int, EntityUid>();
        for (var i = 0; i < comp.LevelGrids.Count; i++)
        {
            if (entities.GetComponentOrNull<TransformComponent>(comp.LevelGrids[i])?.MapUid is { } map)
                levels[i + 1] = map;
        }

        for (var i = 0; i < comp.DeepMaps.Count; i++)
        {
            levels[-1 - i] = comp.DeepMaps[i];
        }

        return levels;
    }

    /// <summary>
    /// How many levels above the surface get a grid for hills and trees: one for each tier and one for the crowns of
    /// trees on the highest, as far as there are levels under the station.
    /// </summary>
    public static int GridLevels(CFPlanetBelowComponent comp)
    {
        if (comp.Above is { } above)
            return Math.Clamp(above, 0, -1 - comp.SurfaceDepth);

        return Math.Clamp(comp.Terrain.MaxTier + 1, 0, -1 - comp.SurfaceDepth);
    }

    /// <summary>A map that is its own grid, lit and breathable like a planet, with no biome and no void under it.</summary>
    private EntityUid CreateSurface(CFPlanetBelowComponent comp)
    {
        var map = _maps.CreateMap(out _);
        _meta.SetEntityName(map, Loc.GetString("cf-planet-below-surface"));
        _outdoors.ApplySkyWorld(map);

        // Nothing lies under the ground, so nothing on it falls anywhere.
        RemComp<CFVoidComponent>(map);

        EnsureComp<MapGridComponent>(map);
        EnsureComp<CFPlanetGroundComponent>(map);

        var gravity = EnsureComp<GravityComponent>(map);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(map, gravity);

        EnsureComp<RoofComponent>(map);
        Daylight(map, comp.Light);
        return map;
    }

    /// <summary>As stock's planets: daylight, and the sun moving across the sky.</summary>
    private void Daylight(EntityUid map, Color colour)
    {
        var light = EnsureComp<MapLightComponent>(map);
        light.AmbientLightColor = colour;
        Dirty(map, light);
        // Moonlight at night, so the ground drawn below a ship or the castle is dim, not black.
        var cycle = EnsureComp<LightCycleComponent>(map);
        cycle.MinLightLevel = CFLightSystem.Moonlight;
        Dirty(map, cycle);
        EnsureComp<SunShadowComponent>(map);
        EnsureComp<SunShadowCycleComponent>(map);
    }

    /// <summary>
    /// A grid at the map's origin, so its tiles are the surface's, standing still like any level: gravity of its own,
    /// anchored against a ship that rams it, and no roof over the whole of it.
    /// </summary>
    private EntityUid LevelGrid(EntityUid map)
    {
        var grid = _maps.CreateGridEntity(Comp<MapComponent>(map).MapId);
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(grid, gravity);
        _anchored.Anchor(grid);
        EnsureComp<RoofComponent>(grid);
        RemComp<ImplicitRoofComponent>(grid);
        return grid;
    }

    /// <summary>Queues every region not yet begun within <see cref="CFPlanetBelowComponent.LoadMargin"/> of a world point.</summary>
    public void Queue(Entity<CFPlanetBelowComponent> ent, Vector2 world)
    {
        var comp = ent.Comp;
        var local = world - comp.Centre;
        foreach (var region in CFPlanetRules.RegionsNear(local, comp.RegionSize, comp.LoadMargin))
        {
            if (comp.Bounds is { } bounds && !CFPlanetRules.Meets(BoxOf(comp, region), bounds))
                continue;

            if (!comp.Started.Add(region))
                continue;

            comp.Queue.Add(Plan(comp, region));
        }
    }

    /// <summary>Queues every region whose box meets the bounds. Without bounds, the regions round the origin.</summary>
    public void QueueWorld(Entity<CFPlanetBelowComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Bounds is not { } bounds)
        {
            Queue(ent, Vector2.Zero);
            return;
        }

        var low = CFPlanetRules.RegionOf(bounds.BottomLeft - comp.Centre, comp.RegionSize);
        var high = CFPlanetRules.RegionOf(bounds.TopRight - comp.Centre, comp.RegionSize);
        for (var x = low.X; x <= high.X; x++)
        {
            for (var y = low.Y; y <= high.Y; y++)
            {
                var region = new Vector2i(x, y);
                if (!CFPlanetRules.Meets(BoxOf(comp, region), bounds) || !comp.Started.Add(region))
                    continue;

                comp.Queue.Add(Plan(comp, region));
            }
        }
    }

    /// <summary>The level of a region, fixed by the distance of its middle from the spot under the station.</summary>
    public int LevelOf(CFPlanetBelowComponent comp, Vector2i region)
    {
        if (comp.FixedLevel is { } fixedLevel)
            return fixedLevel;

        var distance = CFPlanetRules.RegionMiddle(region, comp.RegionSize).Length();
        return CFPlanetRules.LevelAt(distance, comp.Rings, CFPlanetRules.RegionSeed(comp.Seed, region));
    }

    /// <summary>The tiles of a region, on the surface's grid.</summary>
    public Box2i BoxOf(CFPlanetBelowComponent comp, Vector2i region)
    {
        var box = CFPlanetRules.RegionBox(region, comp.RegionSize);
        return new Box2i(box.BottomLeft + comp.Centre, box.TopRight + comp.Centre);
    }

    /// <summary>Whether any region is still being built.</summary>
    public bool Busy(CFPlanetBelowComponent comp)
    {
        return comp.Queue.Count > 0;
    }

    private CFPlanetRegionJob Plan(CFPlanetBelowComponent comp, Vector2i region)
    {
        var seed = CFPlanetRules.RegionSeed(comp.Seed, region);
        var job = new CFPlanetRegionJob
        {
            Region = region,
            Seed = seed,
            Level = LevelOf(comp, region),
        };

        var landing = new Box2i(comp.Centre - new Vector2i(comp.LandingRadius, comp.LandingRadius),
            comp.Centre + new Vector2i(comp.LandingRadius, comp.LandingRadius));
        job.Keep.Add(landing);
        job.Keep.AddRange(comp.Keep);

        // The regions round the spot under the station hold no site: that is where everyone comes down.
        var distance = CFPlanetRules.RegionMiddle(region, comp.RegionSize).Length();
        if (distance < comp.RegionSize || comp.Sites.Count == 0)
            return job;

        var random = new System.Random(seed);
        if (random.NextDouble() >= comp.SiteChance)
            return job;

        var total = comp.Sites.Sum(site => site.Weight);
        var roll = random.NextDouble() * total;
        foreach (var site in comp.Sites)
        {
            roll -= site.Weight;
            if (roll > 0)
                continue;

            job.Site = site.Site;
            job.Descends = site.Descends && site.Halls.Count > 0 && comp.DeepMaps.Count > 0;
            if (job.Descends)
            {
                job.HallKind = site.Halls[random.Next(site.Halls.Count)];
                job.Floors = site.Floors;
            }
            break;
        }

        job.Site ??= comp.Sites[^1].Site;
        return job;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<CFPlanetBelowComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.SurfaceMap is not { } surface || TerminatingOrDeleted(surface) ||
                !TryComp(surface, out MapGridComponent? grid))
            {
                continue;
            }

            if (_timing.CurTime >= comp.NextScan)
            {
                comp.NextScan = _timing.CurTime + ScanEvery;
                ScanPlayers((uid, comp));
            }

            // At least one step a tick, then more until the budget is spent or Work only had to wait.
            if (comp.Queue.Count == 0)
                continue;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                if (!Work((uid, comp), (surface, grid)) || comp.Queue.Count == 0)
                    break;
            }
            while (watch.Elapsed.TotalMilliseconds < comp.BuildBudgetMs);
        }
    }

    /// <summary>Queues the regions near every player with a body on any level of the planet's network.</summary>
    private void ScanPlayers(Entity<CFPlanetBelowComponent> ent)
    {
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (HasComp<GhostComponent>(uid) || xform.MapUid is not { } map ||
                !_zLevels.TryGetMapNetwork(map, out var network) || network.Owner != ent.Comp.Network)
            {
                continue;
            }

            Queue(ent, _transform.GetWorldPosition(xform));
        }
    }

    /// <summary>The next step of the first region in the queue: its site, then one chunk of its ground.</summary>
    private bool Work(Entity<CFPlanetBelowComponent> ent, Entity<MapGridComponent> surface)
    {
        var (uid, comp) = ent;
        var job = comp.Queue[0];
        var box = BoxOf(comp, job.Region);

        if (job.Site is { } siteId && job.Building == null)
        {
            var site = _prototypes.Index(siteId);
            var middle = (box.BottomLeft + box.TopRight) / 2;
            job.Building = job.Descends
                ? DescentLayout(BuildDescent((uid, comp), job.Region, job.Level, job.Seed, site, middle, job.HallKind, job.Floors, comp.Centre))
                : _sites.GenerateOn(site, surface, middle, comp.Centre, Math.Max(1, job.Level),
                    CFEncounterRules.BaseParty, job.Seed, upperLevels: true, levelMaps: WorldLevels(comp, EntityManager));
        }

        if (job.Building is { } building)
        {
            if (!building.IsCompleted)
                return false;

            job.Building = null;
            job.Site = null;
            // The task has finished, so reading its result cannot block.
#pragma warning disable RA0004
            var built = building.IsCompletedSuccessfully ? building.Result : null;
#pragma warning restore RA0004
            if (built is { } layout)
            {
                // The site's own openings, over a cellar's stair: the ground laid round it must leave them open.
                if (layout.Holes is { } holes)
                    comp.Holes.UnionWith(holes);

                foreach (var area in layout.Areas ?? new List<Box2i> { layout.Bounds })
                {
                    job.Keep.Add(new Box2i(area.BottomLeft - new Vector2i(SiteMargin, SiteMargin),
                        area.TopRight + new Vector2i(SiteMargin, SiteMargin)));
                }
            }
            else
            {
                Log.Warning($"A site in region {job.Region} of the planet below came out too small, so it has none.");
            }

            return true;
        }

        if (job.Plan == null)
        {
            job.Terrain = new CFPlanetTerrain(comp.Seed, comp.Terrain, job.Keep, comp.LevelGrids.Count, comp.KeepTiles);
            job.Plan = job.Terrain.Plan(box);
            return true;
        }

        var perSide = comp.RegionSize / ChunkSize;
        var chunk = job.NextChunk++;
        var origin = box.BottomLeft + new Vector2i(chunk % perSide, chunk / perSide) * ChunkSize;
        var chunkBox = new Box2i(origin, origin + new Vector2i(ChunkSize, ChunkSize));
        if (comp.Bounds is { } bounds)
        {
            chunkBox = new Box2i(Math.Max(chunkBox.Left, bounds.Left), Math.Max(chunkBox.Bottom, bounds.Bottom),
                Math.Min(chunkBox.Right, bounds.Right), Math.Min(chunkBox.Top, bounds.Top));
            if (chunkBox.Right <= chunkBox.Left || chunkBox.Top <= chunkBox.Bottom)
            {
                if (job.NextChunk >= perSide * perSide)
                    comp.Queue.RemoveAt(0);

                return true;
            }
        }

        var laid = LayTiles(comp, surface, chunkBox);
        if (comp.Unsown.Count > 0)
            Sow(comp, surface, chunkBox, laid);

        Raise(comp, surface, job.Terrain!, job.Plan, chunkBox);
        RaiseEdge(comp, surface, chunkBox);
        Grow(comp, surface, laid, tile => job.Plan.Reserved.Contains(tile) || Kept(job.Keep, tile) || comp.KeepTiles.Contains(tile));

        if (job.NextChunk >= perSide * perSide)
            comp.Queue.RemoveAt(0);

        return true;
    }

    /// <summary>Adds to <paramref name="laid"/> the ground in the box that was laid early and not yet grown.</summary>
    private void Sow(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, Box2i box,
        List<(Vector2i Index, Tile Tile)> laid)
    {
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var index = new Vector2i(x, y);
                if (comp.Unsown.Remove(index) && _maps.TryGetTileRef(surface, surface.Comp, index, out var tile) &&
                    !tile.Tile.IsEmpty)
                {
                    laid.Add((index, tile.Tile));
                }
            }
        }
    }

    /// <summary>Lays the template's ground on every empty tile of the box, and returns what it laid.</summary>
    public List<(Vector2i Index, Tile Tile)> LayTiles(CFPlanetBelowComponent comp, Entity<MapGridComponent> grid, Box2i box)
    {
        var layers = _prototypes.Index(comp.Surface).Layers;
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var index = new Vector2i(x, y);
                if (_maps.TryGetTileRef(grid, grid.Comp, index, out var existing) && !existing.Tile.IsEmpty ||
                    comp.Holes.Contains(index))
                {
                    continue;
                }

                if (_biome.TryGetTile(index, layers, comp.Seed, (Entity<MapGridComponent>?) null, out var tile))
                    tiles.Add((index, tile.Value));
            }
        }

        _maps.SetTiles(grid, grid.Comp, tiles);
        return tiles;
    }

    /// <summary>
    /// Grows the template's plants, rocks and decals on the tiles given, except where <paramref name="skip"/> says and
    /// where something is already anchored. What is spawned is marked as flora, which a landing airship crushes.
    /// </summary>
    public void Grow(CFPlanetBelowComponent comp, Entity<MapGridComponent> grid, List<(Vector2i Index, Tile Tile)> tiles,
        Func<Vector2i, bool> skip)
    {
        var layers = _prototypes.Index(comp.Surface).Layers;
        foreach (var (index, tile) in tiles)
        {
            if (skip(index))
                continue;

            var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, index);
            if (anchored.MoveNext(out _))
                continue;

            if (_biome.TryGetEntity(index, layers, tile, comp.Seed, (Entity<MapGridComponent>?) grid, out var proto))
            {
                var spawned = Spawn(proto, _maps.GridTileToLocal(grid, grid.Comp, index));
                var xform = Transform(spawned);
                if (!xform.Anchored)
                    _transform.AnchorEntity((spawned, xform), grid, index);

                EnsureComp<CFPlanetFloraComponent>(spawned);
                continue;
            }

            if (!_biome.TryGetDecals(index, layers, comp.Seed, (Entity<MapGridComponent>?) grid, out var decals))
                continue;

            foreach (var decal in decals)
            {
                _decals.TryAddDecal(decal.ID, new EntityCoordinates(grid, decal.Position), out _);
            }
        }
    }

    /// <summary>Lays a chunk of ground and grows it, with no hills or trees. For tests.</summary>
    public void LayGround(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, Box2i box, List<Box2i> keep)
    {
        Grow(comp, surface, LayTiles(comp, surface, box), tile => Kept(keep, tile));
    }

    private static bool Kept(List<Box2i> keep, Vector2i index)
    {
        foreach (var box in keep)
        {
            if (CFPlanetRules.InBox(box, index))
                return true;
        }

        return false;
    }
}
