namespace Content.Server.CF.Quests;

/// <summary>Something a quest put in its adventure that Seek can hint at: an objective, its crate or its quarry.</summary>
[RegisterComponent]
public sealed partial class CFQuestHintComponent : Component
{
    [ViewVariables]
    public EntityUid Board;

    /// <summary>The quest's number on its board.</summary>
    [ViewVariables]
    public int EntryId;
}

/// <summary>A seeker's last hint roll, which holds a while so that Seeking again does not fish for a better one.</summary>
[RegisterComponent]
public sealed partial class CFQuestHintedComponent : Component
{
    [ViewVariables]
    public Content.Shared.CF.Checks.CFDegree Degree;

    [ViewVariables]
    public TimeSpan Until;
}
