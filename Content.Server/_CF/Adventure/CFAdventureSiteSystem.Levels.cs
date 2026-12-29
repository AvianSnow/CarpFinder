using System.Linq;
using Content.Server.Parallax;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Adventure;

/// <summary>
/// The levels of a raised village other than the ground: one sky map per level, each holding one anchored grid at the
/// origin, so its tiles line up with the ground grid's. Its storeys are above the ground, its basements below, roofed
/// over and dark, dug out of unbreakable earth. Upstairs and basement encounters wait in their rooms.
/// </summary>
public sealed partial class CFAdventureSiteSystem
{
    [Dependency] private CFAnchoredGridSystem _anchored = default!;
    [Dependency] private Content.Server.CF.WorldSending.CFWorldSendingSystem _sending = default!;
    [Dependency] private BiomeSystem _biomes = default!;

    /// <summary>The ground of a basement level: dirt floor under unbreakable earth, on every tile not dug out.</summary>
    public static readonly ProtoId<BiomeTemplatePrototype> BasementEarth = "CFBasementEarthFill";

    /// <summary>
    /// The upper rooms an encounter can wait in, level by level from the lowest, each with the free floor tile nearest
    /// its middle. Only floor that is walkable, has a tile and has nothing standing on it counts, so nobody stands
    /// over a hole.
    /// </summary>
    private static List<(int Depth, CFSiteRoom Room, Vector2i Spot)> LevelEncounterRooms(CFSiteShape shape)
    {
        var rooms = new List<(int Depth, CFSiteRoom Room, Vector2i Spot)>();
        foreach (var depth in shape.Levels.Keys.Where(d => d > 0).OrderBy(d => d))
        {
            var up = shape.Levels[depth];
            var free = UpperFree(up);
            foreach (var room in up.Rooms)
            {
                if (room.Encounter && NearestIn(room, free, up.Occupied) is { } spot)
                    rooms.Add((depth, room, spot));
            }
        }

        return rooms;
    }

    /// <summary>
    /// The basement rooms an encounter can wait in, in the order the shaper listed them (a tavern's cellar and a
    /// temple's crypt first), each with the free floor tile nearest its middle that is in no stair's ring.
    /// </summary>
    private static List<(CFSiteRoom Room, Vector2i Spot)> BasementEncounterRooms(CFSiteShape shape)
    {
        var rooms = new List<(CFSiteRoom Room, Vector2i Spot)>();
        if (!shape.Levels.TryGetValue(BasementDepth, out var under))
            return rooms;

        var free = UpperFree(under);
        free.ExceptWith(under.KeepClear);
        foreach (var room in under.Rooms)
        {
            if (room.Encounter && NearestIn(room, free, under.Occupied) is { } spot)
                rooms.Add((room, spot));
        }

        return rooms;
    }

    /// <summary>The level a village's basements are on.</summary>
    private const int BasementDepth = -1;

    /// <summary>The floor of an upper level a creature or a crate can be set on.</summary>
    private static HashSet<Vector2i> UpperFree(CFSiteShape up)
    {
        return up.Walkable.Where(t => up.Tiles.ContainsKey(t) && !up.Occupied.Contains(t)).ToHashSet();
    }

