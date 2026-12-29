using Content.Shared.Actions.Events;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Content.Shared.Wieldable.Components;

namespace Content.Shared.CF.Classes;

public enum CFImplementKind : byte
{
    Amulet,
    Bell,
    Censer,
    Chalice,
    Lantern,
    Mirror,
    Regalia,
    Shield,
    Tome,
    Wand,
    Weapon,
}

/// <summary>An item a Thaumaturge channels power through. See <see cref="CFImplementSystem"/>.</summary>
[RegisterComponent]
public sealed partial class CFImplementComponent : Component
{
    [DataField(required: true)]
    public CFImplementKind Kind;
}

/// <summary>An action that cannot be used without this kind of implement in hand.</summary>
[RegisterComponent]
public sealed partial class CFNeedsImplementComponent : Component
{
    [DataField(required: true)]
    public CFImplementKind Kind;
}

/// <summary>
/// Answers which implements a Thaumaturge has on their person: in a hand, worn in any inventory slot, or attached to
/// something held or worn. What is inside a bag does not count. This is CarpFinder's rule, not PF2e's. A weapon
/// implement is not one item: any one-handed weapon held counts.
/// </summary>
public sealed partial class CFImplementSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFChaliceSystem _chalice = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>The container on a weapon, shield or armor that holds an attached implement.</summary>
    public const string ContainerId = "cf-implement";

    /// <summary>Everything in hand or worn, and what is attached to any of it.</summary>
    public IEnumerable<EntityUid> OnPerson(EntityUid user)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(user))
        {
            yield return item;

            if (!_containers.TryGetContainer(item, ContainerId, out var container))
                continue;

            foreach (var attached in container.ContainedEntities)
            {
                yield return attached;
            }
        }
    }

    public bool HoldsImplement(EntityUid user)
    {
        var weapon = CompOrNull<CFCombatOptionsComponent>(user)?.WeaponImplement == true;
        foreach (var item in OnPerson(user))
        {
            if (HasComp<CFImplementComponent>(item))
                return true;
        }

        if (!weapon)
            return false;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (IsOneHandedWeapon(held))
                return true;
        }

        return false;
    }

    public bool IsHolding(EntityUid user, CFImplementKind kind)
    {
        var weaponCounts = kind == CFImplementKind.Weapon && CompOrNull<CFCombatOptionsComponent>(user)?.WeaponImplement == true;
        foreach (var item in OnPerson(user))
        {
            if (TryComp(item, out CFImplementComponent? implement) && implement.Kind == kind)
                return true;
        }

        if (!weaponCounts)
            return false;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (IsOneHandedWeapon(held))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Implement's Empowerment needs an implement on the person, and nothing else in either hand but one one-handed weapon.
    /// </summary>
    public bool Empowers(EntityUid user)
    {
        var weaponCounts = CompOrNull<CFCombatOptionsComponent>(user)?.WeaponImplement == true;
        var implement = false;
        var weapon = false;
        foreach (var item in OnPerson(user))
        {
            implement |= HasComp<CFImplementComponent>(item);
        }

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<CFImplementComponent>(held))
                continue;

            if (weapon || !IsOneHandedWeapon(held))
                return false;

            weapon = true;
            implement |= weaponCounts;
        }

        return implement;
    }

    private bool IsOneHandedWeapon(EntityUid item)
    {
        return TryComp(item, out CFWeaponComponent? weapon)
               && weapon.Hands != CFWeaponHands.Two
               && CompOrNull<WieldableComponent>(item)?.Wielded != true;
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFNeedsImplementComponent> ent, ref ActionAttemptEvent args)
    {
        if (ent.Comp.Kind == CFImplementKind.Chalice && !_chalice.Ready(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-chalice-wait");
            return;
        }

        if (IsHolding(args.User, ent.Comp.Kind))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-implement-needed");
    }
}
