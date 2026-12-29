namespace Content.Shared.CF.Quests;

/// <summary>
/// A quest's clue that is a paper. The first read counts for the quest; after that anyone may read it, and nobody
/// can write on it.
/// </summary>
[RegisterComponent]
public sealed partial class CFQuestPaperClueComponent : Component
{
    [ViewVariables]
    public bool WasRead;

    /// <summary>What is written on it, put back should a client send other text.</summary>
    [ViewVariables]
    public string Story = string.Empty;
}