    /// <summary>
    /// Builds every level of <paramref name="shape"/> other than the ground, lowest first: a sky map holding one
    /// anchored grid with inherent gravity, laid from its shape. A storey has the ground map's light and day; a basement
    /// is roofed all over, so no daylight reaches it. The <paramref name="upstairs"/> encounters are spread over the
    /// upper rooms that can take one, and the <paramref name="below"/> encounters go one to a basement room, made from
    /// that room's own creatures, each with its treasure. Returns the maps it made, by depth. With
    /// <paramref name="levelMaps"/>, a world's own levels by depth from the site's ground, a level is a grid on the given
    /// map instead, which is left as it is: it already has its air, light and, underground, its earth.
    /// </summary>
    private Dictionary<int, EntityUid> BuildLevels(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> ground,
        CFSiteShape shape,
        List<CFEncounterSlot> upstairs,
        List<CFEncounterSlot> below,
        int partyLevel,
        int partySize,
        IReadOnlyDictionary<int, EntityUid>? levelMaps = null,
        CFMuster? muster = null)
    {
        var made = new Dictionary<int, EntityUid>();
        var grids = new Dictionary<int, Entity<MapGridComponent>>();
        TryComp(Transform(ground).MapUid, out MapLightComponent? groundLight);
        var groundMap = Transform(ground).MapUid;
        TryComp(groundMap, out LightCycleComponent? groundCycle);
        TryComp(groundMap, out SunShadowCycleComponent? groundShadow);

        foreach (var depth in shape.Levels.Keys.OrderBy(d => d))
        {
            var underground = depth < 0;
            if (levelMaps != null && levelMaps.TryGetValue(depth, out var given) && !TerminatingOrDeleted(given))
            {
                var onGiven = _maps.CreateGridEntity(Comp<MapComponent>(given).MapId);
                SetUpLevelGrid(onGiven);
                Lay(onGiven, shape.Levels[depth], partyLevel);
                grids[depth] = onGiven;
                if (underground)
                {
                    Roof(onGiven, shape.Levels[depth]);
                    DigOut(given, onGiven, shape.Levels[depth]);
                }

                continue;
            }

            if (levelMaps != null)
                Log.Warning($"Site {site.ID} has a level at depth {depth} and the world has none there, so it gets a map of its own.");

            var map = _maps.CreateMap(out var mapId);
            _sending.HideWith(groundMap, map);
            made[depth] = map;
            _outdoors.ApplySkyWorld(map);

            // Under the ground there is earth, not sky: the map itself is the earth's grid, set up before the level's
            // own grid exists, so the biome finds nothing on it to reserve.
            if (underground)
                FillWithEarth(map);
            if (groundLight != null && !underground)
            {
                var light = EnsureComp<MapLightComponent>(map);
                light.AmbientLightColor = groundLight.AmbientLightColor;
                Dirty(map, light);
            }

            // The day is applied from these, so a level without them keeps its colour while the street goes dark.
            if (groundCycle != null && !underground)
            {
                var cycle = EnsureComp<LightCycleComponent>(map);
                cycle.OriginalColor = groundCycle.OriginalColor;
                cycle.Duration = groundCycle.Duration;
                cycle.Offset = groundCycle.Offset;
                cycle.Enabled = groundCycle.Enabled;
                cycle.InitialOffset = false;
                cycle.MinLightLevel = groundCycle.MinLightLevel;
                cycle.MaxLightLevel = groundCycle.MaxLightLevel;
                cycle.ClipLight = groundCycle.ClipLight;
                cycle.ClipLevel = groundCycle.ClipLevel;
                cycle.MinLevel = groundCycle.MinLevel;
                cycle.MaxLevel = groundCycle.MaxLevel;
                Dirty(map, cycle);
            }

            if (groundShadow != null && !underground)
            {
                var shadow = EnsureComp<SunShadowCycleComponent>(map);
                shadow.Duration = groundShadow.Duration;
                shadow.Offset = groundShadow.Offset;
                shadow.Directions = new List<SunShadowCycleDirection>(groundShadow.Directions);
                Dirty(map, shadow);
            }

            var grid = _maps.CreateGridEntity(mapId);
            SetUpLevelGrid(grid);

            Lay(grid, shape.Levels[depth], partyLevel);
            grids[depth] = grid;

            // Under the ground it is dark: every tile and the wall round it roofed, so the sky's light stays out.
            // The earth never grows where the level is dug.
            if (underground)
            {
                Roof(grid, shape.Levels[depth]);
                DigOut(map, grid, shape.Levels[depth]);
            }
        }

        var creatures = CreaturesFor(site);
        var taken = new Dictionary<int, HashSet<Vector2i>>();
        var cellars = BasementEncounterRooms(shape);
        for (var i = 0; i < below.Count && i < cellars.Count; i++)
        {
            var (room, spot) = cellars[i];
            SpawnEncounter(site, shape.Levels[BasementDepth], grids[BasementDepth], BasementDepth, room, spot, below[i],
                RoomCreatures(room) ?? creatures, taken, partyLevel, partySize, fallback: creatures, muster: muster);
        }

        var rooms = LevelEncounterRooms(shape);
        if (upstairs.Count == 0 || rooms.Count == 0)
            return made;

        for (var i = 0; i < upstairs.Count; i++)
        {
            // Spread along the rooms, so with fewer encounters than rooms the higher ones get some too.
            var (depth, room, spot) = rooms[rooms.Count * (i + 1) / upstairs.Count - 1];
            SpawnEncounter(site, shape.Levels[depth], grids[depth], depth, room, spot, upstairs[i], creatures, taken,
                partyLevel, partySize, muster: muster);
        }

        return made;
    }

