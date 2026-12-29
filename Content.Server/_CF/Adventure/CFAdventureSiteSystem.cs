using Content.Shared.CF.Classes;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.CF.Character;
using Content.Server.CF.Outdoors;
using Content.Server.CF.Quests;
using Content.Server.Decals;
using Content.Server.Procedural;
using Content.Server.Spawners.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Procedural;
using Content.Server.Stack;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Character;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Traits;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.EntityTable;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Noise;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Generates adventure sites: a map from a dungeon layout, filled with encounters built from GM Core's XP budget,
/// hazards, and treasure by encounter, all for the party that opened it.
/// </summary>
public sealed partial class CFAdventureSiteSystem : EntitySystem
{
    /// <summary>A layout with less walkable floor than this is not used.</summary>
    private const int MinimumTiles = 50;

    private const int LevelRange = 4;

    /// <summary>A ruin's way in faces a point this far east, so it is on the side its island is approached from.</summary>
    private const int RuinApproach = 500;

    /// <summary>How far past the site's bounds a ruin's island reaches, at most.</summary>
    private const int RuinRim = 5;

    private static readonly ProtoId<ContentTileDefinition> RuinGround = "CFFloorDirt";

    /// <summary>A hidden marker that spawns one monster when a saved ruin is loaded into a round.</summary>
    private static readonly EntProtoId RuinMonsterSpawner = "CFRuinMonsterSpawner";

    /// <summary>The most items one treasure crate holds. What is left of its share goes in as coins.</summary>
    private const int MaxCrateItems = 4;
    private const string PortalPrototype = "CFAdventurePortal";

