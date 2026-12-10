namespace Content.Server.CF.Party;

/// <summary>
/// Invites to a party this character has not answered. Each is the character who asked: accepting joins whatever
/// party they are in by then. Only the server keeps it; the party menu is sent what it needs.
/// </summary>
[RegisterComponent]
public sealed partial class CFPartyInvitesComponent : Component
{
    [DataField]
    public List<EntityUid> From = new();
}