    /// <summary>
    /// Makes a basement level's map the grid of its earth: a biome of dirt floor under an unbreakable earth wall on every
    /// tile (<see cref="BasementEarth"/>), spawned only near players on the level, as a planet's ground is. No void.
    /// The biome is on the map, not the level's grid, since stock only loads a biome's chunks round players whose map
    /// has it, and only on a biome that is itself a grid.
    /// </summary>
    internal void FillWithEarth(EntityUid map)
    {
        RemComp<CFVoidComponent>(map);
        EnsureComp<MapGridComponent>(map);
        var biome = Factory.GetComponent<BiomeComponent>();
        _biomes.SetSeed(map, biome, 0, false);
        _biomes.SetTemplate(map, biome, _prototypes.Index(BasementEarth), false);
        AddComp(map, biome, true);
        Dirty(map, biome);

        var gravity = EnsureComp<GravityComponent>(map);
        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(map, gravity);
    }

    /// <summary>
    /// A level's grid stands still like any level: inherent gravity, or stock turns it off having found no generator on
    /// it; anchored, so an airship that rams it stops against it; and a roof of its own, empty, so stock does not keep
    /// daylight off the whole grid.
    /// </summary>
    private void SetUpLevelGrid(Entity<MapGridComponent> grid)
    {
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(grid, gravity);
        _anchored.Anchor(grid);
        EnsureComp<RoofComponent>(grid);
        RemComp<ImplicitRoofComponent>(grid);
    }

