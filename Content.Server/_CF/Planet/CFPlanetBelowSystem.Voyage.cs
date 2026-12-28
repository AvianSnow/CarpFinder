using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Planet;

/// <summary>
/// An adventure on the airship navigator built as a small planet below: open sky at the top where the airship arrives,
/// the ground as many levels down as its world has layers with its hills and trees, earth under it, and the adventure's
/// one site, built before any region so its ground and the road to it are kept. The whole world is at the adventure's
/// level. Its regions are built round the party as on the castle's planet, and it is thrown away with the voyage.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    /// <summary>The depth of a voyage's ground under the open sky the airship arrives in: the sky, then its layers.</summary>
    public static int VoyageSurfaceDepthOf(CFVoyageWorld world) => -(world.Above + 1);

    /// <summary>The side of the square round a voyage's site laid with ground before the site is built.</summary>
    private const int VoyageSiteGround = 96;

    /// <summary>Half the width of the road from the landing to the site, not counting its middle.</summary>
    private const int VoyageRoadHalfWidth = 1;

    /// <summary>Tiles either side of the road that the hills and trees keep off too.</summary>
    private const int VoyageRoadVerge = 2;

    private static readonly ProtoId<Content.Shared.Maps.ContentTileDefinition> VoyageRoad = "CFFloorCobblestone";

    /// <summary>
    /// Builds <paramref name="adventure"/>'s world on new maps, the top one the airship's destination. Returns null, with
    /// every map deleted, when its site came out too small.
    /// </summary>
    public async Task<CFPlanet?> BuildVoyage(CFAdventurePrototype adventure, CFPlanetSitePrototype planet, int partySize, int seed, bool queue = true,
        bool paced = false, CFMuster? muster = null)
    {
        var world = adventure.World ?? new CFVoyageWorld();
        var top = _maps.CreateMap(out _);
        _meta.SetEntityName(top, Loc.GetString(planet.Name));
        _outdoors.ApplySkyWorld(top);

        var comp = new CFPlanetBelowComponent
        {
            Surface = planet.Biome,
            Light = planet.Light,
            SurfaceDepth = VoyageSurfaceDepthOf(world),
            Above = world.Above,
            DescentFloors = world.Below,
            FixedLevel = adventure.Level,
            LongDrop = false,
            QueueOnBegin = false,
            Muster = muster,
            Unloads = false,
            SiteChance = 0f,
            Terrain = world.Terrain ?? planet.Terrain,
            HillEdge = planet.HillEdge,
            HillStone = planet.HillStone,
            Trunks = new List<EntProtoId>(planet.Trunks),
            Leaves = planet.Leaves,
            AutumnLeaves = planet.AutumnLeaves,
        };
        AddComp(top, comp, true);
        var ent = new Entity<CFPlanetBelowComponent>(top, comp);
        try
        {
            Begin(ent, top, Vector2.Zero, seed);
            // In the tick its maps are made: only the players who go there are sent them.
            _sending.Hide(top, comp.Network is { } net ? Comp<CFZMapNetworkComponent>(net).ZLevelByEntity.Keys : [], comp.Network);
            return await FillVoyage(ent, adventure, planet, world, partySize, seed, queue, paced);
        }
        catch
        {
            // Half a world that nobody will ever go to, on up to eleven maps.
            DeleteVoyage(comp, top);
            throw;
        }
    }

    /// <summary>Builds the site, its road and its goal in a voyage's world whose levels are made.</summary>
    private async Task<CFPlanet?> FillVoyage(Entity<CFPlanetBelowComponent> ent, CFAdventurePrototype adventure,
        CFPlanetSitePrototype planet, CFVoyageWorld world, int partySize, int seed, bool queue, bool paced)
    {
        var (top, comp) = ent;
        if (comp.SurfaceMap is not { } surfaceMap || !TryComp(surfaceMap, out MapGridComponent? surfaceGrid))
        {
            DeleteVoyage(comp, top);
            return null;
        }

        var surface = new Entity<MapGridComponent>(surfaceMap, surfaceGrid);
        IEnumerable<Box2i> areas;
        var random = new System.Random(seed);
        var angle = random.NextDouble() * Math.Tau;
        var middle = (new Vector2((float) Math.Cos(angle), (float) Math.Sin(angle)) * planet.SiteDistance).Floored();

        // The site is built on ground, so nothing it leaves open is a hole into the earth.
        var half = VoyageSiteGround / 2;
        var site = _prototypes.Index(adventure.Site ?? planet.Site);
        // A mega dungeon's ground stages lie in a line; lay ground over all of them, not a square round the first.
        var ground = site.Generator is CFMegaGenerator mega
            ? mega.Footprint(middle, CFAdventureSiteSystem.Cardinal(middle))
            : new Box2i(middle - new Vector2i(half, half), middle + new Vector2i(half, half));
        foreach (var (index, _) in LayTiles(comp, surface, ground))
        {
            comp.Unsown.Add(index);
        }

        var region = CFPlanetRules.RegionOf(middle - comp.Centre, comp.RegionSize);
        Vector2i entrance;
        EntityCoordinates deepest;
        IReadOnlySet<Vector2i>? keepOff;
        if (world.Floors > 0)
        {
            var hall = world.Halls.Count > 0 ? world.Halls[random.Next(world.Halls.Count)] : CFDescentHall.Mausoleum;
            if (await BuildDescent(ent, region, adventure.Level, seed, site, middle, hall, world.Floors, Vector2i.Zero,
                    partySize, paced) is not { } descent ||
                TerminatingOrDeleted(top))
            {
                DeleteVoyage(comp, top);
                return null;
            }

            comp.Keep.Add(Grown(descent.Hall.Bounds, SiteMargin));
            keepOff = new HashSet<Vector2i>(descent.Hall.Floor.Concat(descent.Hall.Walls)) { descent.Hall.Door };
            // The road comes to the building's door, from outside.
            entrance = descent.Hall.Door + descent.Entry.Climb;
            var deepestGrid = Comp<MapGridComponent>(descent.DeepestGrid);
            deepest = _maps.GridTileToLocal(descent.DeepestGrid, deepestGrid, descent.Deepest);
            areas = new List<Box2i> { descent.Hall.Bounds };
        }
        else
        {
            var layout = await _sites.GenerateOn(site, surface, middle, Vector2i.Zero, adventure.Level, partySize, seed,
                upperLevels: true, levelMaps: WorldLevels(comp, EntityManager),
                budget: new CFLevelBudget(world.Above, world.Below),
                pacing: paced ? new CFDungeonPacing(CFDungeonKind.Standard, 0, 1, comp.Muster) : null);
            if (layout is not { } built || TerminatingOrDeleted(top))
            {
                DeleteVoyage(comp, top);
                return null;
            }

            // The site's own openings, over a cellar's stair: the ground laid round it must leave them open.
            if (built.Holes is { } holes)
                comp.Holes.UnionWith(holes);

            if (world.Keep == CFVoyageKeep.Clearings && built.Clear is { } clear)
            {
                comp.KeepTiles.UnionWith(clear);
            }
            else
            {
                foreach (var area in built.Areas ?? new List<Box2i> { built.Bounds })
                {
                    comp.Keep.Add(Grown(area, SiteMargin));
                }
            }

            areas = built.Areas ?? new List<Box2i> { built.Bounds };
            entrance = built.Entrance;
            deepest = _maps.GridTileToLocal(surface, surface.Comp, built.Deepest);
            keepOff = built.Floor;

            // A mega dungeon goes on down under its last stage: the core is at the bottom.
            if (site.Generator is CFMegaGenerator { Depths.Count: > 0 } deep && built.End is { } end)
            {
                var depths = await BuildDepths(ent, region, adventure, deep, end, CFAdventureSiteSystem.Cardinal(middle), partySize, seed, paced);
                if (TerminatingOrDeleted(top))
                {
                    DeleteVoyage(comp, top);
                    return null;
                }

                if (depths is { } down)
                {
                    comp.Keep.Add(Grown(down.Hall.Bounds, SiteMargin));
                    areas = areas.Append(down.Hall.Bounds).ToList();
                    foreach (var more in down.MoreHalls)
                    {
                        comp.Keep.Add(Grown(more.Bounds, SiteMargin));
                        areas = areas.Append(more.Bounds).ToList();
                    }

                    deepest = _maps.GridTileToLocal(down.DeepestGrid, Comp<MapGridComponent>(down.DeepestGrid), down.Deepest);
                }
                else
                {
                    Log.Warning($"{adventure.ID}'s depths could not be built, so its core stays on the ground.");
                }
            }
        }

        LayRoad(comp, surface, entrance, keepOff);

        // The ground laid before the site, and the landing, are inside the bounds too.
        FixBounds(ent, areas.Append(ground));

        // The goal: break it at the end of the site for the adventure's XP.
        SpawnAtPosition(CFPlanetSystem.DungeonCore, deepest);

        if (queue)
            QueueWorld(ent);

        return new CFPlanet(
            top,
            new EntityCoordinates(top, Vector2.Zero),
            _maps.GridTileToLocal(surface, surface.Comp, entrance),
            deepest,
            comp.Network);
    }

    /// <summary>
    /// Builds a mega dungeon's depths, one on each level below the ground, under its last stage at the adventure's own
    /// level for the crew's party: centred under the end of that stage's trail, moved on along <paramref name="axis"/> until the
    /// first keeps its reach and 2 tiles off whatever is already dug on its level (a village's cellars), never past the
    /// stage's box. The way down is a cave's mouth on the stage's walkable ground at the end of its trail.
    /// </summary>
    private async Task<CFDescentResult?> BuildDepths(Entity<CFPlanetBelowComponent> ent, Vector2i region,
        CFAdventurePrototype adventure, CFMegaGenerator mega, CFStageEnd end, Vector2i axis, int partySize, int seed,
        bool paced = false)
    {
        var floors = new List<CFDescentFloor>();
        // The depths go on from the stages above: one descent, paced to the extreme core at the bottom.
        var total = mega.Stages.Count + mega.Depths.Count;
        for (var d = 0; d < mega.Depths.Count; d++)
        {
            var depth = mega.Depths[d];
            floors.Add(new CFDescentFloor(_prototypes.Index(depth.Site), adventure.Level, depth.Encounters, partySize, depth.Ways,
                paced ? new CFDungeonPacing(CFDungeonKind.Mega, mega.Stages.Count + d, total, ent.Comp.Muster) : null));
        }

        // The trail ends at the rim of the clearing it leads to: the mouth is wanted there, and the depths under it.
        var trailEnd = end.Goal;
        if (end.Trail.Count > 0)
            trailEnd = end.Trail.OrderBy(t => (t - end.Goal).LengthSquared).ThenBy(t => t.X).ThenBy(t => t.Y).First();

        var dug = ent.Comp.DeepMaps.Count > 0 ? DugTiles(ent.Comp.DeepMaps[0]) : new HashSet<Vector2i>();
        var ground = new CFDescentGround(end.Walkable, end.Entrance, trailEnd)
        {
            Trail = end.Trail,
            Populated = end.Populated,
            Placed = end.Placed,
            Dug = dug,
            Axis = axis,
            Within = end.Bounds,
        };

        var under = trailEnd;
        var clearance = mega.Depths[0].Reach + 2;
        for (var i = 0; i < 64 && dug.Any(t => Math.Max(Math.Abs(t.X - under.X), Math.Abs(t.Y - under.Y)) <= clearance); i++)
        {
            under += axis * 2;
        }

        under = Within(under, ground, "moved off the dug tiles");

        var result = await BuildDescent(ent, region, seed, floors, under, CFDescentHall.CaveMouth, null, ground);
        var built = result?.Floors ?? 0;
        if (built < mega.Depths.Count)
        {
            var missing = string.Join(", ", mega.Depths.Skip(built).Select(d => d.Site.Id));
            Log.Warning($"{adventure.ID} built {built} of its {mega.Depths.Count} depths: {missing} left out.");
        }

        return result;
    }

    /// <summary>The tiles of every grid on a level of earth other than the earth itself, as world tiles.</summary>
    private HashSet<Vector2i> DugTiles(EntityUid level)
    {
        var dug = new HashSet<Vector2i>();
        if (!TryComp(level, out MapGridComponent? earth))
            return dug;

        var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out var grid, out var xform))
        {
            if (uid == level || xform.MapUid != level)
                continue;

            var tiles = _maps.GetAllTiles(uid, grid);
            while (tiles.MoveNext(out var tile))
            {
                dug.Add(_maps.TileIndicesFor(level, earth, _maps.GridTileToLocal(uid, grid, tile.Value.GridIndices)));
            }
        }

        return dug;
    }

    /// <summary>
    /// A cobblestone road from the landing to <paramref name="entrance"/>, laid on the ground and kept, with a verge
    /// either side, clear of hills and trees. It lays nothing on <paramref name="keepOff"/>, the site's own floor, nor
    /// over a way down.
    /// </summary>
    private void LayRoad(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, Vector2i entrance,
        IReadOnlySet<Vector2i>? keepOff)
    {
        var from = new Vector2(0.5f, 0.5f);
        var to = new Vector2(entrance.X + 0.5f, entrance.Y + 0.5f);
        var steps = (int) MathF.Ceiling((to - from).Length());
        var road = new HashSet<Vector2i>();
        for (var i = 0; i <= steps; i++)
        {
            var point = Vector2.Lerp(from, to, i / (float) Math.Max(1, steps));
            var centre = new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
            var reach = VoyageRoadHalfWidth + VoyageRoadVerge;
            for (var x = -reach; x <= reach; x++)
            {
                for (var y = -reach; y <= reach; y++)
                {
                    var tile = centre + new Vector2i(x, y);
                    comp.KeepTiles.Add(tile);
                    if (Math.Abs(x) <= VoyageRoadHalfWidth && Math.Abs(y) <= VoyageRoadHalfWidth)
                        road.Add(tile);
                }
            }
        }

        var cobblestone = new Tile(_tiles[VoyageRoad].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        foreach (var tile in road)
        {
            if (comp.Holes.Contains(tile) || keepOff != null && keepOff.Contains(tile))
                continue;

            tiles.Add((tile, cobblestone));
        }

        _maps.SetTiles(surface, surface.Comp, tiles);
    }

    /// <summary>Deletes a voyage's world: every level of its network, or the top alone if it never had one.</summary>
    private void DeleteVoyage(CFPlanetBelowComponent comp, EntityUid top)
    {
        if (comp.Network is { } network && !TerminatingOrDeleted(network))
            _zLevels.DeleteMapNetwork(network);
        else if (!TerminatingOrDeleted(top))
            QueueDel(top);
    }

    private static Box2i Grown(Box2i box, int by)
    {
        return new Box2i(box.BottomLeft - new Vector2i(by, by), box.TopRight + new Vector2i(by, by));
    }
}
