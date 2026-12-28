using System.Numerics;
using System.Threading.Tasks;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Planet;

/// <summary>
/// On a station that has a planet below it (the Sky Castle): two levels of open sky, then a surface generated region by
/// region as players come near, new every round. A region's level, and so its monsters, is fixed by its distance from
/// the spot under the station: <see cref="Rings"/>. <c>CFPlanetBelowSystem</c> builds it; <c>cf.planet_below</c>
/// turns it off.
/// </summary>
[RegisterComponent]
public sealed partial class CFPlanetBelowComponent : Component
{
    /// <summary>For a voyage's world, where the fights set out in it are remembered until the airship jumps.</summary>
    public CFMuster? Muster;

    /// <summary>The biome template whose tiles, plants, rocks and decals the surface is made of. No biome is put on the map.</summary>
    [DataField]
    public ProtoId<BiomeTemplatePrototype> Surface = "CFPlanetMeadow";

    /// <summary>The side of a region, in tiles. A site is built inside one region, so it must be larger than any site.</summary>
    [DataField]
    public int RegionSize = 128;

    /// <summary>A region is built once a player on any level comes this many tiles from its edge.</summary>
    [DataField]
    public int LoadMargin = 64;

    /// <summary>Half the side of the clear landing field at the middle of the region under the station.</summary>
    [DataField]
    public int LandingRadius = 15;

    /// <summary>Levels by distance from the spot under the station, nearest first. The last holds everything beyond.</summary>
    [DataField]
    public List<CFPlanetRing> Rings = new()
    {
        new CFPlanetRing { MaxDistance = 192, MinLevel = 0, MaxLevel = 1 },
        new CFPlanetRing { MaxDistance = 448, MinLevel = 2, MaxLevel = 3 },
        new CFPlanetRing { MinLevel = 4, MaxLevel = 5 },
    };

    /// <summary>The chance that a region away from the station holds a site.</summary>
    [DataField]
    public float SiteChance = 0.35f;

    /// <summary>The sites a region may hold, by weight. Built flat, with their encounters at the region's level.</summary>
    [DataField]
    public List<CFPlanetSiteChance> Sites = new();

    /// <summary>The depth of the surface. The levels between it and the station are open sky.</summary>
    [DataField]
    public int SurfaceDepth = -7;

    /// <summary>How the hills rise and the trees grow.</summary>
    [DataField]
    public CFPlanetTerrainSettings Terrain = new();

    /// <summary>A hill's wall where it borders open ground.</summary>
    [DataField]
    public EntProtoId HillEdge = "CFWallDirt";

    /// <summary>A hill's wall inside, round its caves.</summary>
    [DataField]
    public EntProtoId HillStone = "CFWallStone";

    /// <summary>Ore veins that stand in for some of the stone inside a hill.</summary>
    [DataField]
    public List<EntProtoId> Ores = new() { "CFWallStoneIronOre", "CFWallStoneCoalOre", "CFWallStoneCopperOre", "CFWallStoneGoldOre" };

    /// <summary>The floor of a cave dug into a hill.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> CaveFloor = "CFFloorDirt";

    /// <summary>The straight slope round a hill, turned to climb onto it.</summary>
    [DataField]
    public EntProtoId Ramp = "CFZLevelStairsDirtCliff";

    /// <summary>The slope round the outside of a hill's corner.</summary>
    [DataField]
    public EntProtoId RampCorner = "CFZLevelStairsDirtCliffCorner";

    /// <summary>The slope in the inside of a hill's bend.</summary>
    [DataField]
    public EntProtoId RampInner = "CFZLevelStairsDirtCliffCornerInner";

    /// <summary>Trunks by wood: plain, birch, spruce.</summary>
    [DataField]
    public List<EntProtoId> Trunks = new() { "CFWallWooden", "CFWallWoodenBirch", "CFWallWoodenSpruce" };

    [DataField]
    public EntProtoId Leaves = "CFWallLeaf";

