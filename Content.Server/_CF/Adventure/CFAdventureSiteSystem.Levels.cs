using System.Linq;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Adventure;

/// <summary>
/// The upper storeys of a raised village: one sky map per level above the ground, each holding one anchored grid at
/// the origin, so its tiles line up with the ground grid's. Upstairs encounters wait in their rooms.
/// </summary>
public sealed partial class CFAdventureSiteSystem
{
    [Dependency] private CFAnchoredGridSystem _anchored = default!;

    /// <summary>
    /// The upper rooms an encounter can wait in, level by level from the lowest, each with the free floor tile nearest
    /// its middle. Only floor that is walkable, has a tile and has nothing standing on it counts, so nobody stands
    /// over a hole.
    /// </summary>
    private static List<(int Depth, CFSiteRoom Room, Vector2i Spot)> LevelEncounterRooms(CFSiteShape shape)
    {
        var rooms = new List<(int Depth, CFSiteRoom Room, Vector2i Spot)>();
        foreach (var depth in shape.Levels.Keys.OrderBy(d => d))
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

    /// <summary>The floor of an upper level a creature or a crate can be set on.</summary>
    private static HashSet<Vector2i> UpperFree(CFSiteShape up)
    {
        return up.Walkable.Where(t => up.Tiles.ContainsKey(t) && !up.Occupied.Contains(t)).ToHashSet();
    }

    /// <summary>
    /// Builds every level of <paramref name="shape"/>'s upper storeys, lowest first: a sky map with the ground map's
    /// light, holding one anchored grid with inherent gravity, laid from its shape. The <paramref name="upstairs"/>
    /// encounters are spread over the upper rooms that can take one, with their treasure. Returns the maps by depth.
    /// </summary>
    private Dictionary<int, EntityUid> BuildLevels(
        CFAdventureSitePrototype site,
        Entity<MapGridComponent> ground,
        CFSiteShape shape,
        List<CFThreat> upstairs,
        int partyLevel,
        int partySize)
    {
        var made = new Dictionary<int, EntityUid>();
        var grids = new Dictionary<int, Entity<MapGridComponent>>();
        TryComp(Transform(ground).MapUid, out MapLightComponent? groundLight);
        var groundMap = Transform(ground).MapUid;
        TryComp(groundMap, out LightCycleComponent? groundCycle);
        TryComp(groundMap, out SunShadowCycleComponent? groundShadow);

        foreach (var depth in shape.Levels.Keys.OrderBy(d => d))
        {
            var map = _maps.CreateMap(out var mapId);
            made[depth] = map;
            _outdoors.ApplySkyWorld(map);
            if (groundLight != null)
            {
                var light = EnsureComp<MapLightComponent>(map);
                light.AmbientLightColor = groundLight.AmbientLightColor;
                Dirty(map, light);
            }

            // The day is applied from these, so a level without them keeps its colour while the street goes dark.
            if (groundCycle != null)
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

            if (groundShadow != null)
            {
                var shadow = EnsureComp<SunShadowCycleComponent>(map);
                shadow.Duration = groundShadow.Duration;
                shadow.Offset = groundShadow.Offset;
                shadow.Directions = new List<SunShadowCycleDirection>(groundShadow.Directions);
                Dirty(map, shadow);
            }

            var grid = _maps.CreateGridEntity(mapId);

            // Inherent, or stock turns it off as the grid starts, having found no gravity generator on it.
            var gravity = EnsureComp<GravityComponent>(grid);
            gravity.Inherent = true;
            gravity.Enabled = true;
            Dirty(grid, gravity);

            // A storey is part of the world, not a ship: an airship that rams it stops against it.
            _anchored.Anchor(grid);

            // A roof of its own, empty, so stock does not keep daylight off the whole grid.
            EnsureComp<RoofComponent>(grid);
            RemComp<ImplicitRoofComponent>(grid);

            Lay(grid, shape.Levels[depth]);
            grids[depth] = grid;
        }

        var rooms = LevelEncounterRooms(shape);
        if (upstairs.Count == 0 || rooms.Count == 0)
            return made;

        var creatures = CreaturesFor(site);
        var taken = new Dictionary<int, HashSet<Vector2i>>();
        for (var i = 0; i < upstairs.Count; i++)
        {
            // Spread along the rooms, so with fewer encounters than rooms the higher ones get some too.
            var (depth, room, spot) = rooms[rooms.Count * (i + 1) / upstairs.Count - 1];
            var up = shape.Levels[depth];
            var grid = grids[depth];
            if (!taken.TryGetValue(depth, out var used))
                taken[depth] = used = new HashSet<Vector2i>(up.Occupied);

            used.Add(spot);
            var coordinates = _maps.GridTileToLocal(grid, grid.Comp, spot);
            var threat = upstairs[i];
            foreach (var creature in PlanEncounter(creatures, threat, partyLevel, partySize))
            {
                SpawnAtPosition(creature, coordinates);
            }

            var free = UpperFree(up);
            var area = new HashSet<Vector2i>(up.Walkable);
            area.UnionWith(up.Crossable);
            SpawnTreasure(site, grid, area, free, used, up.KeepClear, new EncounterSpot(spot, room),
                CFEncounterRules.TreasureCopper(partyLevel, threat), partyLevel);
        }

        return made;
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
