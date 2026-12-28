using Content.Shared.Maps;
using Content.Shared.Procedural;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// How an adventure site lays out its ground: a cave, rooms and corridors, houses, a forest.
/// Written on an <c>adventureSite</c> as <c>generator: !type:CFCaveGenerator</c> and the like.
/// It holds data only. The server's <c>CFAdventureSiteSystem</c> turns it into a <see cref="CFSiteShape"/> and builds that.
/// </summary>
[ImplicitDataDefinitionForInheritors]
[MeansImplicitUse]
public abstract partial class CFSiteGenerator;

/// <summary>
/// A natural cave. A stock layout makes a blob of floor; <see cref="CFCaveShaper"/> smooths it into rounded walls,
/// lets pools of water gather, may split it with a chasm that bridges cross, and dresses it with rock and growth.
/// </summary>
public sealed partial class CFCaveGenerator : CFSiteGenerator
{
    /// <summary>The stock layout that makes the blob of floor. Not used with <see cref="Tunnels"/>.</summary>
    [DataField]
    public ProtoId<DungeonConfigPrototype>? Layout;

    /// <summary>Chambers and winding tunnels in place of the stock blob.</summary>
    [DataField]
    public CFCaveTunnels? Tunnels;

    /// <summary>The cave's floor.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "CFFloorBase";

    /// <summary>A second floor in patches across the first, by noise. Left out, the floor is all one.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? PatchFloor = "CFFloorDirt";

    /// <summary>How much of the floor is patches: noise above this, from -1 to 1. Higher is fewer.</summary>
    [DataField]
    public float PatchThreshold = 0.2f;

    /// <summary>
    /// A cliff face round each patch, so the patches look like raised earth above the floor. With it the patches are
    /// also smoothed: no one-tile notches, spurs or channels, and none smaller than a few tiles. The three are
    /// <see cref="CFCliffPiece"/>s; left out, the patches lie flat.
    /// </summary>
    [DataField]
    public EntProtoId? PatchCliff;

    [DataField]
    public EntProtoId? PatchCliffOuterCorner;

    [DataField]
    public EntProtoId? PatchCliffInnerCorner;

    /// <summary>
    /// Passes of cellular automata over the blob. Each turns a tile to rock with five or more rock neighbours,
    /// and opens it with three or fewer, which rounds the walls off like worn stone.
    /// </summary>
    [DataField]
    public int SmoothPasses = 3;

    /// <summary>Shallow water that gathers in pools. It can be waded through. Left out, the cave is dry.</summary>
    [DataField]
    public EntProtoId? Water = "FloorWaterEntity";

    /// <summary>Noise above this, from -1 to 1, is a pool.</summary>
    [DataField]
    public float WaterThreshold = 0.45f;

    [DataField]
    public float WaterFrequency = 0.07f;

    /// <summary>Pools never cover more than this share of the floor; the threshold is raised until they fit.</summary>
    [DataField]
    public float MaxWaterShare = 0.12f;

    /// <summary>A chasm that cuts across the cave. Left out, there is none.</summary>
    [DataField]
    public EntProtoId? Chasm = "FloorChasmEntity";

    /// <summary>The chance a cave gets a chasm at all.</summary>
    [DataField]
    public float ChasmChance = 0.6f;

    /// <summary>How wide the chasm is, in tiles. It is sometimes one wider.</summary>
    [DataField]
    public int ChasmWidth = 2;

    /// <summary>What crosses the chasm. Every part it cuts off gets one, at the shortest straight crossing.</summary>
    [DataField]
    public EntProtoId Bridge = "CFBridgeWooden";

    /// <summary>The longest bridge, in tiles. A chasm whose parts cannot all be joined by one this short is left out.</summary>
    [DataField]
    public int MaxBridge = 5;

    /// <summary>Walls with ore in them, put in place of the site's wall now and then.</summary>
    [DataField]
    public List<EntProtoId> Ore = new();

    /// <summary>An optional shortcut between two dry tiles separated by a single wall.</summary>
    [DataField]
    public EntProtoId? Crevice;

    /// <summary>The chance each wall tile is ore.</summary>
    [DataField]
    public float OreChance = 0.04f;

    /// <summary>Rocks, stalagmites, crystals, mushrooms and webs, each with where it grows and how often.</summary>
    [DataField]
    public List<CFCaveDressing> Dressing = new();

