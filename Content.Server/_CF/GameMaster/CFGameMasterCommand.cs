using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Player;

namespace Content.Server.CF.GameMaster;

/// <summary>Opens the GM panel. The top bar's GM button runs it.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CFGameMasterCommand : LocalizedEntityCommands
{
    [Dependency] private EuiManager _eui = default!;

    // One window per GM: who has one open now. This is the console's, not the game's, so it is not a component.
    private readonly Dictionary<ICommonSession, CFGameMasterEui> _open = new();

    public override string Command => "gmpanel";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        if (_open.TryGetValue(player, out var open) && !open.IsShutDown)
        {
            open.StateDirty();
            return;
        }

        var eui = new CFGameMasterEui();
        _open[player] = eui;
        _eui.OpenEui(eui, player);
    }
}
