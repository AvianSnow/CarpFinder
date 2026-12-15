namespace Content.Server.CF.Party;

/// <summary>
/// On a character whose party menu is open: what it was last sent, as text, so an unchanged menu is not sent again.
/// </summary>
[RegisterComponent]
public sealed partial class CFPartyMenuViewerComponent : Component
{
    [ViewVariables]
    public string Signature = string.Empty;
}
