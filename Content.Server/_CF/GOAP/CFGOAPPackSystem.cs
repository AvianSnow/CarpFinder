using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server.CF.GOAP;

/// <summary>
/// The pack on a brain's back: a kobold's, or a pet's saddlebags. Every brain reads it the same way, so stowing and
/// taking things out is two steps any creature can plan (<c>Stow</c>, <c>Retrieve</c>), and a tribe's chores use the
/// same calls. Nothing here spends actions: the steps do.
/// </summary>
public sealed partial class CFGOAPPackSystem : EntitySystem
{
    /// <summary>The slot a pack is worn in. Saddlebags go there on a pet too.</summary>
    public const string PackSlot = "back";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    /// <summary>The pack on its back, if it wears one that holds things.</summary>
    public bool TryGetPack(EntityUid uid, out Entity<StorageComponent> pack)
    {
        pack = default;
        if (!_inventory.TryGetSlotEntity(uid, PackSlot, out var worn) || !TryComp(worn.Value, out StorageComponent? storage))
            return false;

        pack = (worn.Value, storage);
        return true;
    }

    /// <summary>Something of this kind in its pack, the first found.</summary>
    public bool TryFindStowed(EntityUid uid, CFItemUse use, out EntityUid item)
    {
        item = default;
        if (use == CFItemUse.None || !TryGetPack(uid, out var pack))
            return false;

        foreach (var stowed in pack.Comp.Container.ContainedEntities)
        {
            if (!TryComp(stowed, out CFItemUseComponent? data) || (data.Uses & use) == 0)
                continue;

            item = stowed;
            return true;
        }

        return false;
    }

    /// <summary>Whether this fits in its pack now.</summary>
    public bool CanStow(EntityUid uid, EntityUid item)
    {
        return TryGetPack(uid, out var pack) && _storage.CanInsert(pack, item, out _, pack.Comp);
    }

    /// <summary>Puts this in its pack, from a hand or from the ground.</summary>
    public bool TryStow(EntityUid uid, EntityUid item)
    {
        return TryGetPack(uid, out var pack)
               && _storage.CanInsert(pack, item, out _, pack.Comp)
               && _storage.Insert(pack, item, out _, user: uid, storageComp: pack.Comp, playSound: false);
    }

    /// <summary>
    /// Something it holds that is worth keeping and that it is not using: a coin, treasure, an alchemical item, or a
    /// healing item while it is not <paramref name="hurt"/>. Never a weapon or a shield, which it fights with.
    /// </summary>
    public bool IsSpare(EntityUid item, bool hurt)
    {
        if (!HasComp<ItemComponent>(item) || IsArm(item))
            return false;

        if (TryComp(item, out CFItemUseComponent? data) && (data.Uses & CFItemUse.Heals) != 0)
            return !hurt;

        return HasComp<CFCoinComponent>(item)
               || HasComp<CFAlchemicalItemComponent>(item)
               || TryComp(item, out CFItemPriceComponent? price) && price.FullResale;
    }

    /// <summary>A spare thing in its hands that its pack has room for.</summary>
    public bool TryFindSpare(EntityUid uid, bool hurt, out EntityUid item)
    {
        item = default;
        if (!TryGetPack(uid, out var pack))
            return false;

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!IsSpare(held, hurt) || !_storage.CanInsert(pack, held, out _, pack.Comp))
                continue;

            item = held;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Makes a hand free: a spare thing goes in the pack first, then anything else that is not a weapon or a shield,
    /// then a weapon that is not in the active hand. With the pack full, <paramref name="dropIfFull"/> lets go of what
    /// is not a weapon or a shield. <paramref name="keep"/> is never put away.
    /// </summary>
    public bool TryFreeHand(EntityUid uid, EntityUid? keep = null, bool dropIfFull = false)
    {
        if (_hands.CountFreeHands(uid) > 0)
            return true;

        var active = _hands.GetActiveItem(uid);
        EntityUid? spare = null;
        EntityUid? plain = null;
        EntityUid? offhandArm = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (held == keep || !HasComp<ItemComponent>(held))
                continue;

            if (IsSpare(held, hurt: false))
                spare ??= held;
            else if (!IsArm(held))
                plain ??= held;
            else if (held != active)
                offhandArm ??= held;
        }

        foreach (var candidate in new[] { spare, plain, offhandArm })
        {
            if (candidate is { } item && TryStow(uid, item))
                return true;
        }

        if (!dropIfFull)
            return false;

        foreach (var candidate in new[] { spare, plain })
        {
            if (candidate is { } item && _hands.TryDrop(uid, item, checkActionBlocker: false))
                return true;
        }

        return false;
    }

    /// <summary>Takes this out of its pack into a hand, freeing one first if it has to.</summary>
    public bool TryRetrieve(EntityUid uid, EntityUid item)
    {
        if (!TryGetPack(uid, out var pack) || !pack.Comp.Container.Contains(item))
            return false;

        if (!TryFreeHand(uid, dropIfFull: true))
            return false;

        return _hands.TryPickupAnyHand(uid, item, checkActionBlocker: false);
    }

    /// <summary>A weapon or a shield: what it fights with, which is never stowed as spare or dropped to make room.</summary>
    private bool IsArm(EntityUid item)
    {
        return HasComp<CFWeaponComponent>(item)
               || HasComp<CFShieldComponent>(item)
               || TryComp(item, out CFItemUseComponent? data) && (data.Uses & CFItemUse.Weapon) != 0;
    }
}
