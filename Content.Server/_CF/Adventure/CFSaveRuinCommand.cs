using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.CF.Adventure;
using Robust.Shared.Console;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Builds an adventure site as a floating ruin and saves it as a grid file in user data, to edit in the mapping
/// editor and put in <c>Resources/Maps/_CF/Ruins/</c>, where the Sky Station's grid spawning scatters ruins.
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class CFSaveRuinCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "cf_saveruin";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 4)
        {
            shell.WriteLine(Loc.GetString("cmd-cf_saveruin-help"));
            return;
        }

        if (!_prototypes.TryIndex<CFAdventureSitePrototype>(args[0], out var site))
        {
            shell.WriteLine(Loc.GetString("cmd-cf_saveruin-unknown", ("site", args[0])));
            return;
        }

        if (!int.TryParse(args[1], out var level) || !int.TryParse(args[2], out var seed))
        {
            shell.WriteLine(Loc.GetString("cmd-cf_saveruin-help"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-cf_saveruin-building", ("site", site.ID)));
        _ = Save(shell, site, level, seed, new ResPath(args[3]).ToRootedPath());
    }

    private async Task Save(IConsoleShell shell, CFAdventureSitePrototype site, int level, int seed, ResPath path)
    {
        var maps = EntityManager.System<SharedMapSystem>();
        var sites = EntityManager.System<CFAdventureSiteSystem>();
        var loader = EntityManager.System<MapLoaderSystem>();

        // A paused map that never runs map init, so the grid saves as a map file that has not been played on.
        var map = maps.CreateMap(out var mapId, runMapInit: false);
        try
        {
            if (await sites.BuildRuin(site, level, seed, mapId) is not { } grid)
            {
                shell.WriteLine(Loc.GetString("cmd-cf_saveruin-failed", ("site", site.ID)));
                return;
            }

            shell.WriteLine(loader.TrySaveGrid(grid, path)
                ? Loc.GetString("cmd-cf_saveruin-done", ("path", path.ToString()))
                : Loc.GetString("cmd-cf_saveruin-failed", ("site", site.ID)));
        }
        finally
        {
            if (!EntityManager.Deleted(map))
                EntityManager.DeleteEntity(map);
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(
                CompletionHelper.PrototypeIDs<CFAdventureSitePrototype>(proto: _prototypes),
                Loc.GetString("cmd-cf_saveruin-site")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-cf_saveruin-level")),
            3 => CompletionResult.FromHint(Loc.GetString("cmd-cf_saveruin-seed")),
            4 => CompletionResult.FromHint(Loc.GetString("cmd-cf_saveruin-file")),
            _ => CompletionResult.Empty,
        };
    }
}
