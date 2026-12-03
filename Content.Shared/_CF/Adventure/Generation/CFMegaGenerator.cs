using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// A mega dungeon: several sites built one after another in a line, each joined to the next by a link the party walks
/// through, such as a village, a road to a forest, a mineshaft into a cave, a breach into a crypt and a corridor to a
/// boss's lair. The first stage faces where the party comes from, and each stage after it lies further along the same
/// way. The server builds each stage as it would build that site alone, then carves the links between them.
/// </summary>
public sealed partial class CFMegaGenerator : CFSiteGenerator
{
    /// <summary>The sites in the order the party walks them. The core goes at the deepest point of the last.</summary>
    [DataField(required: true)]
    public List<CFMegaStage> Stages = new();

    /// <summary>The road between two open stages.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> RoadFloor = "CFFloorDirt";

    /// <summary>A mineshaft's floor, and the rock heaped round it as a hill it is dug into.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> ShaftFloor = "CFFloorDirt";

    [DataField]
    public EntProtoId ShaftWall = "CFWallStone";

    /// <summary>How thick the hill of rock round a mineshaft is, in tiles.</summary>
    [DataField]
    public int HillThickness = 3;

    /// <summary>Timber set into both of the shaft's walls every few tiles, and some of it broken.</summary>
    [DataField]
    public EntProtoId? Shoring = "CFMineShoring";

    [DataField]
    public EntProtoId? BrokenShoring = "CFMineShoringBroken";

    [DataField]
    public int ShoringEvery = 5;

    [DataField]
    public float BrokenShoringChance = 0.3f;

    /// <summary>Ore in the rock round a mineshaft.</summary>
    [DataField]
    public List<EntProtoId> ShaftOre = new();

    [DataField]
    public float ShaftOreChance = 0.08f;

    /// <summary>The sign at a mineshaft's mouth.</summary>
    [DataField]
    public EntProtoId? ShaftSign = "CFMineSign";

    /// <summary>A breach: where one stage has broken into the next. Rough floor, the first stage's rock on its side and
    /// the next stage's crumbled brick on the other, and rubble along its sides.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> BreachFloor = "CFFloorBase";

    [DataField]
    public ProtoId<ContentTileDefinition> BreachInnerFloor = "CFFloorStonebricks";

    [DataField]
    public EntProtoId BreachWall = "CFWallStone";

    [DataField]
    public EntProtoId BreachInnerWall = "CFWallStonebrickOld";

    [DataField]
    public List<EntProtoId> Rubble = new();

    /// <summary>The chance for each tile at a breach's sides to have rubble. The middle is always kept clear.</summary>
    [DataField]
    public float RubbleChance = 0.4f;

    /// <summary>A built corridor of brick, lit by torches.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> CorridorFloor = "CFFloorStonebricks";

    [DataField]
    public EntProtoId CorridorWall = "CFWallStonebrick";

    [DataField]
    public EntProtoId? CorridorTorch = "CFWallmountTorchIgnited";

    [DataField]
    public int TorchEvery = 4;
}

/// <summary>One site of a mega dungeon, and how it is reached from the one before.</summary>
[DataDefinition]
public sealed partial class CFMegaStage
{
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    /// <summary>
    /// How far the site can reach back from its middle toward the stage before, in tiles, wall included. The middle is
    /// put this far past the gap, so the two never overlap: too small and they would.
    /// </summary>
    [DataField]
    public int Reach = 30;

    /// <summary>The ground between this stage and the one before, in tiles, which its link crosses.</summary>
    [DataField]
    public int Gap = 8;

    /// <summary>How this stage is reached from the one before. The first stage's is not used.</summary>
    [DataField]
    public CFMegaLink Link = CFMegaLink.Road;

    /// <summary>How wide the link is.</summary>
    [DataField]
    public int Width = 3;

    /// <summary>The encounters of this stage, in place of the site's own, so a long dungeon is not too long a fight.</summary>
    [DataField]
    public List<CFThreat>? Encounters;
}

/// <summary>How one stage of a mega dungeon is reached from the one before.</summary>
public enum CFMegaLink : byte
{
    /// <summary>A beaten track over open ground.</summary>
    Road,

    /// <summary>A shored tunnel dug through a hill of rock.</summary>
    Mineshaft,

    /// <summary>A rough hole where one place has broken into another.</summary>
    Breach,

    /// <summary>A built corridor of brick, lit by torches.</summary>
    Corridor,
}

/// <summary>
/// A boss's lair, the end of a mega dungeon: a small room to rest in by a bonfire, with supplies, then a passage to a
/// round cavern where the boss waits, far enough from the room that it is not woken by a party resting there.
/// <see cref="CFLairShaper"/> lays it out facing the way the party comes in.
/// </summary>
public sealed partial class CFLairGenerator : CFSiteGenerator
{
    /// <summary>The cavern's and the passage's floor.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "CFFloorBase";

    /// <summary>The cavern's radius, in tiles, before its rim is made ragged.</summary>
    [DataField]
    public int Radius = 12;

    /// <summary>How far the rim may go in or out from the radius.</summary>
    [DataField]
    public int Rag = 2;

    /// <summary>The passage from the rest room to the cavern, in tiles, and how wide it is.</summary>
    [DataField]
    public int Passage = 4;

    [DataField]
    public int PassageWidth = 3;

    /// <summary>The rest room's inside: its width across the way in, and its depth along it.</summary>
    [DataField]
    public int RestWidth = 5;

    [DataField]
    public int RestDepth = 4;

    [DataField]
    public EntProtoId RestWall = "CFWallStonebrick";

    [DataField]
    public ProtoId<ContentTileDefinition> RestFloor = "CFFloorStonebricks";

    /// <summary>How the rest room is furnished: the bonfire, the supplies.</summary>
    [DataField(required: true)]
    public ProtoId<CFSiteRoomPrototype> RestKind;

    /// <summary>The door from the rest room to the passage. Left null, an open doorway.</summary>
    [DataField]
    public EntProtoId? RestDoor;

    /// <summary>One of these waits in the cavern: an encounter spawner that brings the boss when the party comes near.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Bosses = new();

    /// <summary>
    /// How far the boss waits from every tile of the rest room, at least. The dragon's spawner wakes at 18 tiles, so
    /// more than that keeps the room safe.
    /// </summary>
    [DataField]
    public int SafeDistance = 20;

    /// <summary>What lies about the cavern: bones, rocks, crystals for light. Solid things never cut it apart.</summary>
    [DataField]
    public List<CFSiteScatter> Dressing = new();
}