    [DataField]
    public EntProtoId AutumnLeaves = "CFWallLeafAutumn";

    /// <summary>Levels between the open sky on top and the ground, when a voyage sets them. Null: as terrain tiers need.</summary>
    [DataField]
    public int? Above;

    /// <summary>
    /// How many floors a crypt or dungeon goes down, one on each level under the surface. On a voyage world it is the
    /// number of earth levels under the ground (<c>world.Below</c>), not the crypt's own floors.
    /// </summary>
    [DataField]
    public int DescentFloors = 3;

    /// <summary>The stair between two floors, and from the first floor up to the surface.</summary>
    [DataField]
    public EntProtoId DescentStair = "CFZLevelStairsStone";

    /// <summary>The rail round the opening above a stair.</summary>
    [DataField]
    public EntProtoId DescentRail = "CFStairOutline";

    /// <summary>The hall's pitched roof on the level above the ground, as a village house has.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> HallRoofTile = "CFRoofRed";

    [DataField]
    public EntProtoId HallRoofRamp = "CFZLevelStairsRoofRed";

    [DataField]
    public EntProtoId HallRoofRampCorner = "CFZLevelStairsRoofRedCorner";

    [DataField]
    public EntProtoId HallRoofRampInner = "CFZLevelStairsRoofRedCornerInner";

    [DataField]
    public EntProtoId HallWall = "CFWallStonebrick";

    [DataField]
    public ProtoId<ContentTileDefinition> HallFloor = "CFFloorStonebricks";

    [DataField]
    public EntProtoId TempleWall = "CFWallMarbleBrick";

    [DataField]
    public ProtoId<ContentTileDefinition> TempleFloor = "CFFloorMarble";

    [DataField]
    public EntProtoId HallDoor = "CFIronDoor";

    /// <summary>The walls of a cave's mouth. Its floor is <see cref="CaveFloor"/>.</summary>
    [DataField]
    public EntProtoId CaveWall = "CFWallDirt";

    /// <summary>Every region at this level, whatever its distance: an adventure's world is at the adventure's level.</summary>
    [DataField]
    public int? FixedLevel;

    /// <summary>Whether the first level under the top stands for the long drop to the ground, as under the castle.</summary>
    [DataField]
    public bool LongDrop = true;

    /// <summary>The colour of daylight on every level.</summary>
    [DataField]
    public Color Light = Color.FromHex("#D8B059");

    /// <summary>Whether <c>Begin</c> queues the regions round the middle at once. A voyage builds its site first.</summary>
    [DataField]
    public bool QueueOnBegin = true;

    /// <summary>Boxes every region keeps its hills, trees and plants off: a voyage's site and its building.</summary>
    [ViewVariables]
    public List<Box2i> Keep = new();

    /// <summary>Tiles every region keeps its hills, trees and plants off: a forest's clearings and trail, and a road.</summary>
    [ViewVariables]
    public HashSet<Vector2i> KeepTiles = new();

    /// <summary>Milliseconds of building a tick may spend, though never less than one step.</summary>
    [DataField]
    public float BuildBudgetMs = 4f;

    /// <summary>The tiles of a voyage's world: nothing is laid, queued or built outside. Null on the castle's planet.</summary>
    [ViewVariables]
    public Box2i? Bounds;

    /// <summary>Tiles the bounds are grown by round the landing and the site.</summary>
    [DataField]
    public int BoundMargin = 32;

    /// <summary>The thickness of the unbreakable band along the bounds' rim.</summary>
    [DataField]
    public int EdgeThickness = 3;

    /// <summary>What the band is made of, on every level.</summary>
    [DataField]
    public EntProtoId EdgeWall = "CFWallDirtIndestructible";

    /// <summary>The round's seed.</summary>
    [ViewVariables]
    public int Seed;

    /// <summary>The tile under the station's middle, in the surface's grid: region (0, 0) starts here.</summary>
    [ViewVariables]
    public Vector2i Centre;