    /// <summary>
    /// Reserves in the earth every tile <paramref name="level"/> uses, so the biome never grows into a cellar, a crypt,
    /// a tunnel, a wall, a stair's ring or a hole, and leaves each empty on the earth's grid: the level's own grid
    /// holds them. Reserving fills an empty tile with the biome's floor, so each is emptied again, as a planet's holes are.
    /// </summary>
    internal void DigOut(EntityUid map, Entity<MapGridComponent> grid, CFSiteShape? level = null)
    {
        if (!TryComp(map, out MapGridComponent? earth))
            return;

        var dug = new HashSet<Vector2i>();
        if (level != null)
        {
            dug.UnionWith(level.Tiles.Keys);
            dug.UnionWith(level.Floor);
            dug.UnionWith(level.Walkable);
            dug.UnionWith(level.Crossable);
            dug.UnionWith(level.Holes);
            dug.UnionWith(level.KeepClear);
            foreach (var placement in level.Entities)
            {
                dug.Add(placement.Tile);
            }
        }

        // Everything the level's grid was laid with, in world tiles: the grid is at the origin, but go by the world.
        var world = new HashSet<Vector2i>();
        foreach (var tile in dug)
        {
            world.Add(_maps.TileIndicesFor(map, earth, _maps.GridTileToLocal(grid, grid.Comp, tile)));
        }

        var tiles = _maps.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tileRef))
        {
            world.Add(_maps.TileIndicesFor(map, earth, _maps.GridTileToLocal(grid, grid.Comp, tileRef.Value.GridIndices)));
        }

        var scratch = new List<(Vector2i, Tile)>();
        foreach (var tile in world)
        {
            scratch.Clear();
            _biomes.ReserveTiles(map, new Box2(tile.X + 0.25f, tile.Y + 0.25f, tile.X + 0.75f, tile.Y + 0.75f), scratch,
                mapGrid: earth);
        }

        _maps.SetTiles(map, earth, world.Select(tile => (tile, Tile.Empty)).ToList());
    }

    /// <summary>One encounter on a level other than the ground, made from <paramref name="pool"/>, with its treasure.</summary>
    private void SpawnEncounter(
        CFAdventureSitePrototype site,
        CFSiteShape level,
        Entity<MapGridComponent> grid,
        int depth,
        CFSiteRoom room,
        Vector2i spot,
        CFEncounterSlot slot,
        IReadOnlyList<EntProtoId> pool,
        Dictionary<int, HashSet<Vector2i>> taken,
        int partyLevel,
        int partySize,
        IReadOnlyList<EntProtoId>? fallback = null,
        CFMuster? muster = null)
    {
        // A room's own pool may hold nothing near the party's level (rats for a party of level 5): the encounter was
        // moved there, never added, so it is then made from the site's pool rather than lost.
        // A cellar or an upper room is never the boss room: what holds more than a moderate fight is brought down to one.
        var threat = CFEncounterRules.StandardRoom(slot.Threat);
        List<CFPlannedCreature> Plan(int size)
        {
            var xp = size == partySize ? slot.Budget : slot.BudgetFor(size);
            if (threat != slot.Threat)
                xp = Math.Min(xp, CFEncounterRules.Budget(threat, size));

            var fight = PlanEncounter(pool, threat, xp, partyLevel, size);
            if (fight.Count == 0 && fallback != null && !ReferenceEquals(fallback, pool))
                fight = PlanEncounter(fallback, threat, xp, partyLevel, size);

            return fight;
        }

        // A quiet room has its treasure and no fight.
        var plan = slot.Quiet ? new List<CFPlannedCreature>() : Plan(partySize);

        // No monster, no treasure: a crate guarded by nothing is not this encounter's, unless the room is quiet.
        if (plan.Count == 0 && !slot.Quiet)
        {
            Log.Warning($"Site {site.ID}: no creature fits a {threat} encounter for a party of level {partyLevel} on level {depth}; it is left out.");
            return;
        }

        if (!taken.TryGetValue(depth, out var used))
            taken[depth] = used = new HashSet<Vector2i>(level.Occupied);

        used.Add(spot);
        var coordinates = _maps.GridTileToLocal(grid, grid.Comp, spot);

        if (!slot.Quiet)
        {
            CFMuster.SetOut(muster, partyLevel, partySize, (_, size) =>
            {
                var mobs = new List<EntityUid>();
                if (TerminatingOrDeleted(grid))
                    return mobs;

                // The plan the treasure was judged by stands for the crew it was made for.
                foreach (var creature in size == partySize ? plan : Plan(size))
                {
                    mobs.Add(SpawnPlanned(creature, coordinates));
                }

                return mobs;
            });
        }

        var free = UpperFree(level);
        var area = new HashSet<Vector2i>(level.Walkable);
        area.UnionWith(level.Crossable);
        SpawnTreasure(site, grid, area, free, used, level.KeepClear, new EncounterSpot(spot, room),
            CFEncounterRules.TreasureCopper(partyLevel, threat), partyLevel);
    }

    /// <summary>The creatures a room's kind names for its encounters, each once in a fixed order, or null for the site's.</summary>
    private List<EntProtoId>? RoomCreatures(CFSiteRoom room)
    {
        if (room.Kind is not { } kindId
            || !_prototypes.TryIndex<CFSiteRoomPrototype>(kindId, out var kind)
            || kind.Creatures is not { } poolId)
        {
            return null;
        }

        var list = Pool(poolId).ToList();
        list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return list;
    }

    /// <summary>Deletes the upper levels a site built, as a site that failed after making them must.</summary>
    public void DeleteLevels(Dictionary<int, EntityUid>? maps)
    {
        if (maps == null)
            return;

        foreach (var map in maps.Values)
        {
            if (!TerminatingOrDeleted(map))
                QueueDel(map);
        }
    }
}