    /// <summary>
    /// What is dug into the rock off the cave once it is dressed: a mineshaft, a miners' outpost, a tomb. Each at its
    /// chance, where the rock has room for it (<see cref="CFCaveAnnexShaper"/>).
    /// </summary>
    [DataField]
    public List<CFCaveAnnex> Annexes = new();
}

/// <summary>
/// Rooms joined by corridors: a dungeon or a crypt. <see cref="CFRoomsShaper"/> lays it out after Bob Nystrom's
/// "Rooms and Mazes": rooms are placed at random, the rock between is filled with winding passages, every part is
/// joined through doors and openings with a few extra for loops, and the dead ends are filled back in.
/// Each room is furnished as a <see cref="CFSiteRoomPrototype"/>.
/// </summary>
public sealed partial class CFRoomsGenerator : CFSiteGenerator
{
    /// <summary>
    /// How big the layout is, in cells along each side (odd). A cell is a <see cref="CorridorWidth"/> tile wide
    /// stretch of floor or a one tile wall between them, so 33 cells is 50 tiles with corridors 2 wide.
    /// </summary>
    [DataField]
    public int Size = 33;

    /// <summary>How wide the corridors are, in tiles. Rooms grow with it.</summary>
    [DataField]
    public int CorridorWidth = 2;

    /// <summary>How many times to try placing a room. Rooms that would overlap are not placed.</summary>
    [DataField]
    public int RoomAttempts = 80;

    /// <summary>The smallest and largest room, in cells (odd): 3 cells is 5 tiles, 5 is 8, 7 is 11, with corridors 2 wide.</summary>
    [DataField]
    public int MinRoom = 3;

    [DataField]
    public int MaxRoom = 7;

    /// <summary>The chance a passage turns rather than going on straight, from 0 (straight) to 1 (twisting).</summary>
    [DataField]
    public float Winding = 0.4f;

    /// <summary>The chance each spare way through is opened as well, making loops.</summary>
    [DataField]
    public float ExtraConnection = 0.06f;

    /// <summary>The floor of rooms and corridors.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "CFFloorStonebricks";

    /// <summary>The corridors' floor, in place of <see cref="Floor"/>.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? CorridorFloor;

    /// <summary>
    /// Floors a room can have, one picked per room, when its kind names none. Left empty, rooms use <see cref="Floor"/>.
    /// </summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> RoomFloors = new();

    /// <summary>Pillars standing in big rooms, some with a torch hung on them. Left out, rooms have none.</summary>
    [DataField]
    public CFPillars? Pillars;

    /// <summary>Walls put now and then in place of the site's, such as an older brick.</summary>
    [DataField]
    public List<EntProtoId> WallVariants = new();

    [DataField]
    public float WallVariantChance = 0.2f;

    /// <summary>The doors of rooms. Each doorway gets one of these, unless it is left open.</summary>
    [DataField]
    public List<EntProtoId> Doors = new();

    /// <summary>Locked doors, put in place of a door now and then.</summary>
    [DataField]
    public List<EntProtoId> LockedDoors = new();

    [DataField]
    public float LockedChance = 0.15f;

    /// <summary>The chance a doorway has no door at all.</summary>
    [DataField]
    public float OpenDoorwayChance = 0.25f;

    /// <summary>A light hung on corridor walls now and then.</summary>
    [DataField]
    public EntProtoId? Torch;

    /// <summary>The chance for each corridor tile beside a wall.</summary>
    [DataField]
    public float TorchChance = 0.04f;

    /// <summary>The kinds of room to furnish with.</summary>
    [DataField(required: true)]
    public List<ProtoId<CFSiteRoomPrototype>> Rooms = new();

    /// <summary>
    /// Rooms mapped by hand: stock <c>dungeonRoom</c> prototypes with this tag. Each is put in a room at least its size
    /// at <see cref="PrefabChance"/>, in place of a furnished one.
    /// </summary>
    [DataField]
    public string? PrefabTag;

    /// <summary>The chance each hand-mapped room is used in a layout, and how many at most.</summary>
    [DataField]
    public float PrefabChance = 0.5f;

    [DataField]
    public int MaxPrefabs = 2;
}

/// <summary>
/// A ruined village on open ground (<see cref="CFHouseShaper"/>): streets three tiles wide in a cross through a
/// square with a well, sometimes a side street, and buildings in rows along them with a narrow alley between,
/// each with its door on the street. A building is one of the <see cref="Buildings"/> types (tavern, temple, store,
/// workshop, house), and its rooms are that type's: the first by the street, the rest behind it, each through a
/// doorway. Then the ruin: walls fallen or stripped to frames, windows broken, floors broken or burned, roofs fallen
/// in, rubble. Monsters wait inside.
/// </summary>
public sealed partial class CFHousesGenerator : CFSiteGenerator
{
    /// <summary>The side of the square the village stands in, in tiles.</summary>
    [DataField]
    public int Size = 56;

