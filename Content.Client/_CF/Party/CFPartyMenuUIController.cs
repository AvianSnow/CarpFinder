using Content.Client.Gameplay;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BaseButton;

namespace Content.Client.CF.Party;

/// <summary>
/// Opens the party menu from its button on the top bar, beside the language button. It has no key, because upstream
/// keybinds are not edited.
/// </summary>
[UsedImplicitly]
public sealed class CFPartyMenuUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    private CFPartyMenuWindow? _window;

    private MenuButton? PartyButton => UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.CFPartyButton;

    public void OnStateEntered(GameplayState state)
    {
        _window = UIManager.CreateWindow<CFPartyMenuWindow>();
        LayoutContainer.SetAnchorPreset(_window, LayoutContainer.LayoutPreset.CenterTop);
        _window.OnClose += () => SetPressed(false);
        _window.OnOpen += () => SetPressed(true);
    }

    public void OnStateExited(GameplayState state)
    {
        _window?.Close();
        _window = null;
    }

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

    private void SetPressed(bool pressed)
    {
        if (PartyButton != null)
            PartyButton.Pressed = pressed;
    }

    public void ToggleWindow()
    {
        if (_window == null)
            return;

        if (_window.IsOpen)
            _window.Close();
        else
            _window.Open();
    }
}
