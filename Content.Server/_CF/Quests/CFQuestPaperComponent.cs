namespace Content.Server.CF.Quests;

/// <summary>A quest's printed paper, which the board writes again as the quest moves on.</summary>
[RegisterComponent]
public sealed partial class CFQuestPaperComponent : Component
{
    [ViewVariables]
    public EntityUid Board;

    /// <summary>The quest's <c>CFQuestEntry.Id</c> on that board.</summary>
    [ViewVariables]
    public int Entry;
}
