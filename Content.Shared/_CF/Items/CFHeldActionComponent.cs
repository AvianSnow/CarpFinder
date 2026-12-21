using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Items;

/// <summary>Grant the item's own action only while held. Its cooldown follows it between hands and owners.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFHeldActionComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Action;

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

public sealed partial class CFHeldActionSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnGetActions(Entity<CFHeldActionComponent> ent, ref GetItemActionsEvent args)
    {
        if (!args.InHands)
            return;

        args.AddAction(ref ent.Comp.ActionEntity, ent.Comp.Action);
        Dirty(ent);
    }
}
