using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Shared.CF.Companions;

public sealed partial class CFCompanionSupportSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private InventorySystem _inventory = default!;

    [SubscribeLocalEvent]
    private void OnTarget(Entity<CFCompanionSupportActionComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (!_net.IsServer || args.Handled || !TryComp(user, out CFCompanionSupportComponent? support)
            || support.Benefit.Aid != ent.Comp.TargetAid || !CanSupport(user, support)
            || support.Until > _timing.CurTime || !_actions.CanAffordActions(support.Pet, 1))
            return;

        var pet = support.Pet;
        switch (ent.Comp.TargetAid)
        {
            case CFSupportAid.Spit:
                if (target == user || target == pet || !HasComp<CFCombatantComponent>(target) || !_mobs.IsAlive(target)
                    || _conditions.CannotActHostile(user) || _conditions.CannotActHostile(pet)
                    || !InRange(pet, target, 10))
                    return;

                if (EntityManager.System<CFStrikeSystem>().RangedUnarmedHit(pet, target, 10))
                    _conditions.ApplyCondition(target, CFConditionKind.Dazzled, 1, 6f, pet, 0);
                break;
            case CFSupportAid.Fetch:
                if (!TryFetch(user, pet, target))
                    return;
                break;
            default:
                return;
        }

        _actions.TrySpendActions(pet, 1);
        support.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        args.Handled = true;
    }

    private bool InRange(EntityUid pet, EntityUid target, int feet)
    {
        // Printed ranges are measured between tile centers. Stock interaction also counts both bodies' radii.
        var range = feet / CFMelee.FeetPerTile;
        var from = _transform.GetMapCoordinates(pet);
        var to = _transform.GetMapCoordinates(target);
        return from.MapId == to.MapId && (to.Position - from.Position).LengthSquared() <= range * range
            && _interaction.InRangeUnobstructed(pet, target, range);
    }

    private bool TryFetch(EntityUid user, EntityUid pet, EntityUid item)
    {
        // Both the loose object and the recipient must be within reach of the pseudopod.
        if (!HasComp<ItemComponent>(item) || HasComp<MobStateComponent>(item) || Transform(item).Anchored
            || _containers.IsEntityInContainer(item) || !InRange(pet, item, 15)
            || !InRange(pet, user, 15) || !_blocker.CanPickup(user, item))
            return false;

        if (_hands.CountFreeHands(user) > 0)
            return _hands.TryPickupAnyHand(user, item);

        _transform.SetMapCoordinates(item, _transform.GetMapCoordinates(user));
        return true;
    }

    public void AddDrawVerbs(Entity<CFCompanionComponent> ent, GetVerbsEvent<EquipmentVerb> args)
    {
        var user = args.User;
        var pet = ent.Owner;
        if (!TryComp(user, out CFCompanionSupportComponent? support) || support.Pet != pet
            || support.Benefit.Aid != CFSupportAid.Draw || !_net.IsServer)
            return;

        foreach (var item in CarriedItems(pet))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("cf-pet-draw", ("item", Name(item))),
                Act = () => TryDraw(user, pet, item),
            });
        }
    }

    private IEnumerable<EntityUid> CarriedItems(EntityUid pet)
    {
        foreach (var held in _hands.EnumerateHeld(pet))
        {
            if (HasComp<ItemComponent>(held))
                yield return held;
        }

        if (!_inventory.TryGetSlotEntity(pet, "back", out var bags)
            || !HasComp<CFSaddlebagsComponent>(bags) || !TryComp(bags, out StorageComponent? storage))
            yield break;

        foreach (var item in storage.StoredItems.Keys)
            yield return item;
    }

    public bool TryDraw(EntityUid user, EntityUid pet, EntityUid item)
    {
        if (!_net.IsServer || !TryComp(user, out CFCompanionSupportComponent? support) || support.Pet != pet
            || support.Benefit.Aid != CFSupportAid.Draw || !CanSupport(user, support)
            || support.Until > _timing.CurTime || !_interaction.InRangeUnobstructed(user, pet)
            || !_blocker.CanInteract(user, pet) || !_actions.CanAffordActions(user, 1) || !_actions.CanAffordActions(pet, 1)
            || !CarriedItems(pet).Contains(item) || !_hands.TryPickupAnyHand(user, item))
            return false;

        _actions.TrySpendActions(user, 1);
        _actions.TrySpendActions(pet, 1);
        support.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        return true;
    }
}
