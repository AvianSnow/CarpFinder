using System.Linq;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Classes;

public enum CFKitKind : byte
{
    Alchemy,
    Sciences,
    Talismans,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFPreparationKitComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public CFKitKind Kind;

    [DataField(required: true), AutoNetworkedField]
    public List<EntProtoId> Recipes = new();

    [DataField, AutoNetworkedField]
    public int Used;

    [DataField]
    public List<EntityUid> Temporary = new();
}

[RegisterComponent]
public sealed partial class CFTemporaryTalismanComponent : Component
{
    [DataField(required: true)]
    public List<CFEffect> Effects = new();
}

public sealed partial class CFPreparationKitSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    public int Limit(EntityUid user, CFKitKind kind)
    {
        if (kind == CFKitKind.Talismans)
            return 2;

        return Math.Max(1, CompOrNull<CFAbilityScoreComponent>(user)?.GetModifier(CFAbility.Intelligence) ?? 0);
    }

    public void Prepare(EntityUid user, CFKitKind kind, List<byte> batch)
    {
        if (!_net.IsServer || !TryComp(user, out CFPreparationKitComponent? kit) || kind != kit.Kind
            || batch.Count == 0 || batch.Count > Limit(user, kind) - kit.Used
            || batch.Any(id => id >= kit.Recipes.Count))
            return;

        if (kind == CFKitKind.Sciences && !_actions.TrySpendActions(user, batch.Count))
            return;

        foreach (var id in batch)
        {
            var proto = kit.Recipes[id];
            if (kind == CFKitKind.Sciences)
                EntityManager.System<CFQuickAlchemySystem>().Make(user, proto, 6f, false);
            else
            {
                var item = SpawnAttachedTo(proto, Transform(user).Coordinates);
                kit.Temporary.Add(item);
                _hands.TryPickupAnyHand(user, item, animate: false);
            }
        }

        kit.Used += batch.Count;
        Dirty(user, kit);
    }

    public void Restore(EntityUid user)
    {
        if (!_net.IsServer || !TryComp(user, out CFPreparationKitComponent? kit))
            return;

        foreach (var item in kit.Temporary)
        {
            if (Exists(item))
                QueueDel(item);
        }

        kit.Temporary.Clear();
        kit.Used = 0;
        Dirty(user, kit);
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<CFTemporaryTalismanComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer || TerminatingOrDeleted(ent.Owner) || !_actions.TrySpendActions(args.User, 1))
            return;

        _effects.Run(ent.Comp.Effects, new CFEffectArgs { User = args.User, Target = args.User, Source = ent.Owner });
        Del(ent.Owner);
    }
}