    /// <summary>The side of the square in the middle, where the well stands and the streets cross (odd).</summary>
    [DataField]
    public int PlazaSize = 9;

    /// <summary>How wide the streets are, in tiles (odd).</summary>
    [DataField]
    public int StreetWidth = 3;

    /// <summary>The chance of each side street, running alongside a main street further out.</summary>
    [DataField]
    public float SideStreetChance = 0.5f;

    /// <summary>The open tiles between two buildings in a row.</summary>
    [DataField]
    public int Alley = 1;

    /// <summary>The chance a building stands one tile back from the street, with a path to its door.</summary>
    [DataField]
    public float SetbackChance = 0.3f;

    [DataField]
    public int MaxBuildings = 14;

    /// <summary>The kinds of building, with the rooms each has. Those with a minimum are placed first, nearest the well.</summary>
    [DataField(required: true)]
    public List<CFBuildingType> Buildings = new();

    /// <summary>What the buildings are built of, one picked per building among those its type allows.</summary>
    [DataField(required: true)]
    public List<CFHouseMaterial> Materials = new();

    /// <summary>
    /// The rail laid round the opening above every stair the shaper places (not a drawn plan's, whose opening is one
    /// tile), turned with the stair. Null lays none.
    /// </summary>
    [DataField]
    public EntProtoId? StairOutline = "CFStairOutline";

    /// <summary>The share of outer wall, not counting corners, that is window.</summary>
    [DataField]
    public float WindowChance = 0.15f;

    /// <summary>The share of windows that are broken.</summary>
    [DataField]
    public float BrokenWindowChance = 0.6f;

    /// <summary>The share of outer wall that has fallen, leaving a gap to walk through.</summary>
    [DataField]
    public float GapChance = 0.05f;

    /// <summary>The share of outer wall stripped to a bare frame.</summary>
    [DataField]
    public float FrameChance = 0.07f;

    /// <summary>The chance a building's front door is gone, leaving the doorway open.</summary>
    [DataField]
    public float MissingDoorChance = 0.3f;

    /// <summary>The share of floor that is broken or burned.</summary>
    [DataField]
    public float BrokenFloorChance = 0.2f;

    /// <summary>The share of an upper storey's floor that has fallen away, where no room is cut off by it.</summary>
    [DataField]
    public float FloorHoleChance = 0.06f;

    /// <summary>The share of roof that has fallen in. Over a gap in the wall it is far more.</summary>
    [DataField]
    public float RoofHoleChance = 0.12f;

    /// <summary>Rubble and junk lying inside, on any floor tile at <see cref="RubbleChance"/>.</summary>
    [DataField]
    public List<EntProtoId> Rubble = new();

    [DataField]
    public float RubbleChance = 0.04f;

    /// <summary>
    /// The room kinds an upper storey is split into, each picked at random. Left empty, no building has an upper
    /// storey. They must be among the kinds the shaper is given.
    /// </summary>
    [DataField]
    public List<ProtoId<CFSiteRoomPrototype>> UpperRooms = new();

    /// <summary>The chance an upper storey has a balcony over the street.</summary>
    [DataField]
    public float BalconyChance = 0.35f;

    /// <summary>The fewest bridges tried between upper storeys of different buildings.</summary>
    [DataField]
    public int MinBridges = 2;

    /// <summary>The most bridges between upper storeys.</summary>
    [DataField]
    public int MaxBridges = 4;

    /// <summary>The most tiles of open air a bridge crosses.</summary>
    [DataField]
    public int BridgeMaxLength = 8;

    /// <summary>The chance a bridge is missing one of its middle planks.</summary>
    [DataField]
    public float BridgeHoleChance = 0.15f;

    /// <summary>The planks a bridge is laid with, one picked at random for each tile.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> BridgeTiles = new()
    {
        "CFFloorOakWoodPlanks", "CFFloorRedWoodPlanksBroken", "CFFloorDarkWoodPlanks", "CFFloorBirchWoodPlanksBroken",
    };

    /// <summary>How many of the site's encounters stand upstairs, where there is an upper room for them.</summary>
    [DataField]
    public int UpperEncounters;