    [ViewVariables]
    public EntityUid? SurfaceMap;

    [ViewVariables]
    public EntityUid? Network;

    /// <summary>
    /// The side, in tiles, of the grids the levels above the surface are cut into. A grid's tiles and collision
    /// shapes go to a client whole, and since engine v299.1.0 a state that does not fit in 128 packets is never
    /// delivered, so no grid may hold a whole level. It must divide <see cref="RegionSize"/>.
    /// </summary>
    [DataField]
    public int LevelCellSize = 64;

    /// <summary>
    /// The maps of the levels above the surface that hold hills and trees, the first a level up: each tier's walls
    /// and top, and the crowns of the trees standing a level below. One more than the tallest tier.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> LevelMaps = new();

    /// <summary>
    /// The grids on <see cref="LevelMaps"/>, by level (1 the first above the surface) and cell: see
    /// <c>CFPlanetBelowSystem.CellOf</c>. A cell's grid is made when something is first laid in it.
    /// </summary>
    [ViewVariables]
    public Dictionary<(int Level, Vector2i Cell), EntityUid> Cells = new();

    /// <summary>The levels under the surface, the first a level down: earth that crypts and dungeons are dug into.</summary>
    [ViewVariables]
    public List<EntityUid> DeepMaps = new();

    /// <summary>Every crypt and dungeon built under the surface, for admins and tests.</summary>
    [ViewVariables]
    public List<CFPlanetDescentBuilt> Descents = new();

    /// <summary>Surface tiles left open on purpose, over the stairs down: the ground is never laid on them.</summary>
    [ViewVariables]
    public HashSet<Vector2i> Holes = new();

    /// <summary>
    /// Ground laid before its region was built, round a voyage's site: grown with plants and rocks when its chunk is.
    /// </summary>
    [ViewVariables]
    public HashSet<Vector2i> Unsown = new();

    /// <summary>Every region begun, built or being built.</summary>
    [ViewVariables]
    public HashSet<Vector2i> Started = new();

    /// <summary>Regions waiting to be built, the first being built now.</summary>
    [ViewVariables]
    public List<CFPlanetRegionJob> Queue = new();

    /// <summary>When players are next looked for.</summary>
    [ViewVariables]
    public TimeSpan NextScan;

    /// <summary>
    /// Whether a region nobody is near, and that players have not changed (<see cref="Changed"/>), is taken away again,
    /// to be built anew when someone comes back. Then only what is below the station's own level keeps ground near it
    /// or has it built: a player on the castle, or an airship at its berth, keeps none. Off for a voyage's world, which
    /// is small and deleted whole.
    /// </summary>
    [DataField]
    public bool Unloads = true;

    /// <summary>
    /// How far, in tiles, the nearest player, body, companion or airship below the station must be from a region's
    /// edge before the region may go. More than <see cref="LoadMargin"/>, or a region would be built and taken away in turns.
    /// </summary>
    [DataField]
    public int UnloadMargin = 96;

    /// <summary>How long a region must have had nobody near before it goes.</summary>
    [DataField]
    public TimeSpan UnloadAfter = TimeSpan.FromMinutes(2);

    /// <summary>Regions with nobody near, and since when.</summary>
    [ViewVariables]
    public Dictionary<Vector2i, TimeSpan> Idle = new();

    /// <summary>Regions being taken away, the first being worked on now.</summary>
    [ViewVariables]
    public List<CFPlanetRegionUnload> Unloading = new();

    /// <summary>
    /// Regions players changed: a tile laid or broken, something built, or a thing a player carried set down there.
    /// They are never taken away, so what players build and leave lasts the round. Every other region goes once
    /// nobody is near, even one players walked through, because the ground is one grid that a joining player is sent
    /// whole (see "Game states have a size limit" in ss14rules.md).
    /// </summary>
    [ViewVariables]
    public HashSet<Vector2i> Changed = new();

