using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// A kind of room a generated site furnishes: a storeroom, barracks, a tomb. <see cref="CFRoomsGenerator"/> picks one
/// for each room by weight, among those that fit its size, and <see cref="CFRoomDresser"/> sets out its things.
/// </summary>
[Prototype("siteRoom")]
public sealed partial class CFSiteRoomPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>How likely it is picked, against the other kinds that fit.</summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>The room's shorter side must be at least this, in tiles.</summary>
    [DataField]
    public int MinSize = 3;

    /// <summary>The room's longer side must be at most this, in tiles.</summary>
    [DataField]
    public int MaxSize = 99;

    /// <summary>Floors the room can have, one picked per room, in place of the generator's. Left empty, it uses those.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> Floors = new();

    /// <summary>Whether a room of this kind big enough gets pillars, if the generator puts them in.</summary>
    [DataField]
    public bool Pillars = true;

    /// <summary>Whether monsters may wait here. A cell or a shrine might be left quiet.</summary>
    [DataField]
    public bool Encounter = true;

    /// <summary>The crate an encounter's treasure is put in here, in place of the site's: a chest, a coffin.</summary>
    [DataField]
    public EntProtoId? LootCrate;

    /// <summary>
    /// The creatures an encounter placed in this room is made of, in place of the site's: rats in a cellar, the undead
    /// in a crypt. Left null, the site's.
    /// </summary>
    [DataField]
    public ProtoId<CFCreaturePoolPrototype>? Creatures;

    /// <summary>What is set out in the room, in order.</summary>
    [DataField]
    public List<CFRoomItem> Items = new();

    /// <summary>
    /// Drawings of the room's inside, each a list of rows from its back wall to its front, in the letters of a building
    /// plan's legend (<see cref="LayoutLegend"/>): <c>.</c> is floor, a letter a piece of furniture. Where a village
    /// room's inside is exactly a drawing's size, either way round, <see cref="CFRoomDresser"/> lays it out from that
    /// drawing (one picked at random among those that fit), turned so its top row is against the back wall, in place of
    /// <see cref="Items"/>; only the wall-mounted items are still hung. Elsewhere, and where a piece would stand on a
    /// tile that must be kept clear, the room takes its items.
    /// </summary>
    [DataField]
    public List<List<string>> Layouts = new();

    /// <summary>What the letters of <see cref="Layouts"/> stand for.</summary>
    [DataField]
    public ProtoId<CFBuildingPlanLegendPrototype> LayoutLegend = "Default";
}

/// <summary>Some of one kind of thing in a room.</summary>
[DataDefinition]
public sealed partial class CFRoomItem
{
    /// <summary>Where in the room it goes.</summary>
    [DataField]
    public CFRoomSpot Spot = CFRoomSpot.Wall;

    /// <summary>How many, at least and at most. Fewer are set out if the room runs out of places.</summary>
    [DataField]
    public int Min = 1;

    [DataField]
    public int Max = 1;

    /// <summary>One of these is picked for each.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Entities = new();

    /// <summary>Whether it blocks the way. A solid one is never put where it would cut the room in two.</summary>
    [DataField]
    public bool Solid = true;

    /// <summary>
    /// Which way it is turned, by the wall it stands against: the nearest wall for <see cref="CFRoomSpot.Wall"/> and
    /// <see cref="CFRoomSpot.Corner"/>, the room's back wall for a <see cref="CFRoomSpot.Row"/>. Only for things whose
    /// sprite has four directions: a sprite with one is turned as a picture, so a bed would lie on its side.
    /// </summary>
    [DataField]
    public CFRoomFacing Facing = CFRoomFacing.None;

    /// <summary>
    /// Things set on the free tiles beside each one, such as chairs round a table. Each is turned to face it, so their
    /// sprites need four directions.
    /// </summary>
    [DataField]
    public List<EntProtoId> Beside = new();

    /// <summary>The most things set beside each one.</summary>
    [DataField]
    public int BesideMax = 2;

    /// <summary>For a <see cref="CFRoomSpot.Row"/>: how many tiles in from the room's back wall the row runs.</summary>
    [DataField]
    public int Inset;
}

/// <summary>Which way a thing in a room is turned, by the wall it stands against.</summary>
public enum CFRoomFacing : byte
{
    /// <summary>Not turned: it faces south, as its sprite is drawn.</summary>
    None,

    /// <summary>Its back to the wall, facing into the room: a bookshelf, a cabinet, a bench along the wall.</summary>
    Out,

    /// <summary>Facing the wall: a pew facing the altar against the back wall.</summary>
    In,
}

/// <summary>Where in a room a thing goes.</summary>
public enum CFRoomSpot : byte
{
    /// <summary>Against a wall.</summary>
    Wall,

    /// <summary>In a corner.</summary>
    Corner,

    /// <summary>At least one tile from every wall.</summary>
    Centre,

    /// <summary>Anywhere on the floor.</summary>
    Anywhere,

    /// <summary>Hung on a wall, such as a torch or a painting. It takes no floor.</summary>
    WallMount,

    /// <summary>
    /// In a line along the room's back wall, <see cref="CFRoomItem.Inset"/> tiles in from it: a bar counter, a row
    /// of pews, an altar against the far wall. The ends of the line are left free to walk round.
    /// </summary>
    Row,
}
