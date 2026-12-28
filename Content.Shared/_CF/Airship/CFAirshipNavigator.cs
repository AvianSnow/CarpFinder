using Content.Shared.CF.Adventure;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Airship;

/// <summary>
/// The computer on an airship that lists adventures, builds or loads the one the crew picks, and jumps the airship
/// there and home again. The airship is the grid the navigator stands on.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAirshipNavigatorComponent : Component
{
    [ViewVariables]
    public CFVoyage Voyage = CFVoyage.Home;

    /// <summary>The adventure of the current voyage.</summary>
    [ViewVariables]
    public ProtoId<CFAdventurePrototype>? Adventure;

    /// <summary>The adventure's map: where the airship is going, standing, or leaving from.</summary>
    [ViewVariables]
    public EntityUid? Planet;

    /// <summary>The z-network linking the adventure's floors, if it has more than one.</summary>
    [ViewVariables]
    public EntityUid? Network;

    /// <summary>The fights set out in the adventure, to set out again should the crew change before the jump.</summary>
    public CFMuster? Muster;

    /// <summary>The level and size of the crew <see cref="Muster"/>'s fights were set out for.</summary>
    [ViewVariables]
    public (int Level, int Size) MusteredFor;

    /// <summary>Where the airship was before it left, to jump back to.</summary>
    [ViewVariables]
    public EntityCoordinates? Home;

    [ViewVariables]
    public Angle HomeAngle;

    /// <summary>How long after the dungeon core breaks the airship jumps home by itself, in seconds.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float ReturnSeconds = 300f;

    /// <summary>When the airship jumps home by itself, set when the dungeon core breaks.</summary>
    [ViewVariables]
    public TimeSpan? ReturnAt;

    /// <summary>When the airship goes home with the dungeon core unbroken. Null with no core there or no limit.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan? CoreBy;

    /// <summary>The fewest minutes left the crew has been warned of.</summary>
    [ViewVariables]
    public int CoreWarned;
}

/// <summary>Where an airship's voyage stands.</summary>
[Serializable, NetSerializable]
public enum CFVoyage : byte
{
    /// <summary>At home, ready to pick an adventure.</summary>
    Home,

    /// <summary>The adventure's map is being built or loaded.</summary>
    Preparing,

    /// <summary>In the jump to the adventure.</summary>
    Outbound,

    /// <summary>Arrived at the adventure.</summary>
    Landed,

    /// <summary>In the jump home. The adventure's map is deleted when it lands.</summary>
    Returning,
}

[Serializable, NetSerializable]
public enum CFAirshipNavigatorUiKey : byte
{
    Key,
}

/// <summary>The voyage, and its adventure if there is one. The window lists the adventures from the prototypes itself.</summary>
[Serializable, NetSerializable]
public sealed class CFAirshipNavigatorState(
    CFVoyage voyage,
    ProtoId<CFAdventurePrototype>? adventure,
    TimeSpan? returnAt,
    List<CFNavigatorQuest>? quests = null,
    TimeSpan? coreBy = null)
    : BoundUserInterfaceState
{
    public readonly CFVoyage Voyage = voyage;
    public readonly ProtoId<CFAdventurePrototype>? Adventure = adventure;

    /// <summary>Server time when the airship jumps home by itself, once the dungeon core is broken.</summary>
    public readonly TimeSpan? ReturnAt = returnAt;

    /// <summary>Server time when the airship goes home with the dungeon core unbroken.</summary>
    public readonly TimeSpan? CoreBy = coreBy;

    /// <summary>Taken quests that take place in an adventure, shown beside it.</summary>
    public readonly List<CFNavigatorQuest> Quests = quests ?? new();
}

/// <summary>A taken quest in an adventure, as the navigator shows it.</summary>
[Serializable, NetSerializable]
public sealed class CFNavigatorQuest(ProtoId<CFAdventurePrototype> adventure, LocId name, string taker)
{
    public readonly ProtoId<CFAdventurePrototype> Adventure = adventure;
    public readonly LocId Name = name;
    public readonly string Taker = taker;
}

/// <summary>The crew set course for an adventure. It comes from a client, so the server checks it.</summary>
[Serializable, NetSerializable]
public sealed class CFAirshipNavigatorPickMessage(ProtoId<CFAdventurePrototype> adventure) : BoundUserInterfaceMessage
{
    public readonly ProtoId<CFAdventurePrototype> Adventure = adventure;
}

[Serializable, NetSerializable]
public sealed class CFAirshipNavigatorReturnMessage : BoundUserInterfaceMessage;
