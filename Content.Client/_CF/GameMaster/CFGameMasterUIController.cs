using Content.Client.Administration.Managers;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Client.Console;
using Robust.Client.UserInterface.Controllers;
using static Robust.Client.UserInterface.Controls.BaseButton;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// The GM button on the top bar, beside the party button: shown to admins only, and it opens the GM panel through the
/// <c>gmpanel</c> command, which the server checks.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGameMasterUIController : UIController
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConsoleHost _console = default!;

    private MenuButton? GmButton => UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.CFGameMasterButton;

    public void LoadButton()
    {
        if (GmButton == null)
            return;

        GmButton.OnPressed += OnButtonPressed;
        _admin.AdminStatusUpdated += Refresh;
        Refresh();
    }

    public void UnloadButton()
    {
        if (GmButton != null)
            GmButton.OnPressed -= OnButtonPressed;

        _admin.AdminStatusUpdated -= Refresh;
    }

    private void Refresh()
    {
        if (GmButton != null)
            GmButton.Visible = _admin.HasFlag(AdminFlags.Admin);
    }

    private void OnButtonPressed(ButtonEventArgs args)
    {
        if (GmButton != null)
            GmButton.Pressed = false;

        _console.ExecuteCommand("gmpanel");
    }
}
