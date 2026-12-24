using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CF.Templates;
using Content.Shared.Database;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server.CF.Templates;

/// <summary>
/// "Templates..." in the admin verbs of any monster, which opens <see cref="CFTemplateEui"/>. Only an admin sees it,
/// and only on a creature that can have templates.
/// </summary>
public sealed partial class CFTemplateVerbSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private CFMonsterTemplateSystem _templates = default!;

    // Broadcast, as stock's admin verbs are: CFCombatant's directed verbs already belong to CFManeuverSystem.
    [SubscribeLocalEvent]
    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (!TryComp(args.User, out ActorComponent? actor)
            || !_admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin)
            || !_templates.CanHaveTemplates(args.Target, out _))
            return;

        var session = actor.PlayerSession;
        var target = args.Target;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-template-verb"),
            Message = Loc.GetString("cf-template-verb-message"),
            Category = VerbCategory.Admin,
            Impact = LogImpact.Low,
            Act = () => _eui.OpenEui(new CFTemplateEui(target), session),
        });
    }
}
