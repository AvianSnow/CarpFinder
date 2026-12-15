namespace Content.Server.CF.Paper;

/// <summary>Who has signed a paper's signature lines, so a quest board can tell a contract signed by its taker.</summary>
[RegisterComponent]
public sealed partial class CFPaperSignaturesComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> Signers = new();
}
