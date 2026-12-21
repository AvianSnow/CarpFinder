using Robust.Shared.GameStates;

namespace Content.Shared.CF.Magic;

/// <summary>
/// What a character has learned with Identify Magic. Each entry is a kind of item, not one item: knowing one minor
/// healing potion is knowing them all. A runed item's kind includes its runes (<see cref="CFIdentifySystem.KindOf"/>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFMagicKnowledgeComponent : Component
{
    /// <summary>Kinds this character believes it knows, each mapped to what it believes it is. A true identification maps a kind to itself; a critical failure maps it to something else, and looks just the same.</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, string> Known = new();

    /// <summary>Critical identifications also reveal whether the item is cursed.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> ExaminedForCurses = new();

    /// <summary>Kinds this character failed to identify. It cannot try them again until its next long rest.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> Failed = new();
}

/// <summary>
/// Raised on an examined entity before stock writes its description, so CarpFinder can show the examiner another
/// one (a magic item it has not identified). Raised from a marked line in <c>ExamineSystemShared.GetExamineText</c>.
/// </summary>
[ByRefEvent]
public record struct CFExamineDescriptionEvent(EntityUid Examiner, string Description);