    /// <summary>When regions with nobody near are next looked for.</summary>
    [ViewVariables]
    public TimeSpan NextUnloadCheck;
}

/// <summary>A region being taken away: the grids it left on other levels first, then its ground one chunk a step.</summary>
public sealed class CFPlanetRegionUnload
{
    public Vector2i Region;

    /// <summary>Grids still to delete: hill tiers and tree crowns, a site's storeys and cellars, a crypt's floors.</summary>
    public List<EntityUid> Grids = new();

    /// <summary>The next chunk of the region to clear, counted row by row.</summary>
    public int NextChunk;
}

[DataDefinition]
public sealed partial class CFPlanetSiteChance
{
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    [DataField]
    public float Weight = 1f;

    /// <summary>
    /// Built three floors under the ground, one on each level below the surface, with a building on the surface over
    /// the way down (<see cref="Halls"/>), instead of flat on the ground. For crypts and dungeons.
    /// </summary>
    [DataField]
    public bool Descends;

    /// <summary>How many floors down it goes, one on each level under the surface, as many as there are.</summary>
    [DataField]
    public int Floors = 3;

    /// <summary>The buildings the way down may stand in, one picked at random.</summary>
    [DataField]
    public List<CFDescentHall> Halls = new() { CFDescentHall.Mausoleum, CFDescentHall.Chapel, CFDescentHall.Temple };
}

/// <summary>A region being built: its site first, if it has one, then its ground one chunk a tick.</summary>
public sealed class CFPlanetRegionJob
{
    public Vector2i Region;
    public int Seed;
    public int Level;
    public ProtoId<CFAdventureSitePrototype>? Site;
    public Task<CFSiteLayout?>? Building;

    /// <summary>Whether the site goes down under the ground, and in which building.</summary>
    public bool Descends;

    public CFDescentHall HallKind;

    public int Floors;

    /// <summary>Tiles the ground leaves alone: the site's, and the landing field.</summary>
    public List<Box2i> Keep = new();

    /// <summary>The region's hills, caves, ways up and trees, planned once its site is built.</summary>
    public CFPlanetTerrain? Terrain;

    public CFRegionTerrain? Plan;

    /// <summary>The next chunk of the region to lay, counted row by row.</summary>
    public int NextChunk;
}

/// <summary>
/// A crypt or dungeon built under the planet: its region, the stair up from its first floor to the surface, and the
/// stairs up from each floor below to the one above, the first from the second floor. One grid a floor.
/// </summary>
public sealed class CFPlanetDescentBuilt
{
    public Vector2i Region;
    public CFDescentStair Entry;
    public List<CFDescentStair> Stairs = new();
    public List<EntityUid> Floors = new();

    /// <summary>
    /// More stairs between floors, where there is more than one way down: each with the floor it climbs from, counted
    /// as <see cref="Floors"/> is (1 the second floor). <see cref="Stairs"/> has the first of each pair of floors.
    /// </summary>
    public List<(int Floor, CFDescentStair Stair)> Forks = new();

    /// <summary>More ways down from the surface, each a stair up from the first floor and the building over it.</summary>
    public List<(CFDescentStair Entry, CFDescentHallPlan Hall)> Mouths = new();

    /// <summary>The building on the surface over the way down.</summary>
    public CFDescentHallPlan? Hall;

    /// <summary>Whether the building stands on the ground it was asked to (a mega dungeon's forest), not where it fell back to.</summary>
    public bool OnGround;

    /// <summary>The ground the building was asked to stand on, if any.</summary>
    public CFDescentGround? Ground;

    /// <summary>Where the deepest floor's boss keeps its treasure (a lair's hoard), if it has one.</summary>
    public Vector2i? Hoard;

    /// <summary>The prototypes of what the building cleared from its box on the surface (trees, rocks), as it was set.</summary>
    public List<string> Cleared = new();
}
