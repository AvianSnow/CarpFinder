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
    /// <summary>The stock layout that makes the blob of floor.</summary>
    [DataField(required: true)]
    public ProtoId<DungeonConfigPrototype> Layout;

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

    /// <summary>The chance each wall tile is ore.</summary>
    [DataField]
    public float OreChance = 0.04f;

    /// <summary>Rocks, stalagmites, crystals, mushrooms and webs, each with where it grows and how often.</summary>
    [DataField]
    public List<CFCaveDressing> Dressing = new();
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
