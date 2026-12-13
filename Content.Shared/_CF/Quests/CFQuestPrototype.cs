using Content.Shared.CF.Character;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Quests;

/// <summary>
/// A quest posted on a quest board: bring these things, slay these creatures, or both, and get coins and XP. The XP
/// is the <see cref="Tier"/>'s accomplishment award, scaled by <see cref="Level"/> against the party's level and by the
/// party's size (<see cref="CFExperienceAwards.QuestXp"/>).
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

    /// <summary>How hard it is, as a creature level: a party of this level gets the tier's own award.</summary>
    [DataField]
    public int Level = 1;

    /// <summary>Minor 10, moderate 30 or major 80 XP at the quest's level, before the party share.</summary>
    [DataField]
    public CFQuestTier Tier = CFQuestTier.Moderate;

    /// <summary>Coins paid to whoever finishes it, in copper.</summary>
    [DataField]
    public int Reward;

    /// <summary>What has to be brought. Every entry has to be filled.</summary>
    [DataField]
    public List<CFQuestItem> Items = new();

    /// <summary>What has to be slain by the taker's company. Every entry has to be filled.</summary>
    [DataField]
    public List<CFQuestKill> Kills = new();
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

    /// <summary>
    /// Once the quest is taken, the first of <see cref="Entities"/> is put in the treasure crate of the next site
    /// an airship generates, so the thing exists to be found. Off for something found another way.
    /// </summary>
    [DataField]
    public bool Seed = true;
}

/// <summary>
/// Creatures a quest wants slain, and how many. A kill counts when the creature's prototype is one of
/// <see cref="Entities"/> or a child of one, and the killer is the taker, someone in the taker's party, or what one
/// of them owns.
/// </summary>
[DataDefinition]
public sealed partial class CFQuestKill
{
    /// <summary>What they are called on the board and the paper, such as "skeletons".</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Amount = 1;

    [DataField(required: true)]
    public List<EntProtoId> Entities = new();
}

/// <summary>Text both the board's window and its paper show.</summary>
public static class CFQuestText
{
    /// <summary>The locale key of a tier's name.</summary>
    public static string TierKey(CFQuestTier tier)
    {
        return $"cf-quest-tier-{tier.ToString().ToLowerInvariant()}";
    }
}
