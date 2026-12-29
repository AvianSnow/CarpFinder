using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared.CF.Classes;

/// <summary>A weapon, shield or armor with an implement fixed to it, or that has had one.</summary>
[RegisterComponent]
public sealed partial class CFImplementHostComponent : Component { }

/// <summary>
/// Fixes an implement to a weapon, shield or armor, one to each, so it works without a hand of its own
/// (<see cref="CFImplementSystem.OnPerson"/>). The warding shield is a shield and stays one.
/// </summary>
public sealed partial class CFImplementAttachSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;

    private bool CanAttach(EntityUid implement, EntityUid host)
    {
        return implement != host
               && TryComp(implement, out CFImplementComponent? comp) && comp.Kind != CFImplementKind.Shield
               && !HasComp<CFImplementComponent>(host)
               && (HasComp<CFWeaponComponent>(host) || HasComp<CFShieldComponent>(host) || HasComp<CFArmorComponent>(host))
               && Attached(host) == null;
    }

    public EntityUid? Attached(EntityUid host)
    {
        return _containers.TryGetContainer(host, CFImplementSystem.ContainerId, out var container)
               && container.ContainedEntities.Count > 0
            ? container.ContainedEntities[0]
            : null;
    }

    public bool TryAttach(EntityUid user, EntityUid implement, EntityUid host)
    {
        if (!_net.IsServer || !CanAttach(implement, host) || !_actions.TrySpendActions(user, 1))
            return false;

        EnsureComp<CFImplementHostComponent>(host);
        var slot = _containers.EnsureContainer<ContainerSlot>(host, CFImplementSystem.ContainerId);
        // A lantern fixed to a sword still has to shine.
        slot.OccludesLight = false;
        return _containers.Insert(implement, slot);
    }

    public bool TryDetach(EntityUid user, EntityUid host)
    {
        if (!_net.IsServer || Attached(host) is not { } implement
            || !_containers.TryGetContainer(host, CFImplementSystem.ContainerId, out var container)
            || !_actions.TrySpendActions(user, 1))
            return false;

        if (!_containers.Remove(implement, container))
            return false;

        _hands.PickupOrDrop(user, implement);
        return true;
    }

    // Offered on the target while the implement is the held item.
    [SubscribeLocalEvent]
    private void OnUtilityVerbs(Entity<CFImplementComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanAttach(ent, args.Target))
            return;

        var user = args.User;
        var target = args.Target;
        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("cf-implement-attach"),
            Act = () => TryAttach(user, ent, target),
        });
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFImplementHostComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Attached(ent) is not { } implement)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-implement-detach", ("implement", Name(implement))),
            Act = () => TryDetach(user, ent),
        });

        // A fixed implement cannot be clicked, so its own verbs (the bell's tone, the censer's smoke) show here.
        var own = new GetVerbsEvent<Verb>(user, implement, null, args.Hands, args.CanInteract,
            args.CanComplexInteract, args.CanAccess, new List<VerbCategory>());
        RaiseLocalEvent(implement, own, true);
        args.Verbs.UnionWith(own.Verbs);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFImplementHostComponent> ent, ref ExaminedEvent args)
    {
        if (Attached(ent) is { } implement)
            args.PushMarkup(Loc.GetString("cf-implement-attached", ("implement", Name(implement))));
    }

    [SubscribeLocalEvent]
    private void OnTerminating(Entity<CFImplementHostComponent> ent, ref EntityTerminatingEvent args)
    {
        // A host going with its map or its holder takes the implement with it: there is nowhere to drop it.
        if (_net.IsServer && !TerminatingOrDeleted(Transform(ent).ParentUid)
            && _containers.TryGetContainer(ent, CFImplementSystem.ContainerId, out var container))
            _containers.EmptyContainer(container, force: true);
    }
}