    /// <summary>
    /// What basements are built of: their walls, floors, and the stair or ladder up. Left null, a building's own
    /// material.
    /// </summary>
    [DataField]
    public CFHouseMaterial? BasementMaterial;

    /// <summary>
    /// The most of the site's encounters moved down into basements, where there is a basement room for them. They are
    /// moved, never added, and at least one stays on the ground.
    /// </summary>
    [DataField]
    public int BasementEncounters;

    /// <summary>
    /// The most tunnels dug between basements, each joining the two whose doorways are nearest, and each basement in one
    /// at most. A pair no tunnel fits between gets none.
    /// </summary>
    [DataField]
    public int BasementTunnels;

    /// <summary>The floor a tunnel between basements is dug with.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> TunnelFloor = "CFFloorDirt";

    /// <summary>The streets and the square.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Street = "CFFloorCobblestone";

    /// <summary>What stands in the middle of the square.</summary>
    [DataField]
    public EntProtoId? Well;

    /// <summary>
    /// Ground laid on the open land behind the buildings where the map has none, as on a map that is only the site.
    /// A planet's own ground is kept.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Ground = "CFFloorGrass";

    /// <summary>Trees, bushes and rocks grown over the open land, kept off the streets and away from the walls.</summary>
    [DataField]
    public List<CFSiteScatter> Yard = new();
}

/// <summary>
/// A forest on open ground (<see cref="CFForestShaper"/>): thickets and sparse woods by noise, with clearings where
/// things camp or lair, and earth ridges winding across it. A ridge is a band of earth wall faced on its south side
/// with a cliff. Every so often it has a pass, sometimes a short cliff to climb instead. The clearings are furnished
/// as <see cref="CFSiteRoomPrototype"/> kinds, encounters wait in them, and the core is in the deepest.
/// </summary>
public sealed partial class CFForestGenerator : CFSiteGenerator
{
    /// <summary>The side of the square the forest stands in, in tiles.</summary>
    [DataField]
    public int Size = 80;

    /// <summary>Trees, one picked per tree.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Trees = new();

    /// <summary>The chance of a tree on each tile in a thicket, and in the open woods between.</summary>
    [DataField]
    public float ThicketDensity = 0.3f;

    [DataField]
    public float WoodsDensity = 0.04f;

    /// <summary>Noise above this, from -1 to 1, is thicket. Lower is more thicket.</summary>
    [DataField]
    public float ThicketThreshold = 0.15f;

    [DataField]
    public float ThicketFrequency = 0.05f;

    /// <summary>Bushes, rocks, herbs and the like over the forest floor, kept out of the clearings if solid.</summary>
    [DataField]
    public List<CFSiteScatter> Undergrowth = new();

    /// <summary>How many ridges cross the forest, from west to east.</summary>
    [DataField]
    public int MinRidges = 2;

    [DataField]
    public int MaxRidges = 3;

    /// <summary>What a ridge is made of.</summary>
    [DataField]
    public EntProtoId RidgeWall = "CFWallDirt";

    /// <summary>The cliff face along a ridge's south side, its ends, and a stretch to climb.</summary>
    [DataField]
    public EntProtoId? Cliff = "CFCliff";

    [DataField]
    public EntProtoId? CliffEndLeft = "CFCliffEndLeft";

    [DataField]
    public EntProtoId? CliffEndRight = "CFCliffEndRight";

    /// <summary>How far apart the ways across a ridge are, in tiles.</summary>
    [DataField]
    public int MinPassGap = 12;

    [DataField]
    public int MaxPassGap = 20;

    /// <summary>How wide a way across a ridge is.</summary>
    [DataField]
    public int PassWidth = 3;

    /// <summary>The chance a way across, other than a ridge's first, is a cliff to climb rather than open ground.</summary>
    [DataField]
    public float ClimbChance = 0.35f;

    /// <summary>How many clearings to make, and how big (radius in tiles).</summary>
    [DataField]
    public int Clearings = 7;

    [DataField]
    public int MinClearingRadius = 3;

    [DataField]
    public int MaxClearingRadius = 5;

    /// <summary>The kinds the clearings are furnished as.</summary>
    [DataField(required: true)]
    public List<ProtoId<CFSiteRoomPrototype>> Rooms = new();

    /// <summary>Ground laid where the map has none, as on a map that is only the site. A planet's own ground is kept.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Ground = "CFFloorGrass";

    /// <summary>
    /// The trail from the forest's edge, where the road from the landing pad ends, to the clearing where the dungeon
    /// core waits (or, in a mega dungeon, on to the far edge). It winds like a small maze, with dead ends off it.
    /// Null for no trail.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? Trail = "CFFloorDirt";