    private static readonly Vector2i[] Neighbours =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
        new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
    };

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFQuestBoardSystem _quests = default!;
    [Dependency] private DungeonSystem _dungeon = default!;
    [Dependency] private LinkedEntitySystem _links = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFOutdoorsSystem _outdoors = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedBiomeSystem _biome = default!;
    [Dependency] private EntityTableSystem _entityTables = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private CFAdjustmentSystem _adjustment = default!;
    [Dependency] private SharedRoofSystem _roof = default!;

    [SubscribeLocalEvent]
    private void OnInteractHand(Entity<CFAdventureRiftComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ = Open(ent, args.User);
    }

    /// <summary>Generates the rift's site for the user's company and replaces the rift with a portal pair.</summary>
    public async Task<bool> Open(Entity<CFAdventureRiftComponent> rift, EntityUid user)
    {
        if (rift.Comp.Opening)
            return false;

        rift.Comp.Opening = true;
        _popup.PopupEntity(Loc.GetString("cf-adventure-opening"), rift, user);

        var site = _prototypes.Index(rift.Comp.Site);
        var (level, size) = _experience.Party(user);
        var entry = await Generate(site, level, size, _random.Next());

        if (TerminatingOrDeleted(rift))
            return false;

        if (entry is not { } coordinates)
        {
            rift.Comp.Opening = false;
            _popup.PopupEntity(Loc.GetString("cf-adventure-failed"), rift, user);
            return false;
        }

        var near = SpawnAtPosition(PortalPrototype, Transform(rift).Coordinates);
        var far = SpawnAtPosition(PortalPrototype, coordinates);
        _links.TryLink(near, far);
        QueueDel(rift);
        return true;
    }

    /// <summary>Builds a site on a new map. Returns the entrance, or null if the layout came out too small.</summary>
    public async Task<EntityCoordinates?> Generate(CFAdventureSitePrototype site, int partyLevel, int partySize, int seed)
    {
        var map = _maps.CreateMap(out _);
        var grid = EnsureComp<MapGridComponent>(map);

        var gravity = EnsureComp<GravityComponent>(map);
        gravity.Enabled = true;
        Dirty(map, gravity);

        _outdoors.ApplySkyWorld(map);

        var light = EnsureComp<MapLightComponent>(map);
        light.AmbientLightColor = site.Light;
        Dirty(map, light);

        var layout = await GenerateOn(site, (map, grid), Vector2i.Zero, null, partyLevel, partySize, seed);
        if (layout is not { } built)
        {
            Del(map);
            return null;
        }

        return _maps.GridTileToLocal(map, grid, built.Entrance);
    }

    /// <summary>
    /// Builds a site onto a grid that already exists, around <paramref name="position"/>, such as a planet's ground.
    /// With an <paramref name="approach"/>, the entrance is the floor tile nearest it and the wall is left open there,
    /// so a party walking in from that point gets inside. Without one, the entrance is anywhere and the wall is closed.
    /// Returns null if the layout came out too small; the caller then throws the map away.
    /// With <paramref name="upperLevels"/>, a village raises some buildings two or three storeys, each level above the
    /// ground on a sky map of its own (<see cref="CFSiteLayout.LevelMaps"/>), which the caller links as z-levels, or, with
    /// <paramref name="levelMaps"/>, on grids on those maps of a world already linked (depth 1 the first storey, -1 a
    /// basement): then <see cref="CFSiteLayout.LevelMaps"/> holds only the maps it had to make.
    /// With <paramref name="accept"/>, the tiles the site will cover, wall included, are shown to it once the shape is
    /// worked out and before anything is set out or filled: when it refuses them, nothing is populated and this returns
    /// null, though a cave's own tiles are already on the grid. Not read for a mega dungeon.
    /// </summary>
    public async Task<CFSiteLayout?> GenerateOn(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> grid,
        Vector2i position,
        Vector2i? approach,
        int partyLevel,
        int partySize,
        int seed,
        bool upperLevels = false,
        IReadOnlyDictionary<int, EntityUid>? levelMaps = null,
        CFLevelBudget? budget = null,
        IReadOnlyList<CFThreat>? encounters = null,
        Func<IReadOnlySet<Vector2i>, bool>? accept = null,
        CFDungeonPacing? pacing = null)
    {
        if (site.Generator is CFMegaGenerator mega)
            return await GenerateMega(site, mega, grid, position, approach, partyLevel, partySize, seed, upperLevels, levelMaps,
                budget, pacing != null, pacing?.Muster);

        var stage = await BuildStage(site, grid, position, approach, null, false, encounters, partyLevel, partySize, seed,
            upperLevels, levelMaps, budget, accept, pacing);
        return stage?.Layout;
    }

    /// <summary>The index of the hardest fight of a list by its budget, quiet rooms aside (the last of equals), or -1.</summary>
    private static int HardestSlot(IReadOnlyList<CFEncounterSlot> slots)
    {
        var best = -1;
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i].Quiet)
                continue;

            if (best < 0 || slots[i].Budget >= slots[best].Budget)
                best = i;
        }

        return best < 0 ? slots.Count - 1 : best;
    }

    /// <summary>
    /// One site built: where it came out, its shape, every tile it covers, wall included, and the free floor a creature
    /// can walk to in it.
    /// </summary>
    /// <summary>
    /// The way a site faces when it is built with no axis and nothing to come from: north. Its entrance is on the south.
    /// Anything that works out where a part of a site will come out, before it is built, uses this.
    /// </summary>
    public static readonly Vector2i DefaultFacing = new(0, 1);

    private sealed record BuiltStage(CFSiteLayout Layout, CFSiteShape Shape, HashSet<Vector2i> Claimed, HashSet<Vector2i> Walkable);

    /// <summary>
    /// Builds one site around <paramref name="position"/>. With an <paramref name="axis"/>, as a stage of a mega dungeon,
    /// the entrance is on the side the axis comes from, lined up with <paramref name="approach"/>, and with
    /// <paramref name="exit"/> there is a way out on the far side too, its wall left open.
    /// </summary>
    private async Task<BuiltStage?> BuildStage(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> grid,
        Vector2i position,
        Vector2i? approach,
        Vector2i? axis,
        bool exit,
        IReadOnlyList<CFThreat>? encounters,
        int partyLevel,
        int partySize,
        int seed,
        bool upperLevels = false,
        IReadOnlyDictionary<int, EntityUid>? levelMaps = null,
        CFLevelBudget? budget = null,
        Func<IReadOnlySet<Vector2i>, bool>? accept = null,
        CFDungeonPacing? pacing = null)
    {
        var facing = axis ?? (approach is { } toward ? Cardinal(position - toward) : DefaultFacing);
        var (shape, stamps) = await Shape(site, grid, position, facing, approach, exit, seed, upperLevels, budget);
        if (TerminatingOrDeleted(grid))
            return null;

        // Asked before anything is laid or filled, so a site refused here takes no quest's seed into a crate.
        if (accept != null)
        {
            var footprint = Claimed(shape);
            footprint.UnionWith(shape.Tiles.Keys);
            if (!accept(footprint))
                return null;
        }

        Lay(grid, shape, partyLevel);
        Stamp(grid, shape, stamps);

        // The area a creature can get round, wading and crossing bridges included, and the free floor in it,
        // where encounters, crates and the core can go.
        var passable = new HashSet<Vector2i>(shape.Walkable);
        passable.UnionWith(shape.Crossable);
        var area = LargestArea(passable);
        var walkable = area.Where(t => shape.Walkable.Contains(t) && !shape.Occupied.Contains(t)).ToHashSet();
        if (walkable.Count < MinimumTiles)
        {
            Log.Warning($"Adventure site {site.ID} came out with {walkable.Count} walkable tiles.");
            return null;
        }

        if (site.Decals is { } decals)
            Decorate(grid, decals, walkable, seed);

        // The way in is into the site itself, never into a mineshaft or the like dug off it.
        var main = walkable.Where(t => !shape.Annexed.Contains(t)).ToHashSet();
        if (main.Count == 0)
            main = walkable;

        // A doorway is opened at the entrance on the side facing a point far off the way the party comes from.
        // A village is come into at the mouth of one of its streets, so the road from outside meets the street.
        var doors = new List<(Vector2i Door, Vector2i Approach)>();
        var gate = shape.Entrance == null ? PickGate(shape, main, position, approach, axis) : null;
        Vector2i entrance;
        Vector2i? way = null;
        if (axis is { } along)
        {
            entrance = gate?.Tile
                ?? Preferred(shape.Entrance, main)
                ?? Toward(Edge(main, shape, -along), position, -along, approach ?? position);
            if (approach != null)
                doors.Add((entrance, entrance - along * FarAway));

            if (exit)
            {
                // A village leaves down a street too: a gate facing on along the axis, before the edge's best tile.
                var out_ = PickGate(shape, main, position, approach, axis, exit: true)?.Tile
                    ?? Preferred(shape.Exit, main)
                    ?? Toward(Edge(main, shape, along), position, along, position);
                doors.Add((out_, out_ + along * FarAway));
                way = out_;
            }
        }
        else
        {
            entrance = gate?.Tile
                ?? Preferred(shape.Entrance, main)
                ?? (approach is { } from ? Nearest(main, from) : _random.Pick(main.ToList()));
            if (approach is { } from2)
                doors.Add((entrance, shape.WayOut is { } outward ? entrance + outward * FarAway : from2));
        }

        var bounds = shape.WallIn
            ? WallIn(grid, grid.Comp, site, shape, doors)
            : shape.Extent ?? Bounds(shape.Floor);
        if (site.Roofed && shape.WallIn)
            Roof(grid, shape);

        // Some of the encounters wait below, in the basements, as many as the generator asks and there are cellars for,
        // and then some upstairs from what is left: a tavern's cellar or a church's crypt is never left empty for an
        // upper floor. Both are taken off the end of the list, after the hardest is set aside: that one stays on the
        // ground for the deepest room, where the core is, so a boss fight never lands in a cellar or a bedroom. They
        // are moved, never added. At least one always stays on the ground. The XP budget is the same.
        // A voyage's floor is paced (CFEncounterPacing): its rooms climb toward the core, some quiet.
        IReadOnlyList<CFEncounterSlot> threats = CFEncounterPacing.Slots(encounters ?? site.Encounters, partySize, pacing);
        var upstairs = new List<CFEncounterSlot>();
        var below = new List<CFEncounterSlot>();
        var raised = upperLevels && shape.Levels.Count > 0;
        if (raised && site.Generator is CFHousesGenerator houses && threats.Count > 1)
        {
            var hardest = HardestSlot(threats);
            var rest = threats.Where((_, i) => i != hardest).ToList();
            var down = Math.Min(Math.Min(houses.BasementEncounters, BasementEncounterRooms(shape).Count), rest.Count);
            var up = Math.Min(Math.Min(houses.UpperEncounters, LevelEncounterRooms(shape).Count), rest.Count - down);
            below.AddRange(rest.Skip(rest.Count - down));
            upstairs.AddRange(rest.Skip(rest.Count - down - up).Take(up));
            threats = rest.Take(rest.Count - up - down).Append(threats[hardest]).ToList();
        }

        var deepest = Populate(site, grid, shape, area, walkable, entrance, partyLevel, partySize, threats, way, pacing?.Muster);

        // A paced mega dungeon's deepest floor is its lair: the boss's fight is the extreme core.
        if (pacing is { Kind: CFDungeonKind.Mega } pace && pace.Floor >= pace.Floors - 1 && shape.Boss is { } bossTile)
            CFMuster.SetOut(pacing?.Muster, partyLevel, partySize,
                (_, size) => TerminatingOrDeleted(grid) ? new List<EntityUid>() : FillBossFight(site, grid, bossTile, partyLevel, size));
        var upper = raised ? BuildLevels(site, grid, shape, upstairs, below, partyLevel, partySize, levelMaps, pacing?.Muster) : null;
        var layout = new CFSiteLayout(entrance, deepest, bounds)
        {
            Exit = way,
            Gates = shape.Gates,
            LevelMaps = upper,
            Holes = shape.Holes.Count > 0 ? shape.Holes : null,
            ArriveFrom = gate?.Out,
            Floor = gate != null ? shape.Floor : null,
            Clear = site.Generator is CFForestGenerator ? ForestClear(shape) : null,
            Arrivals = shape.Arrivals.Count > 0 ? shape.Arrivals : null,
            MoreArrivals = shape.MoreArrivals.Count > 0 ? shape.MoreArrivals : null,
            Hoard = shape.Hoard,
            // Where monsters are spread about, each chamber they hold, for a way in from above to keep clear of.
            Fights = shape.Spread ? shape.Rooms.Where(r => r.Encounter).Select(r => r.Bounds).ToList() : null,
        };
        return new BuiltStage(layout, shape, Claimed(shape), walkable);
    }

    /// <summary>A forest's clearings and every tile it laid or set anything on (<see cref="CFSiteLayout.Clear"/>).</summary>
    private static HashSet<Vector2i> ForestClear(CFSiteShape shape)
    {
        var clear = new HashSet<Vector2i>(shape.Tiles.Keys);
        clear.UnionWith(shape.KeepClear);
        clear.UnionWith(shape.Occupied);
        foreach (var placement in shape.Entities)
        {
            clear.Add(placement.Tile);
        }

        foreach (var room in shape.Rooms)
        {
            for (var x = room.Bounds.Left; x < room.Bounds.Right; x++)
            {
                for (var y = room.Bounds.Bottom; y < room.Bounds.Top; y++)
                {
                    clear.Add(new Vector2i(x, y));
                }
            }
        }

        return clear;
    }

    /// <summary>
    /// The street mouth a village is come into at (<see cref="CFSiteShape.Gates"/>), on free floor the site's walk
    /// reaches. With no <paramref name="axis"/> it is the one nearest <paramref name="approach"/>. With one, as a stage
    /// of a mega dungeon, it is one facing back along the axis, the best lined up by <see cref="Toward"/>. Null when
    /// the site has no such gate, and the usual rule picks the entrance.
    /// </summary>
    private static (Vector2i Tile, Vector2i Out)? PickGate(
        CFSiteShape shape,
        HashSet<Vector2i> main,
        Vector2i position,
        Vector2i? approach,
        Vector2i? axis,
        bool exit = false)
    {
        var gates = shape.Gates.Where(g => main.Contains(g.Tile)).ToList();
        if (axis is { } along)
            gates = gates.Where(g => g.Out == (exit ? along : -along)).ToList();

        if (gates.Count == 0)
            return null;

        if (exit && axis is { } forward)
        {
            var onward = Toward(gates.Select(g => g.Tile).ToHashSet(), position, forward, position);
            return gates.First(g => g.Tile == onward);
        }

        if (axis is { } back)
        {
            var best = Toward(gates.Select(g => g.Tile).ToHashSet(), position, -back, approach ?? position);
            return gates.First(g => g.Tile == best);
        }

        if (approach is not { } from)
            return null;

        var nearest = gates[0];
        foreach (var candidate in gates)
        {
            if (DistanceSquared(candidate.Tile, from) < DistanceSquared(nearest.Tile, from))
                nearest = candidate;
        }

        return nearest;
    }

    /// <summary>The tile the shaper asked for, if it is free floor the site's walk reaches.</summary>
    private static Vector2i? Preferred(Vector2i? tile, HashSet<Vector2i> main)
    {
        return tile is { } wanted && main.Contains(wanted) ? wanted : null;
    }

    /// <summary>A point this far off is as good as the direction it lies in.</summary>
    private const int FarAway = 10000;

    /// <summary>Every tile a site covers: a walled one its floor, the wall round it and its rock; an open one its extent.</summary>
    private static HashSet<Vector2i> Claimed(CFSiteShape shape)
    {
        var claimed = new HashSet<Vector2i>(shape.Floor);
        if (shape.WallIn)
        {
            claimed.UnionWith(shape.Rock);
            foreach (var tile in shape.Floor)
            {
                foreach (var offset in Neighbours)
                {
                    claimed.Add(tile + offset);
                }
            }

            return claimed;
        }

        var extent = shape.Extent ?? Bounds(shape.Floor);
        for (var x = extent.Left; x < extent.Right; x++)
        {
            for (var y = extent.Bottom; y < extent.Top; y++)
            {
                claimed.Add(new Vector2i(x, y));
            }
        }

        return claimed;
    }

    /// <summary>The tiles at the site's edge on the <paramref name="side"/> side: the next step that way is off its floor.</summary>
    private static HashSet<Vector2i> Edge(HashSet<Vector2i> tiles, CFSiteShape shape, Vector2i side)
    {
        var edge = tiles.Where(t => !shape.Floor.Contains(t + side) && !shape.Rock.Contains(t + side)).ToHashSet();
        return edge.Count > 0 ? edge : tiles;
    }

    /// <summary>
    /// The tile farthest along <paramref name="direction"/> from <paramref name="origin"/>, favouring one lined up with
    /// <paramref name="lineUp"/> across it, so stages and their links run straight.
    /// </summary>
    private static Vector2i Toward(HashSet<Vector2i> tiles, Vector2i origin, Vector2i direction, Vector2i lineUp)
    {
        var side = new Vector2i(-direction.Y, direction.X);
        var best = origin;
        var bestScore = int.MinValue;
        foreach (var tile in CFSiteTiles.Sorted(tiles))
        {
            var score = Dot(tile - origin, direction) * 4 - Math.Abs(Dot(tile - lineUp, side));
            if (score > bestScore)
            {
                best = tile;
                bestScore = score;
            }
        }

        return best;
    }

    private static int Dot(Vector2i a, Vector2i b)
    {
        return a.X * b.X + a.Y * b.Y;
    }

    /// <summary>The nearest of the four ways to <paramref name="offset"/>; east for none.</summary>
    public static Vector2i Cardinal(Vector2i offset)
    {
        if (offset == Vector2i.Zero)
            return new Vector2i(1, 0);

        return Math.Abs(offset.X) >= Math.Abs(offset.Y)
            ? new Vector2i(Math.Sign(offset.X), 0)
            : new Vector2i(0, Math.Sign(offset.Y));
    }

    /// <summary>Runs the site's generator. A cave's stock layout lays its own tiles; the shape then only says where they are.</summary>
    private async Task<(CFSiteShape Shape, List<(DungeonRoomPrototype Room, Box2i Footprint, Angle Rotation)> Stamps)> Shape(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> grid,
        Vector2i position,
        Vector2i axis,
        Vector2i? approach,
        bool exit,
        int seed,
        bool upperLevels,
        CFLevelBudget? budget = null)
    {
        var shape = new CFSiteShape();
        var stamps = new List<(DungeonRoomPrototype Room, Box2i Footprint, Angle Rotation)>();
        switch (site.Generator)
        {
            case CFForestGenerator forest:
                CFForestShaper.Shape(forest, forest.Rooms.Select(id => _prototypes.Index(id)).ToList(), seed, position, shape,
                    axis, approach, exit);
                break;
            case CFHousesGenerator houses:
                var plans = new Dictionary<string, CFBuildingPlanEntry>();
                foreach (var planId in houses.Buildings.SelectMany(building => building.Plans).Distinct())
                {
                    var plan = _prototypes.Index(planId);
                    plans[planId.Id] = new CFBuildingPlanEntry(plan, _prototypes.Index(plan.Legend));
                }

                var roomKinds = houses.Buildings
                    .SelectMany(building => building.Rooms)
                    .Concat(houses.UpperRooms)
                    .Concat(houses.Buildings.Where(building => building.Basement != null).Select(building => building.Basement!.Value))
                    .Concat(plans.Values.SelectMany(entry => entry.Plan.RoomKinds.Values))
                    .Distinct()
                    .ToDictionary(id => id.Id, id => _prototypes.Index(id));
                var legends = roomKinds.Values
                    .Where(kind => kind.Layouts.Count > 0)
                    .Select(kind => kind.LayoutLegend)
                    .Distinct()
                    .ToDictionary(id => id.Id, id => _prototypes.Index(id));
                var buildings = new Dictionary<string, List<DungeonRoomPrototype>>();
                foreach (var type in houses.Buildings)
                {
                    if (type.PrefabTag is { } tag && !buildings.ContainsKey(tag))
                        buildings[tag] = PrefabRooms(tag);
                }

                var sizes = buildings.ToDictionary(
                    kv => kv.Key,
                    kv => (IReadOnlyList<Vector2i>) kv.Value.Select(room => room.Size).ToList());
                foreach (var stamp in CFHouseShaper.Shape(houses, roomKinds, sizes, seed, position, shape, raise: upperLevels, plans: plans,
                    legends: legends, budget: budget))
                {
                    stamps.Add((buildings[stamp.Tag][stamp.Index], stamp.Footprint, stamp.Rotation));
                }
                break;
            case CFRoomsGenerator rooms:
                var kinds = rooms.Rooms.Select(id => _prototypes.Index(id)).ToList();
                var prefabs = PrefabRooms(rooms.PrefabTag);
                foreach (var stamp in CFRoomsShaper.Shape(rooms, kinds, prefabs.Select(r => r.Size).ToList(), seed, position, shape))
                {
                    var room = prefabs[stamp.Index];
                    stamps.Add((room, new Box2i(stamp.Origin, stamp.Origin + room.Size), Angle.Zero));
                }

                break;
            case CFCaveGenerator cave:
                // Stock's dungeon job lets the grid split when it is done. An anchored level grid must not: its pieces
                // would drift off as grids of their own, and each split deletes chunks the clients have not heard of yet.
                var blob = new HashSet<Vector2i>();
                if (cave is { Tunnels: null, Layout: { } layoutId })
                {
                    var couldSplit = grid.Comp.CanSplit;
                    var dungeons = await _dungeon.GenerateDungeonAsync(_prototypes.Index(layoutId), grid, grid.Comp, position, seed);
                    if (!TerminatingOrDeleted(grid))
                        grid.Comp.CanSplit = couldSplit;

                    foreach (var dungeon in dungeons)
                    {
                        blob.UnionWith(dungeon.AllTiles);
                    }
                }

                var annexRooms = new Dictionary<string, CFSiteRoomPrototype>();
                foreach (var building in cave.Annexes.OfType<CFCaveBuildingAnnex>())
                {
                    foreach (var id in building.HallKind is { } hall ? building.Rooms.Append(hall) : building.Rooms)
                    {
                        annexRooms[id.Id] = _prototypes.Index(id);
                    }
                }

                CFCaveShaper.Shape(cave, blob, seed, shape, annexRooms, position, approach);
                break;
            case CFLairGenerator lair:
                CFLairShaper.Shape(lair, _prototypes.Index(lair.RestKind), seed, position, axis, shape);
                break;
            default:
                throw new NotImplementedException($"Adventure site {site.ID} has a generator nobody builds: {site.Generator.GetType().Name}.");
        }

        return (shape, stamps);
    }

    /// <summary>
    /// Hand-mapped rooms: stock <c>dungeonRoom</c> prototypes with the tag, in a fixed order, leaving out any whose slot
    /// in its atlas has nothing mapped in it yet. The atlases list every slot, so a slot is used as soon as it is drawn in.
    /// </summary>
    public List<DungeonRoomPrototype> PrefabRooms(string? tag)
    {
        if (tag == null)
            return new List<DungeonRoomPrototype>();

        return _prototypes.EnumeratePrototypes<DungeonRoomPrototype>()
            .Where(room => room.Tags.Contains(tag) && IsMapped(room))
            .OrderBy(room => room.ID)
            .ToList();
    }

    /// <summary>Whether anything stands in the room's slot of its atlas, a wall, a door or a barrel.</summary>
    public bool IsMapped(DungeonRoomPrototype room)
    {
        var map = _maps.GetMapOrInvalid(_dungeon.GetOrCreateTemplate(room));
        var slot = new Box2(room.Offset, room.Offset + room.Size).Enlarged(-0.05f);
        return _lookup.AnyLocalEntitiesIntersecting(map, slot, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries);
    }

    /// <summary>
    /// Stamps the hand-mapped rooms and buildings into their footprints, turned as the shape says, then reads back
    /// what they laid: a tile left empty is no floor, a door's tile can be crossed, a wall or anything else solid
    /// cannot, and nothing is put on a tile something already stands on.
    /// </summary>
    private void Stamp(Entity<MapGridComponent> grid, CFSiteShape shape, List<(DungeonRoomPrototype Room, Box2i Footprint, Angle Rotation)> stamps)
    {
        foreach (var (room, footprint, rotation) in stamps)
        {
            var centre = (System.Numerics.Vector2) footprint.BottomLeft + (System.Numerics.Vector2) footprint.Size / 2f;
            _dungeon.SpawnRoom(grid, grid.Comp, Matrix3Helpers.CreateTransform(centre, rotation), room, null, clearExisting: true);

            for (var x = footprint.Left; x < footprint.Right; x++)
            {
                for (var y = footprint.Bottom; y < footprint.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (_maps.GetTileRef(grid, grid.Comp, tile).Tile.IsEmpty)
                    {
                        shape.Floor.Remove(tile);
                        shape.Walkable.Remove(tile);
                        continue;
                    }

                    var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
                    while (anchored.MoveNext(out var uid))
                    {
                        shape.Occupied.Add(tile);
                        if (HasComp<DoorComponent>(uid))
                        {
                            shape.Walkable.Remove(tile);
                            shape.Crossable.Add(tile);
                            break;
                        }

                        if (TryComp(uid, out PhysicsComponent? body) && body.CanCollide && body.Hard)
                            shape.Walkable.Remove(tile);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Gives tiles the site gave up back to the map's own ground, lays the shape's tiles in one batch,
    /// then spawns what stands on them.
    /// </summary>
    private void Lay(Entity<MapGridComponent> grid, CFSiteShape shape, int partyLevel)
    {
        if (shape.Cleared.Count > 0)
        {
            TryComp(grid, out BiomeComponent? biome);
            var ground = new List<(Vector2i, Tile)>(shape.Cleared.Count);
            foreach (var index in shape.Cleared)
            {
                var tile = biome != null && _biome.TryGetTile(index, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var found)
                    ? found.Value
                    : Tile.Empty;
                ground.Add((index, tile));
            }

            _maps.SetTiles(grid, grid.Comp, ground);
        }

        // Open ground keeps the map's own tile. Where there is none yet, a planet's comes from its biome, as the
        // chunk would get once loaded, and a map without one gets the site's ground.
        if (shape.GroundTiles.Count > 0)
        {
            TryComp(grid, out BiomeComponent? biome);
            Tile? fallback = shape.Ground is { } groundId ? new Tile(_tiles[groundId].TileId) : null;
            var bare = new List<(Vector2i, Tile)>();
            foreach (var index in shape.GroundTiles)
            {
                if (!_maps.GetTileRef(grid, grid.Comp, index).Tile.IsEmpty)
                    continue;

                if (biome != null && _biome.TryGetTile(index, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var found))
                    bare.Add((index, found.Value));
                else if (fallback is { } tile)
                    bare.Add((index, tile));
            }

            if (bare.Count > 0)
                _maps.SetTiles(grid, grid.Comp, bare);
        }

        if (shape.Tiles.Count > 0)
        {
            var tiles = new List<(Vector2i, Tile)>(shape.Tiles.Count);
            foreach (var (index, id) in shape.Tiles)
            {
                tiles.Add((index, new Tile(_tiles[id].TileId)));
            }

            _maps.SetTiles(grid, grid.Comp, tiles);
        }

        // Holes down to the level below take the map's own ground away too.
        if (shape.Holes.Count > 0)
            _maps.SetTiles(grid, grid.Comp, shape.Holes.Select(hole => (hole, Tile.Empty)).ToList());

        // A door is turned to sit in its wall, as a mapper would turn it, unless the shaper turned it already.
        var doors = new Dictionary<EntProtoId, bool>();
        foreach (var placement in shape.Entities)
        {
            var rotation = placement.Rotation;
            if (rotation == Angle.Zero && IsDoor(placement.Id, doors))
                rotation = shape.DoorRotation(placement.Tile);

            var uid = SpawnAtPosition(placement.Id, _maps.GridTileToLocal(grid, grid.Comp, placement.Tile));
            if (rotation != Angle.Zero)
                _transform.SetLocalRotation(uid, rotation);

            if (TryComp(uid, out CFTreasureComponent? treasure))
                FillFurniture((uid, treasure), partyLevel);
        }
    }

    private bool IsDoor(EntProtoId id, Dictionary<EntProtoId, bool> known)
    {
        if (!known.TryGetValue(id, out var door))
        {
            door = _prototypes.Index(id).TryComp(out DoorComponent? _, Factory);
            known[id] = door;
        }

        return door;
    }

    private static Box2i Bounds(HashSet<Vector2i> tiles)
    {
        var first = tiles.First();
        var bounds = new Box2i(first, first + Vector2i.One);
        foreach (var tile in tiles)
        {
            bounds = bounds.Union(new Box2i(tile, tile + Vector2i.One));
        }

        return bounds;
    }

    /// <summary>
    /// Builds a site as a floating ruin: on a new grid of <paramref name="mapId"/>, its way in to the east, with a
    /// ragged island of earth round it, gravity, and the shuttle component stock's grid spawning needs to set it beside
    /// a station. Build it on a paused map made without map init and save the grid, and it is a pre-init map file for
    /// <c>Resources/Maps/_CF/Ruins/</c>. Returns null, with the grid deleted, if the site came out too small.
    /// </summary>
    public async Task<Entity<MapGridComponent>?> BuildRuin(CFAdventureSitePrototype site, int partyLevel, int seed, MapId mapId)
    {
        var grid = _maps.CreateGridEntity(mapId);
        var layout = await GenerateOn(site, grid, Vector2i.Zero, new Vector2i(RuinApproach, 0), partyLevel, CFEncounterRules.BaseParty, seed);
        if (TerminatingOrDeleted(grid))
            return null;

        if (layout is not { } built)
        {
            Del(grid);
            return null;
        }

        var rim = Island(grid, built.Bounds, seed);
        if (site.Decals is { } decals)
            Decorate(grid, decals, rim, seed + 1);

        MonstersToSpawners(grid);
        EnsureComp<ShuttleComponent>(grid);

        // A ruin is part of the sky, not a ship: an airship that rams it stops instead of shoving it away.
        EnsureComp<CFAnchoredGridComponent>(grid);

        // Stock roofs a whole grid that is not a map (ImplicitRoof), which kept daylight off the rim and a village's
        // yards too. A roof of its own covers only what the site roofed, and stock drops the implicit one as it loads.
        EnsureComp<RoofComponent>(grid);
        RemComp<ImplicitRoofComponent>(grid);
        EnsureComp<CFIslandCliffsComponent>(grid);

        // Inherent, or stock turns it off as the grid loads, having found no gravity generator on it.
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(grid, gravity);
        return grid;
    }

    /// <summary>
    /// Mobs are never saved in a map (stock marks them <c>save: false</c>), so each monster on the grid becomes a hidden
    /// spawner that brings it back when the ruin is loaded into a round.
    /// </summary>
    private void MonstersToSpawners(EntityUid grid)
    {
        var monsters = new List<(EntityUid Uid, string Id, EntityCoordinates Where)>();
        var query = AllEntityQuery<CFCombatantComponent, MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var meta, out var xform))
        {
            if (xform.GridUid == grid && meta.EntityPrototype is { MapSavable: false } proto)
                monsters.Add((uid, proto.ID, xform.Coordinates));
        }

        foreach (var (uid, id, where) in monsters)
        {
            var spawner = SpawnAtPosition(RuinMonsterSpawner, where);
            EnsureComp<ConditionalSpawnerComponent>(spawner).Prototypes = new List<EntProtoId> { id };
            Del(uid);
        }
    }

    /// <summary>
    /// Earth under everything the site left bare inside its bounds, and a ragged rim a few tiles past them, so a ruin
    /// floats on an island of its own rather than in the shape of its walls.
    /// </summary>
    private HashSet<Vector2i> Island(Entity<MapGridComponent> grid, Box2i bounds, int seed)
    {
        var added = new HashSet<Vector2i>();
        var noise = new FastNoiseLite(seed + 13);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(0.15f);

        var earth = new Tile(_tiles[RuinGround].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = bounds.Left - RuinRim; x < bounds.Right + RuinRim; x++)
        {
            for (var y = bounds.Bottom - RuinRim; y < bounds.Top + RuinRim; y++)
            {
                var tile = new Vector2i(x, y);
                if (!_maps.GetTileRef(grid, grid.Comp, tile).Tile.IsEmpty)
                    continue;

                // How far out past the bounds, 0 inside them; the rim thins out with distance.
                var outX = Math.Max(Math.Max(bounds.Left - x, x - (bounds.Right - 1)), 0);
                var outY = Math.Max(Math.Max(bounds.Bottom - y, y - (bounds.Top - 1)), 0);
                var out_ = Math.Max(outX, outY);
                if (out_ <= 1 || noise.GetNoise(x, y) > (out_ - 1f) / RuinRim * 1.2f - 0.4f)
                    tiles.Add((tile, earth));
            }
        }

        _maps.SetTiles(grid, grid.Comp, tiles);
        added.UnionWith(tiles.Select(t => t.Item1));

        // Fill each notch of sky with island on three sides or more, until there are none, so the cliff round the rim
        // (CFIslandCliffs) runs clean rather than crowding a one-tile gap with pieces.
        var area = new Box2i(bounds.BottomLeft - new Vector2i(RuinRim, RuinRim), bounds.TopRight + new Vector2i(RuinRim, RuinRim));
        for (var pass = 0; pass < 10; pass++)
        {
            tiles.Clear();
            for (var x = area.Left; x < area.Right; x++)
            {
                for (var y = area.Bottom; y < area.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (!IsSky(grid, tile))
                        continue;

                    var sides = 0;
                    foreach (var side in RuinSides)
                    {
                        if (!IsSky(grid, tile + side))
                            sides++;
                    }

                    if (sides >= 3)
                        tiles.Add((tile, earth));
                }
            }

            if (tiles.Count == 0)
                break;

            _maps.SetTiles(grid, grid.Comp, tiles);
            added.UnionWith(tiles.Select(t => t.Item1));
        }

        return added;
    }

    /// <summary>
    /// Strews a <c>siteDecals</c> set over the given tiles, layer by layer, each tile rolled once per layer. The same
    /// seed and tiles give the same decals. Returns how many it put down.
    /// </summary>
    public int Decorate(Entity<MapGridComponent> grid, ProtoId<CFSiteDecalsPrototype> id, IEnumerable<Vector2i> tiles, int seed)
    {
        var set = _prototypes.Index(id);
        var random = new System.Random(seed);
        var sorted = CFSiteTiles.Sorted(tiles);
        var placed = 0;
        for (var i = 0; i < set.Layers.Count; i++)
        {
            var layer = set.Layers[i];
            if (layer.Decals.Count == 0)
                continue;

            FastNoiseLite? clumps = null;
            if (layer.ClumpFrequency > 0)
            {
                clumps = new FastNoiseLite(seed + 31 * (i + 1));
                clumps.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                clumps.SetFrequency(layer.ClumpFrequency);
            }

            HashSet<int>? allowed = layer.Tiles.Count == 0
                ? null
                : layer.Tiles.Select(t => (int) _tiles[t].TileId).ToHashSet();

            foreach (var tile in sorted)
            {
                if (allowed != null && !allowed.Contains(_maps.GetTileRef(grid, grid.Comp, tile).Tile.TypeId))
                    continue;
                if (clumps != null && clumps.GetNoise(tile.X, tile.Y) < layer.ClumpThreshold)
                    continue;
                if (random.NextDouble() >= layer.Chance)
                    continue;

                // A little off the tile's corner, so a meadow does not look laid out on a grid.
                var decal = layer.Decals[random.Next(layer.Decals.Count)];
                var offset = new System.Numerics.Vector2((float) (random.NextDouble() - 0.5) * 0.4f, (float) (random.NextDouble() - 0.5) * 0.4f);
                if (_decals.TryAddDecal(decal, new EntityCoordinates(grid, tile + offset), out _))
                    placed++;
            }
        }

        return placed;
    }

    private static readonly Vector2i[] RuinSides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private bool IsSky(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _maps.GetTileRef(grid, grid.Comp, tile).Tile.IsEmpty;
    }

    private static Vector2i Nearest(HashSet<Vector2i> tiles, Vector2i point)
    {
        var best = point;
        var bestDistance = int.MaxValue;
        foreach (var tile in tiles)
        {
            var distance = DistanceSquared(tile, point);
            if (distance < bestDistance)
            {
                best = tile;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>The biggest connected patch of floor. Noise layouts can leave islands nobody can reach.</summary>
    private static HashSet<Vector2i> LargestArea(HashSet<Vector2i> floor)
    {
        var best = new HashSet<Vector2i>();
        var seen = new HashSet<Vector2i>();
        foreach (var start in floor)
        {
            if (seen.Contains(start))
                continue;

            var area = new HashSet<Vector2i>();
            var open = new Queue<Vector2i>();
            open.Enqueue(start);
            seen.Add(start);
            while (open.TryDequeue(out var tile))
            {
                area.Add(tile);
                for (var i = 0; i < 4; i++)
                {
                    var next = tile + Neighbours[i];
                    if (floor.Contains(next) && seen.Add(next))
                        open.Enqueue(next);
                }
            }

            if (area.Count > best.Count)
                best = area;
        }

        return best;
    }

    /// <summary>
    /// Puts a floor and a wall on every empty tile that touches the floor, so nobody walks off the edge.
    /// For each door, the edge tiles beside it on the side facing its approach get floor and no wall, which is a way in
    /// or out. Returns the tiles the site covers, wall included.
    /// </summary>
    private Box2i WallIn(
        EntityUid map,
        MapGridComponent grid,
        CFAdventureSitePrototype site,
        CFSiteShape shape,
        List<(Vector2i Door, Vector2i Approach)> doors)
    {
        var floor = shape.Floor;
        var edge = new HashSet<Vector2i>(shape.Rock);
        foreach (var tile in floor)
        {
            foreach (var offset in Neighbours)
            {
                var next = tile + offset;
                if (!floor.Contains(next))
                    edge.Add(next);
            }
        }

        var ground = _maps.GetTileRef(map, grid, floor.First()).Tile;
        var bounds = new Box2i(edge.First(), edge.First());
        foreach (var tile in edge)
        {
            bounds = bounds.Union(new Box2i(tile, tile + Vector2i.One));
            _maps.SetTile(map, grid, tile, ground);
            if (doors.Any(d => IsDoorway(tile, d.Door, d.Approach)))
                continue;

            var wall = shape.WallOverrides.TryGetValue(tile, out var other) ? other : site.Wall;
            SpawnAtPosition(wall, _maps.GridTileToLocal(map, grid, tile));
        }

        return bounds;
    }

    /// <summary>
    /// Roofs the site's floor and the wall round it, doorway included, so the map's daylight and weather stay out.
    /// The client draws a roofed tile with no ambient light, and <c>CFLightSystem</c> counts it as darkness.
    /// </summary>
    private void Roof(Entity<MapGridComponent> grid, CFSiteShape shape)
    {
        var roof = EnsureComp<RoofComponent>(grid);
        var covered = new HashSet<Vector2i>(shape.Rock);
        foreach (var tile in shape.Floor)
        {
            covered.Add(tile);
            foreach (var offset in Neighbours)
            {
                covered.Add(tile + offset);
            }
        }

        foreach (var tile in covered)
        {
            _roof.SetRoof((grid, grid.Comp, roof), tile, true);
        }
    }

    private static int DistanceSquared(Vector2i a, Vector2i b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        return x * x + y * y;
    }

    /// <summary>An edge tile next to the entrance, no farther from the approach than the entrance is.</summary>
    private static bool IsDoorway(Vector2i tile, Vector2i entrance, Vector2i approach)
    {
        var step = tile - entrance;
        return Math.Abs(step.X) <= 1 && Math.Abs(step.Y) <= 1
            && DistanceSquared(tile, approach) <= DistanceSquared(entrance, approach);
    }

    /// <summary>Tiles in order of walking distance from <paramref name="start"/>.</summary>
    private static List<Vector2i> ByDistance(HashSet<Vector2i> walkable, Vector2i start)
    {
        var order = new List<Vector2i>();
        var seen = new HashSet<Vector2i> { start };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        while (open.TryDequeue(out var tile))
        {
            order.Add(tile);
            for (var i = 0; i < 4; i++)
            {
                var next = tile + Neighbours[i];
                if (walkable.Contains(next) && seen.Add(next))
                    open.Enqueue(next);
            }
        }

        return order;
    }

    /// <summary>
    /// Places every encounter, hazard and treasure, and returns the deepest tile, where the core goes.
    /// A site with rooms puts its encounters room by room in walking order, the last in the deepest room.
    /// One without spreads them along the walk, and the deepest tile is the farthest walk from the entrance.
    /// </summary>
    public Vector2i Populate(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> grid,
        CFSiteShape shape,
        HashSet<Vector2i> area,
        HashSet<Vector2i> walkable,
        Vector2i entrance,
        int partyLevel,
        int partySize,
        IReadOnlyList<CFEncounterSlot>? encounters = null,
        Vector2i? exit = null,
        CFMuster? muster = null)
    {
        // Walked through the whole area, water and bridges too, but only free floor is kept as a place for things.
        var order = ByDistance(area, entrance).Where(walkable.Contains).ToList();
        var rank = new Dictionary<Vector2i, int>(order.Count);
        for (var i = 0; i < order.Count; i++)
        {
            rank[order[i]] = i;
        }

        var creatures = CreaturesFor(site);
        var taken = new HashSet<Vector2i>(shape.Occupied) { entrance };
        if (exit is { } way)
            taken.Add(way);

        var slots = (encounters ?? CFEncounterPacing.Slots(site.Encounters, partySize, null)).ToList();

        // A site's own list: the hardest encounter goes in the deepest room, the last spot. Only that one may be severe
        // or extreme: one more in an ordinary room, by data or by chance, is lowered to moderate, so two rooms side by
        // side never make one fight past what the boss room holds. A paced list is in order and capped already.
        if (!slots.Any(s => s.Paced) && CFEncounterRules.Hardest(slots.Select(s => s.Threat).ToList()) is var hardest and >= 0)
        {
            var boss = slots[hardest];
            slots.RemoveAt(hardest);
            for (var i = 0; i < slots.Count; i++)
            {
                if (!CFEncounterRules.IsBossThreat(slots[i].Threat))
                    continue;

                Log.Warning($"Site {site.ID}: a {slots[i].Threat} encounter outside the deepest room is made moderate.");
                var moderate = CFEncounterRules.StandardRoom(slots[i].Threat);
                slots[i] = slots[i] with { Threat = moderate, Budget = CFEncounterRules.Budget(moderate, partySize) };
            }

            slots.Add(boss);
        }

        var hazards = HazardsFor(site, partyLevel);
        var count = slots.Count;
        // Encounters and the core stay in the site itself, out of anything dug off it.
        var mainOrder = order.Where(t => !shape.Annexed.Contains(t)).ToList();
        if (mainOrder.Count < count + 2)
            mainOrder = order;

        var (spots, deepest) = EncounterSpots(shape, walkable, mainOrder, rank, count);
        taken.Add(deepest);

        for (var i = 0; i < count; i++)
        {
            var spot = spots[i];
            var coordinates = _maps.GridTileToLocal(grid, grid.Comp, spot.Tile);
            var slot = slots[i];

            // A quiet room: no fight, a trap where the monsters would have stood, and the treasure all the same.
            if (slot.Quiet)
            {
                if (hazards.Count > 0)
                    SpawnAtPosition(_random.Pick(hazards), coordinates);
            }
            else
            {
                var stands = new List<Vector2i>();
                CFMuster.SetOut(muster, partyLevel, partySize, (_, size) =>
                {
                    var mobs = new List<EntityUid>();
                    if (TerminatingOrDeleted(grid))
                        return mobs;

                    var xp = size == partySize ? slot.Budget : slot.BudgetFor(size);
                    var plan = PlanEncounter(creatures, slot.Threat, xp, partyLevel, size);
                    taken.ExceptWith(stands);
                    stands = shape.Spread ? SpreadSpots(spot, walkable, taken, plan.Count) : new List<Vector2i>();
                    for (var m = 0; m < plan.Count; m++)
                    {
                        mobs.Add(SpawnPlanned(plan[m], m < stands.Count ? _maps.GridTileToLocal(grid, grid.Comp, stands[m]) : coordinates));
                    }

                    // No crate or trap lands on one of them.
                    taken.UnionWith(stands);
                    return mobs;
                });
            }

            SpawnTreasure(site, grid, area, walkable, taken, shape.KeepClear, spot, CFEncounterRules.TreasureCopper(partyLevel, slot.Threat), partyLevel);
        }

        // A boss's hoard: a severe encounter's treasure where it keeps it.
        if (shape.Hoard is { } hoard)
        {
            taken.Add(hoard);
            var spot = new EncounterSpot(hoard, null);
            SpawnTreasure(site, grid, area, walkable, taken, shape.KeepClear, spot, CFEncounterRules.TreasureCopper(partyLevel, CFThreat.Severe), partyLevel);
        }

        // Traps go where people walk through: corridors, when the site has rooms.
        var trapTiles = order.GetRange(order.Count / 4, order.Count - order.Count / 4)
            .Where(t => !taken.Contains(t))
            .ToList();
        var corridors = trapTiles.Where(t => !shape.Rooms.Any(r => r.Contains(t))).ToList();
        if (corridors.Count >= site.HazardCount)
            trapTiles = corridors;

        for (var i = 0; hazards.Count > 0 && trapTiles.Count > 0 && i < site.HazardCount; i++)
        {
            var tile = _random.PickAndTake(trapTiles);
            taken.Add(tile);
            SpawnAtPosition(_random.Pick(hazards), _maps.GridTileToLocal(grid, grid.Comp, tile));
        }

        return deepest;
    }

    /// <summary>The tiles of floor, at the least, between one monster of a spread encounter and the next.</summary>
    private const int SpreadApart = 3;

    /// <summary>
    /// Tiles for an encounter's monsters to stand on, spread about its room and none next to another. Fewer than
    /// <paramref name="count"/> when the room is too small; the rest stand on the encounter's own tile.
    /// </summary>
    private List<Vector2i> SpreadSpots(EncounterSpot spot, HashSet<Vector2i> walkable, HashSet<Vector2i> taken, int count)
    {
        var free = walkable
            .Where(t => !taken.Contains(t) && (spot.Room?.Contains(t) ?? DistanceSquared(t, spot.Tile) <= 16))
            .OrderBy(t => t.X)
            .ThenBy(t => t.Y)
            .ToList();
        _random.Shuffle(free);

        var picked = new List<Vector2i>();
        foreach (var tile in free)
        {
            if (picked.Count >= count)
                break;

            if (picked.All(other => DistanceSquared(tile, other) >= SpreadApart * SpreadApart))
                picked.Add(tile);
        }

        return picked;
    }

    /// <summary>Where each encounter waits, and the room it is in if the site has rooms.</summary>
    private readonly record struct EncounterSpot(Vector2i Tile, CFSiteRoom? Room);

    /// <summary>
    /// Picks a tile for each encounter and the deepest tile. With rooms enough, each encounter gets a room, spread along
    /// the walk with the last in the deepest room; the core takes that room's middle and the monsters stand beside it.
    /// </summary>
    private (List<EncounterSpot> Spots, Vector2i Deepest) EncounterSpots(
        CFSiteShape shape,
        HashSet<Vector2i> walkable,
        List<Vector2i> order,
        Dictionary<Vector2i, int> rank,
        int count)
    {
        var spots = new List<EncounterSpot>(count);
        var rooms = new List<(CFSiteRoom Room, Vector2i Middle)>();
        foreach (var room in shape.Rooms)
        {
            if (room.Encounter && NearestIn(room, walkable, shape.Occupied) is { } middle && rank.ContainsKey(middle))
                rooms.Add((room, middle));
        }

        if (count > 0 && rooms.Count >= count)
        {
            rooms.Sort((a, b) => rank[a.Middle].CompareTo(rank[b.Middle]));

            // A room the shaper named as the goal (the clearing a forest's trail leads to) is the deepest, whatever
            // the walk says: the core and the last encounter go there.
            if (shape.Goal is { } goal && rooms.FindIndex(r => r.Room.Contains(goal)) is var g and >= 0)
            {
                var named = rooms[g];
                rooms.RemoveAt(g);
                rooms.Add(named);
            }

            var (lastRoom, deepest) = rooms[^1];
            deepest = OffKeepClear(shape, walkable, deepest, lastRoom);
            for (var i = 0; i < count; i++)
            {
                var (room, middle) = rooms[rooms.Count * (i + 1) / count - 1];
                if (room == lastRoom)
                    middle = Beside(room, walkable, shape.Occupied, deepest) ?? middle;

                spots.Add(new EncounterSpot(middle, room));
            }

            return (spots, deepest);
        }

        // Spread along the walk, so the last one on the list is the deepest.
        for (var i = 0; i < count; i++)
        {
            spots.Add(new EncounterSpot(order[order.Count * (i + 1) / (count + 1)], null));
        }

        var last = shape.Goal is { } end && walkable.Contains(end) && rank.ContainsKey(end) ? end : order[^1];
        return (spots, OffKeepClear(shape, walkable, last, null));
    }

    /// <summary>
    /// <paramref name="tile"/>, or if the shaper keeps it clear (the ring round a stair) the nearest free walkable tile
    /// that it does not: inside <paramref name="room"/> when the room has one, else inside any room of the site, so the
    /// core stays indoors, and only then anywhere. The core goes there.
    /// </summary>
    private static Vector2i OffKeepClear(CFSiteShape shape, HashSet<Vector2i> walkable, Vector2i tile, CFSiteRoom? room)
    {
        if (!shape.KeepClear.Contains(tile))
            return tile;

        var free = walkable.Where(t => !shape.KeepClear.Contains(t) && !shape.Occupied.Contains(t)).ToHashSet();
        if (free.Count == 0)
            return tile;

        if (room != null)
        {
            var inRoom = free.Where(room.Contains).ToHashSet();
            if (inRoom.Count > 0)
                return Nearest(inRoom, tile);
        }

        var inAnyRoom = free.Where(t => shape.Rooms.Any(r => r.Contains(t))).ToHashSet();
        if (inAnyRoom.Count > 0)
            return Nearest(inAnyRoom, tile);

        return Nearest(free, tile);
    }

    /// <summary>The free walkable tile of a room nearest its middle.</summary>
    private static Vector2i? NearestIn(CFSiteRoom room, HashSet<Vector2i> walkable, HashSet<Vector2i> occupied)
    {
        Vector2i? best = null;
        var bestDistance = int.MaxValue;
        for (var x = room.Bounds.Left; x < room.Bounds.Right; x++)
        {
            for (var y = room.Bounds.Bottom; y < room.Bounds.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (!walkable.Contains(tile) || occupied.Contains(tile))
                    continue;

                var distance = DistanceSquared(tile, room.Centre);
                if (distance < bestDistance)
                {
                    best = tile;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    /// <summary>A free walkable tile of the room next to <paramref name="tile"/>.</summary>
    private static Vector2i? Beside(CFSiteRoom room, HashSet<Vector2i> walkable, HashSet<Vector2i> occupied, Vector2i tile)
    {
        foreach (var offset in Neighbours)
        {
            var next = tile + offset;
            if (room.Contains(next) && walkable.Contains(next) && !occupied.Contains(next))
                return next;
        }

        return null;
    }

    /// <summary>Every monster in the site's pools, each once, in a fixed order.</summary>
    public List<EntProtoId> CreaturesFor(CFAdventureSitePrototype site)
    {
        var creatures = new HashSet<EntProtoId>();
        foreach (var pool in site.Creatures)
        {
            creatures.UnionWith(Pool(pool));
        }

        var list = creatures.ToList();
        list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return list;
    }

    /// <summary>
    /// The monsters of one pool: those it lists, every monster with one of its traits, and those of the pools it
    /// includes, less the ones it excludes. A pool that includes itself, however far round, is only counted once.
    /// </summary>
    public HashSet<EntProtoId> Pool(ProtoId<CFCreaturePoolPrototype> id)
    {
        var result = new HashSet<EntProtoId>();
        AddPool(id, result, new HashSet<string>());
        return result;
    }

    private void AddPool(ProtoId<CFCreaturePoolPrototype> id, HashSet<EntProtoId> result, HashSet<string> visited)
    {
        if (!visited.Add(id.Id))
            return;

        var pool = _prototypes.Index(id);
        var mine = new HashSet<EntProtoId>(pool.Creatures);
        if (pool.Traits.Count > 0)
        {
            foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (IsMonster(proto, out var traits) && pool.Traits.Any(traits.Contains))
                    mine.Add(proto.ID);
            }
        }

        foreach (var included in pool.Includes)
        {
            AddPool(included, mine, visited);
        }

        mine.ExceptWith(pool.Exclude);
        result.UnionWith(mine);
    }

    /// <summary>
    /// A monster a pool can take by its traits: a creature that dies at zero Hit Points and has traits, and is not a
    /// test creature, a summoned one, a companion, a thrall or an eidolon.
    /// </summary>
    private bool IsMonster(EntityPrototype proto, out HashSet<ProtoId<CFTraitPrototype>> traits)
    {
        traits = new HashSet<ProtoId<CFTraitPrototype>>();
        if (proto.Abstract || proto.ID.Contains("Test", StringComparison.Ordinal))
            return false;

        if (!proto.TryComp(out CFCombatantComponent? combat, Factory) || !combat.DiesAtZeroHp
            || !proto.TryComp(out CFTraitComponent? trait, Factory))
        {
            return false;
        }

        if (proto.TryComp(out CFSummonedComponent? _, Factory)
            || proto.TryComp(out CFCompanionComponent? _, Factory)
            || proto.TryComp(out CFThrallComponent? _, Factory)
            || proto.TryComp(out CFEidolonBodyComponent? _, Factory))
        {
            return false;
        }

        traits = trait.Traits;
        return true;
    }

    public List<EntProtoId> HazardsFor(CFAdventureSitePrototype site, int partyLevel)
    {
        var fitting = new List<EntProtoId>();
        foreach (var id in site.Hazards)
        {
            if (_prototypes.Index(id).TryComp(out CFHazardComponent? hazard, Factory)
                && Math.Abs(hazard.Level - partyLevel) <= LevelRange)
            {
                fitting.Add(id);
            }
        }

        return fitting;
    }

    /// <summary>
    /// Spends the threat's XP budget (GM Core, by party size) on creatures from the pool. It never overspends.
    /// Creatures more than 4 levels below the party are worth nothing and are left out, as are those more than
    /// <see cref="CFEncounterRules.MaxRelative"/> above it: + 3 and + 4 only in a severe or extreme encounter.
    /// A party of <see cref="CFEncounterRules.SmallParty"/> or fewer whose pool holds nothing at or below its level
    /// gets the pool's creatures weak, one level lower, so the room is not left empty or filled with one brute.
    /// </summary>
    public List<CFPlannedCreature> PlanEncounter(IReadOnlyList<EntProtoId> pool, CFThreat threat, int partyLevel, int partySize)
    {
        return PlanEncounter(pool, threat, CFEncounterRules.Budget(threat, partySize), partyLevel, partySize);
    }

    /// <summary>
    /// As the threat's plan, with <paramref name="budget"/> XP to spend in place of the threat's own (a paced encounter's).
    /// The threat still says how strong one creature may be, and a party of level 2 or lower never gets one above + 2.
    /// </summary>
    public List<CFPlannedCreature> PlanEncounter(IReadOnlyList<EntProtoId> pool, CFThreat threat, int budget, int partyLevel,
        int partySize)
    {
        var levels = new List<(EntProtoId Id, int Level)>();
        foreach (var id in pool)
        {
            if (_prototypes.Index(id).TryComp(out CFCombatantComponent? combat, Factory))
                levels.Add((id, combat.Level));
        }

        var weak = partySize <= CFEncounterRules.SmallParty && !levels.Any(c => c.Level <= partyLevel
            && CFEncounterRules.TryCost(c.Level, partyLevel, false, out _));

        var maxRelative = CFEncounterRules.MaxRelative(threat, partyLevel);
        var candidates = new List<(EntProtoId Id, int Xp)>();
        foreach (var (id, level) in levels)
        {
            if (level - (weak ? 1 : 0) - partyLevel <= maxRelative
                && CFEncounterRules.TryCost(level, partyLevel, weak, out var xp))
            {
                candidates.Add((id, xp));
            }
        }

        var plan = new List<CFPlannedCreature>();
        while (true)
        {
            var affordable = candidates.FindAll(c => c.Xp <= budget);
            if (affordable.Count == 0)
                return plan;

            var (id, xp) = _random.Pick(affordable);
            plan.Add(new CFPlannedCreature(id, weak));
            budget -= xp;
        }
    }

    /// <summary>Spawns a planned creature, weak if the plan says so.</summary>
    public EntityUid SpawnPlanned(CFPlannedCreature creature, EntityCoordinates coordinates)
    {
        var mob = SpawnAtPosition(creature.Id, coordinates);
        if (creature.Weak)
            _adjustment.Adjust(mob, CFAdjustmentKind.Weak);

        return mob;
    }

    /// <summary>
    /// Splits an encounter's treasure: <see cref="CFAdventureSitePrototype.CoinPercent"/> lies as coins where the monsters
    /// stand, and the rest is in a crate nearby, as items from the site's loot and coins for what is left.
    /// </summary>
    private void SpawnTreasure(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> grid,
        HashSet<Vector2i> area,
        HashSet<Vector2i> walkable,
        HashSet<Vector2i> taken,
        HashSet<Vector2i> keepClear,
        EncounterSpot spot,
        int copper,
        int partyLevel)
    {
        var coins = CFCoins.Share(copper, site.CoinPercent);
        var here = _maps.GridTileToLocal(grid, grid.Comp, spot.Tile);
        SpawnCoins(coins, here);

        if (copper - coins <= 0)
            return;

        var tile = CrateTile(area, walkable, taken, keepClear, spot);
        taken.Add(tile);
        var crate = SpawnAtPosition(spot.Room?.LootCrate ?? site.LootCrate, _maps.GridTileToLocal(grid, grid.Comp, tile));
        FillCrate(crate, copper - coins, partyLevel, site);
    }

    /// <summary>
    /// A tile for the treasure crate: two to five steps from the encounter, inside its room if it has one,
    /// against a wall where possible, and on nothing else. Never on a tile the shaper keeps clear, such as the ring
    /// round a stair: failing all else, the nearest free tile anywhere.
    /// </summary>
    private static Vector2i CrateTile(
        HashSet<Vector2i> area,
        HashSet<Vector2i> walkable,
        HashSet<Vector2i> taken,
        HashSet<Vector2i> keepClear,
        EncounterSpot spot)
    {
        Vector2i? fallback = null;
        var distance = new Dictionary<Vector2i, int> { { spot.Tile, 0 } };
        var open = new Queue<Vector2i>();
        open.Enqueue(spot.Tile);
        while (open.TryDequeue(out var tile))
        {
            var steps = distance[tile];
            if (steps >= 2 && walkable.Contains(tile) && !taken.Contains(tile) && !keepClear.Contains(tile)
                && (spot.Room == null || spot.Room.Contains(tile)))
            {
                var againstWall = false;
                foreach (var offset in Neighbours)
                {
                    if (!walkable.Contains(tile + offset))
                    {
                        againstWall = true;
                        break;
                    }
                }

                if (againstWall)
                    return tile;

                fallback ??= tile;
            }

            if (steps >= 5)
                continue;

            for (var i = 0; i < 4; i++)
            {
                var next = tile + Neighbours[i];
                if (area.Contains(next) && distance.TryAdd(next, steps + 1))
                    open.Enqueue(next);
            }
        }

        if (fallback != null)
            return fallback.Value;

        if (!keepClear.Contains(spot.Tile))
            return spot.Tile;

        return Nearest(walkable.Where(t => !taken.Contains(t) && !keepClear.Contains(t)).ToHashSet(), spot.Tile);
    }

    /// <summary>
    /// Fills a treasure crate with the items of quests taken since the last crate (<see cref="CFQuestBoardSystem.TakeSeeds"/>),
    /// then <paramref name="copper"/> worth: up to <see cref="MaxCrateItems"/> items the party could use and the share can pay for, each an art object <see cref="CFAdventureSitePrototype.ArtPercent"/> of the
    /// time and otherwise from the loot, picked by their chance in the tables, then coins for the rest.
    /// </summary>
    public void FillCrate(EntityUid crate, int copper, int partyLevel, CFAdventureSitePrototype site)
    {
        var loot = Candidates(site.Loot, partyLevel);
        var art = Candidates(site.Art, partyLevel);

        var coordinates = Transform(crate).Coordinates;

        // What a taken fetch quest wants lies in the next crate found, so it can be brought back.
        foreach (var seed in _quests.TakeSeeds())
        {
            Stow(crate, SpawnAtPosition(seed, coordinates));
        }

        var left = copper;
        for (var i = 0; i < MaxCrateItems; i++)
        {
            var affordableLoot = loot.FindAll(c => c.Price <= left);
            var affordableArt = art.FindAll(c => c.Price <= left);
            var pool = affordableArt.Count > 0 && (affordableLoot.Count == 0 || _random.Prob(site.ArtPercent / 100f))
                ? affordableArt
                : affordableLoot;
            if (pool.Count == 0)
                break;

            var (id, price, _) = PickWeighted(pool);
            Stow(crate, SpawnAtPosition(id, coordinates));
            left -= price;
        }

        foreach (var coins in SpawnCoins(left, coordinates))
        {
            Stow(crate, coins);
        }
    }

    /// <summary>
    /// Puts a piece of furniture's finds in it: each rolls its chance, then picks an item the party could use that what is
    /// left of its worth can pay for. Something too big for it is left out.
    /// </summary>
    public void FillFurniture(Entity<CFTreasureComponent> furniture, int partyLevel)
    {
        var left = CFEncounterRules.TreasureCopper(partyLevel, furniture.Comp.Worth);
        var coordinates = Transform(furniture).Coordinates;
        foreach (var find in furniture.Comp.Finds)
        {
            if (!_random.Prob(find.Chance))
                continue;

            var pool = Candidates(find.Tables, partyLevel).FindAll(c => c.Price <= left);
            if (find.Within is { } within)
            {
                var near = pool.FindAll(c => LevelOf(c.Id) >= partyLevel - within);
                if (near.Count > 0)
                    pool = near;
            }

            if (pool.Count == 0)
                continue;

            var (id, price, _) = PickWeighted(pool);
            var item = SpawnAtPosition(id, coordinates);
            if (Stow(furniture, item))
                left -= price;
            else
                Del(item);
        }
    }

    /// <summary>Fills the furniture of a hand-made adventure's maps, where the mapper left it empty.</summary>
    public void FillMapped(HashSet<EntityUid> maps, int partyLevel)
    {
        var bare = new List<Entity<CFTreasureComponent>>();
        var query = AllEntityQuery<CFTreasureComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var treasure, out var xform))
        {
            if (xform.MapUid is { } map && maps.Contains(map)
                && !(TryComp(uid, out EntityStorageComponent? box) && box.Contents.ContainedEntities.Count > 0))
            {
                bare.Add((uid, treasure));
            }
        }

        foreach (var furniture in bare)
        {
            FillFurniture(furniture, partyLevel);
        }
    }

    private int LevelOf(EntProtoId id)
    {
        return _prototypes.Index(id).TryComp(out CFItemComponent? item, Factory) ? item.Level : 0;
    }

    /// <summary>
    /// Every item the loot tables can give, with its chance among them (nested tables and groups included).
    /// An item in more than one place adds its chances up.
    /// </summary>
    public Dictionary<EntProtoId, double> LootOf(IEnumerable<ProtoId<EntityTablePrototype>> tables)
    {
        var items = new Dictionary<EntProtoId, double>();
        foreach (var table in tables)
        {
            foreach (var (id, chance) in _entityTables.ListSpawns(_prototypes.Index(table)))
            {
                items[id] = items.GetValueOrDefault(id) + chance;
            }
        }

        return items;
    }

    /// <summary>The items of the tables with a price, at most one level above the party, with their chance.</summary>
    private List<(EntProtoId Id, int Price, double Weight)> Candidates(IEnumerable<ProtoId<EntityTablePrototype>> tables, int partyLevel)
    {
        var candidates = new List<(EntProtoId Id, int Price, double Weight)>();
        foreach (var (id, weight) in LootOf(tables))
        {
            var proto = _prototypes.Index(id);
            var price = CFCoins.EntityPrice(proto);
            var level = LevelOf(id);
            if (price > 0 && weight > 0 && level <= partyLevel + 1)
                candidates.Add((id, price, weight));
        }

        candidates.Sort((a, b) => string.CompareOrdinal(a.Id.Id, b.Id.Id));
        return candidates;
    }

    private (EntProtoId Id, int Price, double Weight) PickWeighted(List<(EntProtoId Id, int Price, double Weight)> pool)
    {
        var total = 0.0;
        foreach (var entry in pool)
        {
            total += entry.Weight;
        }

        var roll = _random.NextDouble() * total;
        foreach (var entry in pool)
        {
            roll -= entry.Weight;
            if (roll <= 0)
                return entry;
        }

        return pool[^1];
    }

    /// <summary>Puts an item in a crate's storage or a chest. If it does not fit it stays on the floor beside it, and this is false.</summary>
    private bool Stow(EntityUid crate, EntityUid item)
    {
        if (TryComp(crate, out StorageComponent? storage)
            && _storage.Insert(crate, item, out _, storageComp: storage, playSound: false))
        {
            return true;
        }

        return TryComp(crate, out EntityStorageComponent? box) && _entityStorage.Insert(item, crate, box);
    }

    /// <summary>Spawns the fewest coins that make <paramref name="copper"/>.</summary>
    private List<EntityUid> SpawnCoins(int copper, EntityCoordinates coordinates)
    {
        var spawned = new List<EntityUid>();
        foreach (var (stack, count) in CFCoins.Breakdown(copper))
        {
            spawned.AddRange(_stacks.SpawnMultipleAtPosition(stack, count, coordinates));
        }

        return spawned;
    }
}

/// <summary>Where a generated site came out: its entrance, its deepest tile, and the tiles it covers, wall included.</summary>
public readonly record struct CFSiteLayout(Vector2i Entrance, Vector2i Deepest, Box2i Bounds)
{
    /// <summary>A stage of a mega dungeon's way out on its far side, toward the next stage.</summary>
    public Vector2i? Exit { get; init; }

    /// <summary>
    /// For a site in several parts, such as a mega dungeon, the box of each part and of each way between them, to keep
    /// clear of a planet's plants. Left null, it is <see cref="Bounds"/>.
    /// </summary>
    public List<Box2i>? Areas { get; init; }

    /// <summary>
    /// For a forest, every tile it laid or set anything on, and its clearings: what a world's own hills and trees must
    /// keep off when they grow through it in place of its trees. Null for any other site.
    /// </summary>
    public HashSet<Vector2i>? Clear { get; init; }

    /// <summary>
    /// For a site in several parts, the boxes that strew their own decals, so a planet leaves its own off them.
    /// Left null, the site's own rule decides.
    /// </summary>
    public List<Box2i>? Decorated { get; init; }

    /// <summary>
    /// The levels other than the ground a raised village built, by depth (1 is the first storey up, -1 its basements),
    /// each a sky map holding one grid at the origin. Null when nothing was raised. The caller links them as z-levels, or deletes them.
    /// </summary>
    public Dictionary<int, EntityUid>? LevelMaps { get; init; }

    /// <summary>
    /// The ground tiles left open as holes down to a basement. A planet keeps its biome from growing them back.
    /// </summary>
    public HashSet<Vector2i>? Holes { get; init; }

    /// <summary>The street mouths of the site's shape (<see cref="CFSiteShape.Gates"/>), null for a site with none.</summary>
    public List<(Vector2i Tile, Vector2i Out)>? Gates { get; init; }

    /// <summary>
    /// When the entrance is the mouth of a street (<see cref="CFSiteShape.Gates"/>), the way out of the site there:
    /// a road from outside comes in along it, so it meets the street end to end. Null otherwise.
    /// </summary>
    public Vector2i? ArriveFrom { get; init; }

    /// <summary>
    /// With <see cref="ArriveFrom"/>, the site's own floor (its streets and buildings), which a road from outside keeps
    /// off, so it stops where it meets them.
    /// </summary>
    public HashSet<Vector2i>? Floor { get; init; }

    /// <summary>
    /// Where a party coming down a stair from the floor above must land (<see cref="CFSiteShape.Arrivals"/>), such as a
    /// lair's landing before its rest room. Null for a site that can be come into anywhere.
    /// </summary>
    public HashSet<Vector2i>? Arrivals { get; init; }

    /// <summary>More chambers a stair from the floor above may come down into (<see cref="CFSiteShape.MoreArrivals"/>). Null for a site with none.</summary>
    public List<HashSet<Vector2i>>? MoreArrivals { get; init; }

    /// <summary>The chambers of a tunnel cave that hold a fight. Null for any other site.</summary>
    public List<Box2i>? Fights { get; init; }

    /// <summary>For a mega dungeon, its last stage on the ground, which its depths lie under. Null for any other site.</summary>
    public CFStageEnd? End { get; init; }

    /// <summary>Where a boss keeps its treasure (<see cref="CFSiteShape.Hoard"/>), such as a lair's. Null for a site with none.</summary>
    public Vector2i? Hoard { get; init; }
}

/// <summary>
/// The last stage of a mega dungeon on the ground, which its depths lie under: its middle, its entrance from the stage
/// before, the goal its trail leads to (<see cref="CFSiteLayout.Deepest"/> of the stage), its box, and the free floor a
/// creature can walk to in it, where a way down may stand.
/// </summary>
public sealed record CFStageEnd(Vector2i Middle, Vector2i Entrance, Vector2i Goal, Box2i Bounds, HashSet<Vector2i> Walkable)
{
    /// <summary>A forest's trail (<see cref="CFSiteShape.Trail"/>).</summary>
    public HashSet<Vector2i> Trail { get; init; } = new();

    /// <summary>What the stage's shape set out: its trees, rocks and bushes, and what it keeps clear.</summary>
    public HashSet<Vector2i> Placed { get; init; } = new();

    /// <summary>
    /// Where something stands that was put there after the shape: encounters, treasure, traps. Nothing built over the
    /// stage may clear these.
    /// </summary>
    public HashSet<Vector2i> Populated { get; init; } = new();
}

/// <summary>One creature of an encounter's plan, and whether it comes with the weak adjustment.</summary>
public readonly record struct CFPlannedCreature(EntProtoId Id, bool Weak);
