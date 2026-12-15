using Content.Shared.CF.Adventure;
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

    /// <summary>What kind of quest it is, for the board's window. What it asks for is in its lists, not here.</summary>
    [DataField]
    public CFQuestKind Kind = CFQuestKind.Fetch;

    /// <summary>
    /// The adventure the quest takes place in. While it is taken, the airship navigator shows it beside that
    /// adventure, and when the taker's company sets course there its items, creatures and objectives are put in the
    /// world as it is built. Null for a quest done wherever.
    /// </summary>
    [DataField]
    public ProtoId<CFAdventurePrototype>? Adventure;

    /// <summary>What the taker is handed with the paper, such as a parcel to deliver.</summary>
    [DataField]
    public List<EntProtoId> Carry = new();

    /// <summary>Things to do in the quest's adventure: throw a lever, read a monolith, hand over a parcel.</summary>
    [DataField]
    public List<CFQuestObjective> Objectives = new();
}

/// <summary>The kinds of quest a board posts.</summary>
public enum CFQuestKind : byte
{
    Fetch,
    Kill,
    Escort,
    Delivery,
    PushTheButton,
    Defense,
    Mystery,
    Lore,
}

/// <summary>
/// Something to do in a quest's adventure: <see cref="Amount"/> of <see cref="Target"/> are put in the world as it is
/// built, and each counts once when a player of the taker's company uses it for <see cref="Seconds"/>. With
/// <see cref="Wants"/> the user has to hold that item, which is used up (a parcel handed over). Each target can say
/// one of <see cref="Texts"/> (a clue, an inscription) and wake <see cref="Ambush"/> round it.
/// </summary>
[DataDefinition]
public sealed partial class CFQuestObjective
{
    /// <summary>What they are called on the board and the paper, such as "rune-switches thrown".</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public EntProtoId Target;

    [DataField]
    public int Amount = 1;

    /// <summary>How long using one takes.</summary>
    [DataField]
    public float Seconds = 2f;

    /// <summary>An item the user must hold to use it. It is used up.</summary>
    [DataField]
    public EntProtoId? Wants;

    /// <summary>What each target says when used, the first to the first target placed and so on.</summary>
    [DataField]
    public List<LocId> Texts = new();

    /// <summary>Creatures that appear round a target as it is used.</summary>
    [DataField]
    public List<EntProtoId> Ambush = new();

    /// <summary>Whether it can only be done once the objective before it in the list is done (the culprit after the clues).</summary>
    [DataField]
    public bool AfterPrevious;

    /// <summary>
    /// Escort: the target is a person. Using it makes them follow the user as a peaceful companion, and the objective
    /// counts once they stand aboard an airship. If they die, the quest's things are put in the adventure again on
    /// the next voyage.
    /// </summary>
    [DataField]
    public bool Escort;

    /// <summary>
    /// Defense and control: the target is a ward that monsters attack. Using it starts the defense, waves come at it,
    /// and the objective counts once it has stood for <see cref="CFQuestDefense.Seconds"/>. If it falls, the quest's
    /// things are put in the adventure again on the next voyage.
    /// </summary>
    [DataField]
    public CFQuestDefense? Defense;
}

/// <summary>How long a quest's ward must stand, and what comes at it when.</summary>
[DataDefinition]
public sealed partial class CFQuestDefense
{
    [DataField]
    public float Seconds = 90f;

    [DataField(required: true)]
    public List<CFQuestWave> Waves = new();
}

/// <summary>Creatures that come at a ward <see cref="At"/> seconds after its defense begins.</summary>
[DataDefinition]
public sealed partial class CFQuestWave
{
    [DataField]
    public float At;

    [DataField(required: true)]
    public List<EntProtoId> Mobs = new();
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

    /// <summary>
    /// Whether the quest's adventure gets <see cref="Amount"/> of the first of <see cref="Entities"/> put in it for the
    /// taker's company, so the quarry is there to be slain.
    /// </summary>
    [DataField]
    public bool Spawn;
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
