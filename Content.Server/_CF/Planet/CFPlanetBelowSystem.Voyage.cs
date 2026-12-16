using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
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
    public async Task<CFPlanet?> BuildVoyage(CFAdventurePrototype adventure, CFPlanetSitePrototype planet, int partySize, int seed, bool queue = true)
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
        Begin(ent, top, Vector2.Zero, seed);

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
        foreach (var (index, _) in LayTiles(comp, surface, new Box2i(middle - new Vector2i(half, half), middle + new Vector2i(half, half))))
        {
            comp.Unsown.Add(index);
        }

        var site = _prototypes.Index(adventure.Site ?? planet.Site);
        var region = CFPlanetRules.RegionOf(middle - comp.Centre, comp.RegionSize);
        Vector2i entrance;
        EntityCoordinates deepest;
        IReadOnlySet<Vector2i>? keepOff;
        if (world.Floors > 0)
        {
            var hall = world.Halls.Count > 0 ? world.Halls[random.Next(world.Halls.Count)] : CFDescentHall.Mausoleum;
            if (await BuildDescent(ent, region, adventure.Level, seed, site, middle, hall, world.Floors, Vector2i.Zero) is not { } descent ||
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
                budget: new CFLevelBudget(world.Above, world.Below));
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
        }

        LayRoad(comp, surface, entrance, keepOff);

        // The ground laid before the site, and the landing, are inside the bounds too.
        var ground = new Box2i(middle - new Vector2i(half, half), middle + new Vector2i(half, half));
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
