using Content.Shared.CF.Party;

namespace Content.Client.CF.Party;

/// <summary>
/// Passes the party menu's requests to the server and its answers back. The window never reads party components:
/// members out of sight are not on the client, so the server sends the list.
/// </summary>
public sealed partial class CFPartyMenuClientSystem : EntitySystem
{
    /// <summary>The server sent the party as it stands.</summary>
    public event Action<CFPartyStateEvent>? StateReceived;

    public void RequestState()
    {
        RaiseNetworkEvent(new CFPartyRequestStateEvent());
    }

    public void Invite(string name)
    {
        RaiseNetworkEvent(new CFPartyInviteEvent { Name = name });
    }

    public void Answer(NetEntity from, bool accept)
    {
        RaiseNetworkEvent(new CFPartyAnswerInviteEvent { From = from, Accept = accept });
    }

    public void Remove(NetEntity member)
    {
        RaiseNetworkEvent(new CFPartyRemoveEvent { Member = member });
    }

    public void NewParty(string name)
    {
        RaiseNetworkEvent(new CFPartyNewEvent { Name = name });
    }

    public void SetPvp(bool on)
    {
        RaiseNetworkEvent(new CFPartySetPvpEvent { On = on });
    }

    [SubscribeNetworkEvent]
    private void OnState(CFPartyStateEvent ev)
    {
        StateReceived?.Invoke(ev);
    }
}
