using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Quests;

/// <summary>
/// A board of quests. A player takes one in its window and gets a paper with it written down. Using the things it
/// asks for on the board hands them in, kills by the taker's company count toward it, and the last of either pays the
/// coins and the XP.
/// </summary>
[RegisterComponent]
public sealed partial class CFQuestBoardComponent : Component
{
    /// <summary>The quests this board can post. Empty is every quest.</summary>
    [DataField]
    public List<ProtoId<CFQuestPrototype>> Pool = new();

    /// <summary>How many quests the board holds at once, taken or not. Enough that the window's level filter has a choice.</summary>
    [DataField]
    public int Posted = 8;

    /// <summary>What a taken quest is written on.</summary>
    [DataField]
    public EntProtoId Paper = "CFPaper";

    [DataField]
    public SoundSpecifier PrintSound = new SoundCollectionSpecifier("PaperScribbles");

    [DataField]
    public SoundSpecifier CompleteSound = new SoundCollectionSpecifier("CFCoins");

    /// <summary>The shortest time between two papers from this board.</summary>
    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan NextPrint;

    [ViewVariables]
    public List<CFQuestEntry> Quests = new();

    [ViewVariables]
    public int NextId = 1;
}

/// <summary>A quest on one board, and how far along it is.</summary>
[DataDefinition]
public sealed partial class CFQuestEntry
{
    /// <summary>Its number on this board. The window names quests by it, since a board may post one quest twice.</summary>
    [DataField]
    public int Id;

    [DataField]
    public ProtoId<CFQuestPrototype> Quest;

    /// <summary>Who took it. Null while it is still open.</summary>
    [DataField]
    public EntityUid? Taker;

    [DataField]
    public string? TakerName;

    /// <summary>How many of each of the quest's items have been handed in, in the order of its list.</summary>
    [DataField]
    public List<int> Delivered = new();

    /// <summary>How many of each of the quest's kills are done, in the order of its list.</summary>
    [DataField]
    public List<int> Slain = new();

    /// <summary>Whether its items have been put in a generated site's crate since it was last taken.</summary>
    [DataField]
    public bool Seeded;
}

[Serializable, NetSerializable]
public enum CFQuestBoardUiKey : byte
{
    Key,
}

/// <summary>One quest as the window shows it.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestRow(
    int id,
    ProtoId<CFQuestPrototype> quest,
    NetEntity? taker,
    string? takerName,
    int[] delivered,
    int[] slain)
{
    public readonly int Id = id;
    public readonly ProtoId<CFQuestPrototype> Quest = quest;
    public readonly NetEntity? Taker = taker;
    public readonly string? TakerName = takerName;
    public readonly int[] Delivered = delivered;
    public readonly int[] Slain = slain;
}

[Serializable, NetSerializable]
public sealed class CFQuestBoardState(List<CFQuestRow> quests) : BoundUserInterfaceState
{
    public readonly List<CFQuestRow> Quests = quests;
}

/// <summary>Take an open quest. It comes from a client, so the server checks it.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestTakeMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}

/// <summary>Another paper for a quest the player's company holds.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestReprintMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}

/// <summary>Give a quest back to the board. What was handed in stays counted.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestAbandonMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}
