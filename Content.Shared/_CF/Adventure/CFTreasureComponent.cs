using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// Furniture of a generated site that may hold something worth finding: a shop's showcase, a chest, a cabinet. As the
/// site is laid, <c>CFAdventureSiteSystem.FillFurniture</c> puts the finds in it, at the party's level, and
/// <c>FillMapped</c> does the same as a hand-made adventure's map loads. Set out any other way (built, spawned, on the
/// round's own map) it does nothing. Household goods that need no level are a plain
/// <c>EntityTableContainerFill</c> beside it.
/// </summary>
[RegisterComponent]
public sealed partial class CFTreasureComponent : Component
{
    /// <summary>All the finds together are worth at most one encounter's treasure of this threat (GM Core).</summary>
    [DataField]
    public CFThreat Worth = CFThreat.Low;

    [DataField(required: true)]
    public List<CFTreasureFind> Finds = new();
}

[DataDefinition]
public sealed partial class CFTreasureFind
{
    /// <summary>The loot tables it is picked from, by each item's chance in them.</summary>
    [DataField(required: true)]
    public List<ProtoId<EntityTablePrototype>> Tables = new();

    [DataField]
    public float Chance = 1f;

    /// <summary>
    /// Items no more than this many levels below the party are picked first, and lower ones only if none of those is
    /// cheap enough. Null picks from any level.
    /// </summary>
    [DataField]
    public int? Within;
}
