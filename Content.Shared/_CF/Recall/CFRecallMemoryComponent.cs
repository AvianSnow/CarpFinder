namespace Content.Shared.CF.Recall;

/// <summary>
/// What a character has recalled about creatures, so examining one again shows it. Server only: a networked
/// dictionary keyed by entity would break states once a creature is deleted.
/// </summary>
[RegisterComponent]
public sealed partial class CFRecallMemoryComponent : Component
{
    public Dictionary<EntityUid, CFRecallReport> Reports = new();

    /// <summary>
    /// How good each report is. Never sent: it would tell a false account from a true one.
    /// </summary>
    public Dictionary<EntityUid, int> Ranks = new();

    /// <summary>Creatures recalled only by examining them. A feature's free recall may still roll on these once.</summary>
    public HashSet<EntityUid> ByExamine = new();
}
