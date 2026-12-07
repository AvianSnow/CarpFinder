using Content.Shared.Maps;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Something dug into the rock off a cave, listed in <see cref="CFCaveGenerator.Annexes"/>: an old mineshaft, a miners'
/// outpost, a miner's tomb. <see cref="CFCaveAnnexShaper"/> finds rock beside the cave with room for it and digs it
/// from there, joined to the cave by a single opening, so the cave and its encounters stay as they were.
/// </summary>
/// <remarks>
/// After space station 14's Lavaland mineshaft, mining outpost and miner's tomb, made over for a world of picks and
/// lanterns.
/// </remarks>
[ImplicitDataDefinitionForInheritors]
[MeansImplicitUse]
public abstract partial class CFCaveAnnex
{
    /// <summary>The chance it is dug at all.</summary>
    [DataField]
    public float Chance = 1f;

    /// <summary>The floor laid in it, wherever a room kind does not lay its own.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "CFFloorDirt";
}

/// <summary>
/// An abandoned mineshaft: a tunnel two tiles wide that runs off the cave in straight stretches and turns, perhaps with
/// a side gallery, shored up with timber now and then. Its walls are rich in ore, and the miners left things behind.
/// </summary>
public sealed partial class CFMineshaftAnnex : CFCaveAnnex
{
    /// <summary>The shortest the main tunnel may be, in tiles. Where there is no room for this much, none is dug.</summary>
    [DataField]
    public int MinLength = 14;

    /// <summary>The longest the main tunnel is dug, in tiles.</summary>
    [DataField]
    public int MaxLength = 26;

    /// <summary>The shortest straight stretch before it turns.</summary>
    [DataField]
    public int MinRun = 4;

    /// <summary>The longest straight stretch before it turns.</summary>
    [DataField]
    public int MaxRun = 9;

    /// <summary>The chance a side gallery runs off one of the turns.</summary>
    [DataField]
    public float BranchChance = 0.5f;

    /// <summary>Timber shoring, set into both walls every <see cref="SupportEvery"/> tiles along a straight stretch.</summary>
    [DataField]
    public EntProtoId? Support;

    /// <summary>Shoring that has given way, in place of <see cref="Support"/> at <see cref="BrokenChance"/>.</summary>
    [DataField]
    public EntProtoId? BrokenSupport;

    [DataField]
    public float BrokenChance = 0.25f;

    [DataField]
    public int SupportEvery = 5;

    /// <summary>A sign at the mouth, one picked.</summary>
    [DataField]
    public List<EntProtoId> Signs = new();

    /// <summary>Ore in the tunnel's walls. Left empty, the cave's own.</summary>
    [DataField]
    public List<EntProtoId> Ore = new();

    /// <summary>The chance each wall tile of the tunnel holds ore.</summary>
    [DataField]
    public float OreChance = 0.3f;

    /// <summary>Things scattered along the tunnel: loose ore, bones, webs.</summary>
    [DataField]
    public List<CFSiteScatter> Props = new();

    /// <summary>
    /// Left at the far end of the main tunnel, where the last miner stopped: each at its chance, where it fits.
    /// </summary>
    [DataField]
    public List<CFSiteScatter> End = new();
}

/// <summary>
/// A building dug into the rock, with walls of its own inside the stone: a miners' outpost of a hall and rooms off it,
/// or a miner's tomb of one small room behind a door. A short passage leads to it from the cave.
/// Its rooms are furnished as <see cref="CFSiteRoomPrototype"/>s and hold no encounter.
/// </summary>
public sealed partial class CFCaveBuildingAnnex : CFCaveAnnex
{
    /// <summary>Its own walls, inside the stone round it.</summary>
    [DataField(required: true)]
    public EntProtoId Wall;

    /// <summary>The front door, one picked. Left empty, an open doorway.</summary>
    [DataField]
    public List<EntProtoId> Doors = new();

    /// <summary>The doors between its rooms, one picked for each. Left empty, open doorways.</summary>
    [DataField]
    public List<EntProtoId> InnerDoors = new();

    [DataField]
    public int MinRooms = 1;

    [DataField]
    public int MaxRooms = 1;

    /// <summary>How wide each room is, across the building.</summary>
    [DataField]
    public int MinRoomWidth = 3;

    [DataField]
    public int MaxRoomWidth = 5;

    /// <summary>How deep the rooms are, away from the cave.</summary>
    [DataField]
    public int MinDepth = 3;

    [DataField]
    public int MaxDepth = 4;

    /// <summary>
    /// A hall this deep across the front, with every room opening off it. At 0 there is none: the front door opens
    /// into a room, and each room opens into the next.
    /// </summary>
    [DataField]
    public int Hall;

    /// <summary>What the hall is furnished as.</summary>
    [DataField]
    public ProtoId<CFSiteRoomPrototype>? HallKind;

    /// <summary>What the rooms are furnished as: each room takes one that fits, a different one while any are left.</summary>
    [DataField(required: true)]
    public List<ProtoId<CFSiteRoomPrototype>> Rooms = new();

    /// <summary>The longest passage dug from the cave to the front door.</summary>
    [DataField]
    public int MaxPassage = 4;
}
