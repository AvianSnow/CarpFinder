using Content.Server.Administration;
using Content.Server.CF.GameMaster;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.CF.Character;

[AdminCommand(AdminFlags.Admin)]
public sealed class CFRetrainCommand : LocalizedEntityCommands
{
    public override string Command => "cfretrain";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var xp = EntityManager.System<CFExperienceSystem>();
        if (args.Length == 0)
        {
            var any = false;
            foreach (var request in xp.PendingRetraining())
            {
                shell.WriteLine(request);
                any = true;
            }

            if (!any)
                shell.WriteLine(Loc.GetString("cf-retrain-empty"));
            return;
        }

        if (args.Length != 2 || args[0] is not ("approve" or "decline") || !int.TryParse(args[1], out var number))
        {
            shell.WriteLine(Loc.GetString("cmd-cfretrain-help", ("command", Command)));
            return;
        }

        shell.WriteLine(xp.ResolveRetraining(number, args[0] == "approve"));
        // An open GM panel lists the request: tell it to look again.
        EntityManager.System<CFGameMasterSystem>().NoteChanged();
    }
}
