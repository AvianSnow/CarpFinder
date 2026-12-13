using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// A building drawn by hand, one ASCII floor per depth: −1 a basement, 0 the ground floor, 1 to 3 the storeys above.
/// Rows run top to bottom, with the front door on the bottom row, and every floor is the same size. Row 0 from the
/// bottom is the street side; the shaper turns the whole plan to face its street. <see cref="CFBuildingPlans"/> reads
/// and checks it.
/// </summary>
/// <remarks>
/// The marks: <c>#</c> wall, <c>=</c> window, <c>+</c> door, <c>/</c> open doorway, <c>.</c> floor, <c>^</c> a stair
/// climbing to the level above, <c>L</c> a ladder on the wall beside it, climbing to the level above, <c>v</c> the hole
/// a stair or ladder from below comes through, <c>P</c> a wall with a painting on its inner side, a digit a floor tile
/// that names its room's kind (see <see cref="RoomKinds"/>), any letter of the <see cref="Legend"/> a piece of furniture
/// on floor, and a space nothing at all on that level. A row shorter than the widest is taken as ending in spaces.
/// </remarks>
[Prototype("buildingPlan")]
public sealed partial class CFBuildingPlanPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The floors by depth, each a list of rows from top to bottom.</summary>
    [DataField(required: true)]
    public Dictionary<int, List<string>> Floors = new();

    /// <summary>What the furniture letters and paintings are.</summary>
    [DataField]
    public ProtoId<CFBuildingPlanLegendPrototype> Legend = "Default";

    /// <summary>
    /// Room kinds by digit. A digit written on one floor tile of a room gives the whole room that kind; the room itself
    /// is the floor walls and doors close in, found when the building is laid. A room with no digit is left to the
    /// building type's kinds. A digit must be listed here.
    /// </summary>
    [DataField]
    public Dictionary<char, ProtoId<CFSiteRoomPrototype>> RoomKinds = new();
}

/// <summary>What the furniture letters of a <see cref="CFBuildingPlanPrototype"/> stand for.</summary>
[Prototype("buildingPlanLegend")]
public sealed partial class CFBuildingPlanLegendPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Furniture by letter. One of the list is picked for each tile with that letter.</summary>
    [DataField]
    public Dictionary<char, List<EntProtoId>> Furniture = new();

    /// <summary>The paintings a <c>P</c> may hang, one picked for each.</summary>
    [DataField]
    public List<EntProtoId> Painting = new();
}
