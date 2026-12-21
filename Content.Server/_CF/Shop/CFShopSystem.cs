using System.Numerics;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Shop;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Shop;

/// <summary>
/// Spawns accepted shop lines onto the player: an empty hand, then the backpack, then the ground nearby. A merchant
/// standing by a guild buy pallet gets them on the pallet instead. Paid from the wallet.
/// </summary>
public sealed partial class CFShopSystem : EntitySystem
{
    private const int MaxItems = 100;
    private const string BackSlot = "back";

    /// <summary>Where bought gear is hung when the hands are full. The back is left for the adventurer's kit.</summary>
    private static readonly string[] WearSlots = { "belt", "neck", "suitstorage", "pocket1", "pocket2" };

    /// <summary>How close a merchant has to stand to a buy pallet for their orders to land on it.</summary>
    private const float BuyPalletRange = 2f;

    private static readonly Vector2[] DropOffsets =
    {
        new(0.6f, 0f),
        new(-0.6f, 0f),
        new(0f, 0.6f),
        new(0f, -0.6f),
        new(0.6f, 0.6f),
        new(-0.6f, 0.6f),
        new(0.6f, -0.6f),
        new(-0.6f, -0.6f),
    };

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFCoinSystem _coins = default!;

    private int _drop;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<CFShopPurchaseEvent>(OnPurchase);
    }

    private void OnPurchase(CFShopPurchaseEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            Purchase(user, ev);
    }

    /// <summary>Buys the accepted lines. Only characters with shop access can.</summary>
    public void Purchase(EntityUid user, CFShopPurchaseEvent ev)
    {
        if (!HasComp<CFShopAccessComponent>(user))
            return;

        Buy(user, ev.Lines, 100, BuyPalletNear(user));
    }

    /// <summary>
    /// Buys the lines at <paramref name="percent"/> of their price, from the user's wallet. They land on
    /// <paramref name="pallet"/> when there is one, otherwise on the user. How many items were bought, 0 when the
    /// wallet was short or nothing could be.
    /// </summary>
    public int Buy(EntityUid user, List<CFShopPurchaseLine> lines, int percent, EntityUid? pallet = null)
    {
        var plan = new List<(string Prototype, int Count)>();
        var total = 0;
        var remaining = MaxItems;
        foreach (var line in lines)
        {
            if (remaining <= 0)
                break;

            if (!IsShopItem(line.Prototype))
                continue;

            if (!_prototypes.TryIndex<EntityPrototype>(line.Prototype, out var proto))
                continue;

            var unit = CFCoins.EntityPrice(proto);
            if (unit <= 0)
                continue;

            unit = CFCoins.Markup(unit, percent);

            var count = Math.Clamp(line.Quantity, 1, remaining);
            total += unit * count;
            plan.Add((line.Prototype, count));
            remaining -= count;
        }

        if (plan.Count == 0)
            return 0;

        if (!_coins.TrySpend(user, total))
        {
            _popup.PopupEntity(Loc.GetString("cf-shop-short"), user, user);
            return 0;
        }

        var given = 0;
        foreach (var (prototype, count) in plan)
        {
            for (var i = 0; i < count; i++)
            {
                if (pallet != null)
                    SpawnAttachedTo(prototype, Transform(pallet.Value).Coordinates);
                else
                    GiveOne(user, prototype);
            }

            given += count;
        }

        if (given > 0)
        {
            var message = pallet != null ? "cf-shop-bought-pallet" : "cf-shop-bought";
            _popup.PopupEntity(Loc.GetString(message, ("count", given)), user, user);
        }

        return given;
    }

    /// <summary>A Merchants' Guild buy pallet within reach of the user, where orders are delivered.</summary>
    public EntityUid? BuyPalletNear(EntityUid user)
    {
        foreach (var pallet in _lookup.GetEntitiesInRange<CFGuildPalletComponent>(Transform(user).Coordinates, BuyPalletRange))
        {
            if (pallet.Comp.Kind == CFGuildPalletKind.Buy)
                return pallet;
        }

        return null;
    }

    private bool IsShopItem(string id)
    {
        if (id.Length == 0 || !id.StartsWith("CF", StringComparison.Ordinal))
            return false;

        if (!_prototypes.TryIndex<EntityPrototype>(id, out var proto) || proto.Abstract)
            return false;

        return proto.TryComp<ItemComponent>(out _, Factory) && !CFCoins.LootOnly(proto, Factory);
    }

    /// <summary>Spawns one item and hands it over as <see cref="Give"/> does.</summary>
    public void GiveOne(EntityUid user, string prototype, bool wear = false)
    {
        Give(user, SpawnAttachedTo(prototype, Transform(user).Coordinates), wear);
    }

    /// <summary>
    /// Puts an existing item into an empty hand, else the backpack, else on the ground nearby. With
    /// <paramref name="wear"/>, as for gear bought before the round, a worn slot that takes it is tried before the bag:
    /// a sword does not fit in a backpack, and it does hang from a belt.
    /// </summary>
    public void Give(EntityUid user, EntityUid spawned, bool wear = false)
    {
        if (TryPutInHand(user, spawned))
            return;

        if (wear && TryWear(user, spawned))
            return;

        if (TryInsertBag(user, spawned))
            return;

        var offset = DropOffsets[_drop % DropOffsets.Length];
        _drop++;
        _transform.SetCoordinates(spawned, Transform(user).Coordinates.Offset(offset));
    }

    /// <summary>
    /// Bought gear is handed out loadout by loadout, weapons first, so a sword and a bow can fill both hands before the
    /// shield comes, which then hangs on the neck where the HUD does not show it. Someone carrying a shield holds it, in
    /// the hand that does not hold a one-handed melee weapon; what that hand held is worn or packed instead. A hand on a
    /// two-handed weapon is left alone.
    /// </summary>
    public void HoldShield(EntityUid user)
    {
        if (!TryComp(user, out HandsComponent? hands))
            return;

        string? free = null;
        string? ranged = null;
        string? other = null;
        string? secondMelee = null;
        var melee = 0;
        foreach (var hand in _hands.EnumerateHands((user, hands)))
        {
            if (!_hands.TryGetHeldItem((user, hands), hand, out var held))
            {
                free ??= hand;
                continue;
            }

            if (HasComp<CFShieldComponent>(held))
                return;

            if (TryComp(held, out CFWeaponComponent? weapon) && weapon.Hands == CFWeaponHands.Two)
                return;

            if (HasComp<CFMeleeWeaponComponent>(held) && !HasComp<CFRangedWeaponComponent>(held))
            {
                if (++melee > 1)
                    secondMelee ??= hand;
            }
            else if (HasComp<CFRangedWeaponComponent>(held))
            {
                ranged ??= hand;
            }
            else
            {
                other ??= hand;
            }
        }

        var target = free ?? ranged ?? other ?? secondMelee;
        if (target == null || FindCarriedShield(user) is not { } shield)
            return;

        // Off the neck or out of the bag first, so the slot it leaves is there for what the hand gives up.
        if (shield.Slot is { } slot)
            _inventory.TryUnequip(user, slot, silent: true, force: true);

        EntityUid? displaced = null;
        if (_hands.TryGetHeldItem((user, hands), target, out var current))
        {
            displaced = current;
            _hands.TryDrop((user, hands), target, checkActionBlocker: false, doDropInteraction: false);
        }

        if (!_hands.TryPickup(user, shield.Item, target, checkActionBlocker: false, handsComp: hands))
        {
            Give(user, shield.Item, wear: true);
            if (displaced is { } back)
                _hands.TryPickup(user, back, target, checkActionBlocker: false, handsComp: hands);
            return;
        }

        if (displaced is { } item)
            Give(user, item, wear: true);
    }

    /// <summary>A shield worn in a slot (Slot set) or packed in the bag (Slot null).</summary>
    private (EntityUid Item, string? Slot)? FindCarriedShield(EntityUid user)
    {
        foreach (var slot in WearSlots)
        {
            if (_inventory.TryGetSlotEntity(user, slot, out var worn) && HasComp<CFShieldComponent>(worn))
                return (worn.Value, slot);
        }

        if (_inventory.TryGetSlotEntity(user, BackSlot, out var back))
        {
            if (HasComp<CFShieldComponent>(back))
                return (back.Value, BackSlot);

            if (TryComp(back.Value, out StorageComponent? storage))
            {
                foreach (var packed in storage.Container.ContainedEntities)
                {
                    if (HasComp<CFShieldComponent>(packed))
                        return (packed, null);
                }
            }
        }

        return null;
    }

    private bool TryPutInHand(EntityUid user, EntityUid item)
    {
        if (!TryComp(user, out HandsComponent? hands))
            return false;

        foreach (var hand in _hands.EnumerateHands((user, hands)))
        {
            if (_hands.TryGetHeldItem((user, hands), hand, out _))
                continue;

            if (_hands.TryPickup(user, item, hand, checkActionBlocker: false, handsComp: hands))
                return true;
        }

        return false;
    }

    private bool TryWear(EntityUid user, EntityUid item)
    {
        foreach (var slot in WearSlots)
        {
            if (_inventory.TryEquip(user, item, slot, silent: true))
                return true;
        }

        return false;
    }

    private bool TryInsertBag(EntityUid user, EntityUid item)
    {
        if (!_inventory.TryGetSlotEntity(user, BackSlot, out var bag) || bag == null)
            return false;

        if (!TryComp(bag.Value, out StorageComponent? storage))
            return false;

        if (!_storage.CanInsert(bag.Value, item, out _, storage))
            return false;

        return _storage.Insert(bag.Value, item, out _, user, storage, playSound: false);
    }
}
