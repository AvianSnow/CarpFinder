using Content.Shared.CF.Adventure;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Airship;

/// <summary>An airship a crew can call at an airship yard console: a saved grid and its text.</summary>
[Prototype("airship")]
public sealed partial class CFAirshipPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>The saved grid, from <c>savegrid</c> or <c>savemap</c>.</summary>
    [DataField(required: true)]
    public ResPath Path;
}

/// <summary>
/// A console that lists every <see cref="CFAirshipPrototype"/> and loads the one picked into the nearest empty sky
/// beside the grid the console stands on. A player has one airship at a time, whichever console called it.
/// It needs no power.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAirshipYardComponent : Component
{
    /// <summary>How many tiles from the console it looks for room.</summary>
    [DataField]
    public int SearchTiles = 30;
}

[Serializable, NetSerializable]
public enum CFAirshipYardUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class CFAirshipYardCallMessage(ProtoId<CFAirshipPrototype> airship) : BoundUserInterfaceMessage
{
    public readonly ProtoId<CFAirshipPrototype> Airship = airship;
}