    /// <summary>How wide the trail is, in tiles.</summary>
    [DataField]
    public int TrailWidth = 2;

    /// <summary>
    /// The side of a cell of the maze the trail is cut from, in tiles. Smaller cells make more, shorter turns.
    /// </summary>
    [DataField]
    public int TrailCell = 8;

    /// <summary>
    /// How much longer than the straight way, counted in cells, the trail should be: 1 is nearly straight. Of several
    /// mazes tried, the one closest to this is kept.
    /// </summary>
    [DataField]
    public float TrailWinding = 1.6f;

    /// <summary>The chance each cell along the trail has a side path off it that leads nowhere.</summary>
    [DataField]
    public float TrailBranchChance = 0.35f;

    /// <summary>The most cells a side path runs before it ends.</summary>
    [DataField]
    public int TrailBranchLength = 3;

    /// <summary>The chance of a tree on a tile beside the trail, where that is more than the woods around it.</summary>
    [DataField]
    public float TrailHedge = 0.25f;
}

/// <summary>A kind of building in a village, and the rooms it has.</summary>
[DataDefinition]
public sealed partial class CFBuildingType
{
    [DataField(required: true)]
    public string Name = string.Empty;

    /// <summary>At least this many, placed before the rest, nearest the square.</summary>
    [DataField]
    public int Min;

    [DataField]
    public int Max = 99;

    /// <summary>How likely it is picked for the rest of the places, against the other kinds.</summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>Its width along the street, walls included.</summary>
    [DataField]
    public int MinWidth = 7;

    [DataField]
    public int MaxWidth = 10;

    /// <summary>Its depth back from the street, walls included.</summary>
    [DataField]
    public int MinDepth = 8;

    [DataField]
    public int MaxDepth = 10;

    /// <summary>
    /// Its rooms by kind. The first is the front room, on the street; the others are behind it, side by side, each
    /// with a doorway into the front room. A building too small for them all leaves the last ones out.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<CFSiteRoomPrototype>> Rooms = new();

    /// <summary>The share of the inside depth the front room takes.</summary>
    [DataField]
    public float FrontShare = 0.55f;

    /// <summary>The materials (by name) it can be built of. Left empty, any.</summary>
    [DataField]
    public List<string> Materials = new();

    /// <summary>
    /// Buildings mapped by hand: stock <c>dungeonRoom</c>s with this tag, from the village atlas. Each is a whole
    /// building, walls, door and roof included, mapped with its front to the south; it is turned to face the street.
    /// </summary>
    [DataField]
    public string? PrefabTag;

    /// <summary>The chance each building of this type is a hand-mapped one, when any fits.</summary>
    [DataField]
    public float PrefabChance = 0.5f;

    /// <summary>
    /// How likely it is to have 1, 2 or 3 storeys, in that order. Left empty, it always has 1. Only used where the
    /// shaper is asked to raise buildings.
    /// </summary>
    [DataField]
    public List<float> Storeys = new();

    /// <summary>
    /// Buildings drawn by hand (<see cref="CFBuildingPlanPrototype"/>) that a building of this type may be laid from,
    /// turned to face the street. One with storeys above the ground is only laid where the shaper is asked to raise.
    /// </summary>
    [DataField]
    public List<ProtoId<CFBuildingPlanPrototype>> Plans = new();

    /// <summary>The chance each building of this type is laid from one of its <see cref="Plans"/>, when any fits.</summary>
    [DataField]
    public float PlanChance = 0.5f;

    /// <summary>
    /// The chance a building of this type has a basement, one level below the ground, where the shaper is asked to
    /// raise. A plan that draws a basement always has it.
    /// </summary>
    [DataField]
    public float BasementChance;

    /// <summary>
    /// The narrowest room its procedural rooms are split down to, in tiles across. A building too small for all its
    /// rooms at this size leaves the last ones out. A house takes 2, for its pantry, washroom and cramped bedroom.
    /// </summary>
    [DataField]
    public int SmallestRoom = 3;

    /// <summary>
    /// Whether the ground floor's back rooms are drawn at random from <see cref="Rooms"/> (the front room stays the
    /// first), each from the kinds left that suit its size best: the biggest <c>minSize</c> that still fits it. Off,
    /// they are taken in order, a kind too big for its room passed over for the next that fits.
    /// </summary>
    [DataField]
    public bool MixBackRooms;

