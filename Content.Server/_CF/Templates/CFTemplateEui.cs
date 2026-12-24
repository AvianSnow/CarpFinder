using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Templates;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Templates;

/// <summary>
/// The GM's template window for one creature. Every message is checked for the Admin flag and every change written
/// to the admin log. It closes when the creature is gone or the GM loses the flag.
/// </summary>
public sealed partial class CFTemplateEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISharedAdminLogManager _log = default!;

    private readonly CFMonsterTemplateSystem _templates;

    public EntityUid Creature { get; }

    public CFTemplateEui(EntityUid creature)
    {
        IoCManager.InjectDependencies(this);
        _templates = _entities.System<CFMonsterTemplateSystem>();
        Creature = creature;
    }

    public override void Opened()
    {
        base.Opened();
        _admins.OnPermsChanged += OnPermsChanged;
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _admins.OnPermsChanged -= OnPermsChanged;
    }

    public override EuiStateBase GetNewState()
    {
        var rows = new List<CFTemplateRow>();
        var on = _templates.Of(Creature);
        foreach (var template in _prototypes.EnumeratePrototypes<CFMonsterTemplatePrototype>()
                     .Where(t => !t.ID.Contains("Test"))
                     .OrderBy(t => t.Adjustment == CFTemplateAdjustment.None)
                     .ThenBy(t => Loc.GetString(t.Name)))
        {
            var has = on.Contains(template.ID);
            string? refusal = null;
            if (!has && !_templates.Fits(Creature, template.ID, out var reason))
                refusal = Loc.GetString(reason ?? "cf-template-refuse-unknown");

            rows.Add(new CFTemplateRow(template.ID, Loc.GetString(template.Name), Loc.GetString(template.Description), has, refusal));
        }

        var name = _entities.TryGetComponent(Creature, out MetaDataComponent? meta) ? meta.EntityName : string.Empty;
        var combat = _entities.GetComponentOrNull<CFCombatantComponent>(Creature);
        var summary = combat == null ? string.Empty : Loc.GetString("cf-template-summary",
            ("ac", combat.ArmorClass), ("hp", combat.CurrentHp), ("max", combat.MaxHp),
            ("fort", combat.PrintedFortitude ?? 0), ("ref", combat.PrintedReflex ?? 0), ("will", combat.PrintedWill ?? 0));
        return new CFTemplateEuiState(_entities.GetNetEntity(Creature), name, combat?.Level ?? 0, rows, summary);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (!_admins.HasAdminFlag(Player, AdminFlags.Admin))
        {
            Close();
            return;
        }

        if (_entities.Deleted(Creature))
        {
            Close();
            return;
        }

        if (msg is not CFTemplateSetMessage set || !_prototypes.HasIndex<CFMonsterTemplatePrototype>(set.Id))
            return;

        var list = new List<ProtoId<CFMonsterTemplatePrototype>>(_templates.Of(Creature));
        if (set.On)
        {
            if (!list.Contains(set.Id))
                list.Add(set.Id);
        }
        else
        {
            list.Remove(set.Id);
        }

        if (_templates.Set(Creature, list))
        {
            var now = string.Join(", ", _templates.Of(Creature).Select(t => t.Id));
            _log.Add(LogType.Action, LogImpact.Medium,
                $"{Player:player} set the templates of {_entities.ToPrettyString(Creature):target} to [{now}]");
        }

        StateDirty();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admins.HasAdminFlag(Player, AdminFlags.Admin))
            Close();
    }
}
