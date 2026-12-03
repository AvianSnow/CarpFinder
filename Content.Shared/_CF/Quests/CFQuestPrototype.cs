using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Quests;

/// <summary>
/// A fetch quest posted on a quest board: bring these things, get coins and XP.
/// </summary>
[Prototype("quest")]
public sealed partial class CFQuestPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>A line or two about who wants it and why.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>XP for finishing it, shared with the company like hazard XP.</summary>
    [DataField]
    public int Xp = 10;

    /// <summary>Coins paid to whoever hands in the last of it, in copper.</summary>
    [DataField]
    public int Reward;

    /// <summary>What has to be brought. Every entry has to be filled.</summary>
    [DataField(required: true)]
    public List<CFQuestItem> Items = new();
}

/// <summary>
/// One thing a quest asks for, and how many. An item counts when its prototype is one of <see cref="Entities"/> or
/// a child of one, or when it passes <see cref="Whitelist"/>. A stack counts as many as it holds.
/// </summary>
[DataDefinition]
public sealed partial class CFQuestItem
{
    /// <summary>What it is called on the board and the paper, such as "wood logs".</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Amount = 1;

    [DataField]
    public List<EntProtoId> Entities = new();

    [DataField]
    public EntityWhitelist? Whitelist;
}