    /// <summary>The room kind its basement is furnished as, such as a cellar or a crypt.</summary>
    [DataField]
    public ProtoId<CFSiteRoomPrototype>? Basement;
}

/// <summary>What one building is built of.</summary>
[DataDefinition]
public sealed partial class CFHouseMaterial
{
    /// <summary>What building types call it by, such as Wood or Stone.</summary>
    [DataField]
    public string Name = string.Empty;

    [DataField(required: true)]
    public EntProtoId Wall;

    /// <summary>The bare frame left where the wall was stripped.</summary>
    [DataField]
    public EntProtoId? Frame;

    [DataField]
    public EntProtoId? Window;

    [DataField]
    public EntProtoId? BrokenWindow;

    [DataField]
    public List<EntProtoId> Doors = new();

    /// <summary>Floors, one picked per house.</summary>
    [DataField(required: true)]
    public List<ProtoId<ContentTileDefinition>> Floors = new();

    /// <summary>Broken or burned floor, mixed in at the generator's chance.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> BrokenFloors = new();

    [DataField]
    public EntProtoId? Roof;

    /// <summary>The stair that climbs to the storey above. A material with none cannot be built upward.</summary>
    [DataField]
    public EntProtoId? Stairs;

    /// <summary>
    /// The wall ladder that climbs to the storey above where a stair does not fit, or where a plan draws one. A
    /// material with neither cannot be built upward.
    /// </summary>
    [DataField]
    public EntProtoId? Ladder;

    /// <summary>The floor of a raised building's pitched roof, on the level above its top storey.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? RoofTile;

    /// <summary>The straight ramp round a pitched roof's edge. Unturned it climbs north.</summary>
    [DataField]
    public EntProtoId? RoofRamp;

    /// <summary>The outer corner ramp of a pitched roof.</summary>
    [DataField]
    public EntProtoId? RoofRampCorner;

    /// <summary>The inner corner ramp of a pitched roof, for a footprint that is not a rectangle.</summary>
    [DataField]
    public EntProtoId? RoofRampInnerCorner;
}

/// <summary>Things scattered over open ground at a chance per tile.</summary>
[DataDefinition]
public sealed partial class CFSiteScatter
{
    [DataField]
    public float Chance = 0.02f;

    /// <summary>Whether it blocks the way. A solid one is never put where it would close a passage.</summary>
    [DataField]
    public bool Solid = true;

    [DataField(required: true)]
    public List<EntProtoId> Entities = new();
}

/// <summary>
/// Pillars in a big room: single wall pieces that give it depth, in a grid off the walls or in the four corners.
/// </summary>
[DataDefinition]
public sealed partial class CFPillars
{
    /// <summary>What a pillar is: a wall, such as the site's own brick.</summary>
    [DataField(required: true)]
    public EntProtoId Wall;

    /// <summary>A room gets pillars when its longer side is at least this, in tiles.</summary>
    [DataField]
    public int MinSize = 8;

    /// <summary>The chance a room big enough gets them.</summary>
    [DataField]
    public float Chance = 0.6f;

    /// <summary>The chance the pillars stand in the corners rather than in a grid.</summary>
    [DataField]
    public float CornerChance = 0.3f;

    /// <summary>A light hung on a pillar's side.</summary>
    [DataField]
    public EntProtoId? Torch;

    /// <summary>The chance each pillar has one.</summary>
    [DataField]
    public float TorchChance = 0.5f;
}

/// <summary>One kind of thing a cave is dressed with.</summary>
[DataDefinition]
public sealed partial class CFCaveDressing
{
    /// <summary>Where it can stand.</summary>
    [DataField]
    public CFCaveSpot Near = CFCaveSpot.Wall;

    /// <summary>The chance for each tile that fits.</summary>
    [DataField]
    public float Chance = 0.05f;

    /// <summary>
    /// Whether it blocks the way. A solid one is never put where it would close a passage or cut the cave apart.
    /// </summary>
    [DataField]
    public bool Solid;

    /// <summary>One of these is picked for each tile.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Entities = new();
}

/// <summary>Where a cave dressing can stand.</summary>
public enum CFCaveSpot : byte
{
    /// <summary>Floor beside the rock.</summary>
    Wall,

    /// <summary>Floor at least three tiles from any rock or water.</summary>
    Open,

    /// <summary>Floor in a passage one or two tiles wide.</summary>
    Narrow,

    /// <summary>Dry floor beside water.</summary>
    Shore,

    /// <summary>On the water itself.</summary>
    Water,
}
