// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), their Scent system, with permission.

using Content.Shared.Actions;

namespace Content.Shared.CF.Scent;

/// <summary>
/// The Sniff action of a <see cref="CFSmellerComponent"/>. The server lays the trail (<c>CFScentServerSystem</c>) and the
/// client draws it (<c>CFScentClientSystem</c>). An abstract base, so each side subscribes once.
/// </summary>
public abstract partial class CFSharedScentSystem : EntitySystem
{
    [Dependency] protected SharedActionsSystem Actions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CFSmellerComponent, MapInitEvent>(OnSmellerMapInit);
        SubscribeLocalEvent<CFSmellerComponent, ComponentShutdown>(OnSmellerShutdown);
        SubscribeLocalEvent<CFSmellerComponent, CFToggleSniffActionEvent>(OnToggleSniff);
    }

    /// <summary>
    /// On map init, not component init: actions can only be added to an entity that has been map-initialized.
    /// A smeller given later (a Rage, a grant) still gets this, as the engine raises it for a late component.
    /// </summary>
    private void OnSmellerMapInit(Entity<CFSmellerComponent> ent, ref MapInitEvent args)
    {
        Actions.AddAction(ent.Owner, ref ent.Comp.ToggleActionEntity, ent.Comp.ToggleAction);
    }

    protected virtual void OnSmellerShutdown(Entity<CFSmellerComponent> ent, ref ComponentShutdown args)
    {
        Actions.RemoveAction(ent.Owner, ent.Comp.ToggleActionEntity);
    }

    private void OnToggleSniff(Entity<CFSmellerComponent> ent, ref CFToggleSniffActionEvent args)
    {
        if (args.Handled)
            return;

        SetSniffing(ent, !ent.Comp.Sniffing);
        args.Handled = true;
    }

    /// <summary>Turns scent sight on or off. Free: smelling costs nothing in PF2e.</summary>
    public virtual void SetSniffing(Entity<CFSmellerComponent> ent, bool sniffing)
    {
        if (ent.Comp.Sniffing == sniffing)
            return;

        ent.Comp.Sniffing = sniffing;
        Actions.SetToggled(ent.Comp.ToggleActionEntity, sniffing);
        Dirty(ent);
    }
}

public sealed partial class CFToggleSniffActionEvent : InstantActionEvent;
