using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared.CF.Party;
using Content.Shared.Popups;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using static Robust.Client.UserInterface.Controls.BaseButton;

namespace Content.Client.CF.Party;

/// <summary>
/// Opens and shuts the party menu from its button on the top bar, beside the language button. The menu is a window
/// on the player's own character (<see cref="CFPartyMenuBoundUserInterface"/>). It has no key, because upstream
/// keybinds are not edited.
/// </summary>
[UsedImplicitly]
public sealed partial class CFPartyMenuUIController : UIController
{
    [Dependency] private IPlayerManager _player = default!;
    [UISystemDependency] private UserInterfaceSystem? _ui = default;
    [UISystemDependency] private SharedPopupSystem? _popup = default;

    private MenuButton? PartyButton => UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.CFPartyButton;

    public void UnloadButton()
    {
        if (PartyButton != null)
            PartyButton.OnPressed -= OnButtonPressed;
    }

    public void LoadButton()
    {
        if (PartyButton != null)
            PartyButton.OnPressed += OnButtonPressed;
    }

    private void OnButtonPressed(ButtonEventArgs args)
    {
        ToggleWindow();
    }

    public void SetPressed(bool pressed)
    {
        if (PartyButton != null)
            PartyButton.Pressed = pressed;
    }

    public void ToggleWindow()
    {
        if (_player.LocalEntity is not { } user || _ui == null)
            return;

        // A ghost, or a monster a ghost took, has no party menu.
        if (!_ui.HasUi(user, CFPartyMenuUiKey.Key))
        {
            SetPressed(false);
            _popup?.PopupEntity(Loc.GetString("cf-party-notice-no-body"), user, user);
            return;
        }

        if (_ui.IsUiOpen(user, CFPartyMenuUiKey.Key, user))
            _ui.CloseUi(user, CFPartyMenuUiKey.Key, user, predicted: true);
        else
            _ui.TryOpenUi(user, CFPartyMenuUiKey.Key, user, predicted: true);
    }
}
