using Content.Shared.CF.Party;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Party;

/// <summary>
/// The party menu, a window on the player's own character. The server sends its state as it opens and whenever any
/// of it changes, so the client never asks.
/// </summary>
public sealed class CFPartyMenuBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFPartyMenuWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFPartyMenuWindow>();
        LayoutContainer.SetAnchorPreset(_window, LayoutContainer.LayoutPreset.CenterTop);
        _window.OnInvite += name => SendMessage(new CFPartyInviteMessage(name));
        _window.OnAnswer += (from, accept) => SendMessage(new CFPartyAnswerInviteMessage(from, accept));
        _window.OnRemove += member => SendMessage(new CFPartyRemoveMessage(member));
        _window.OnNewParty += name => SendMessage(new CFPartyNewMessage(name));
        _window.OnSetPvp += on => SendMessage(new CFPartySetPvpMessage(on));

        IoCManager.Resolve<IUserInterfaceManager>().GetUIController<CFPartyMenuUIController>().SetPressed(true);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CFPartyMenuState party)
            _window?.Show(party);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is CFPartyNoticeMessage notice)
            _window?.ShowNotice(notice.Notice);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            IoCManager.Resolve<IUserInterfaceManager>().GetUIController<CFPartyMenuUIController>().SetPressed(false);
    }
}
