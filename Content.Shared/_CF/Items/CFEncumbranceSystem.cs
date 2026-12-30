using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Items;

/// <summary>
/// Adds up the Bulk a creature carries (hands, worn items, and everything inside them),
/// marks it encumbered, and refuses pickups past its maximum.
/// </summary>
public sealed partial class CFEncumbranceSystem : EntitySystem
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>The inventory slots a weapon or shield can be holstered in. CP14's neck sprites are back sheaths.</summary>
    public static readonly string[] HolsterSlots = { "belt", "back", "neck" };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        // Every combatant carries things. The component is added the first time it is counted.
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFCombatantComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var comp = EnsureComp<CFEncumbranceComponent>(uid);
            if (comp.NextCheck > now)
                continue;

            comp.NextCheck = now + CheckInterval;
            Refresh((uid, comp));
        }
    }

    /// <summary>Recounts the creature's Bulk now. Call after a large change, such as a loadout.</summary>
    public void Refresh(Entity<CFEncumbranceComponent> ent)
    {
        var tenths = CarriedTenths(ent);
        var encumbered = CFBulk.IsEncumbered(tenths, Strength(ent));
        if (tenths == ent.Comp.CarriedTenths && encumbered == ent.Comp.Encumbered)
            return;

        var changed = encumbered != ent.Comp.Encumbered;
        ent.Comp.CarriedTenths = tenths;
        ent.Comp.Encumbered = encumbered;
        Dirty(ent);

        if (!changed)
            return;

        _speed.RefreshMovementSpeedModifiers(ent.Owner);
        _popup.PopupEntity(Loc.GetString(encumbered ? "cf-bulk-encumbered" : "cf-bulk-unencumbered"), ent, ent);
    }

    public bool IsEncumbered(EntityUid uid)
    {
        return TryComp(uid, out CFEncumbranceComponent? comp) && comp.Encumbered;
    }

    /// <summary>The Bulk of one item, not counting what is inside it.</summary>
    public int ItemTenths(EntityUid item)
    {
        // Stock fills a hand that is busy with a placeholder: the second hand on a two-handed weapon, a hand that
        // pulls. It is nothing carried. Its SS14 size is Ginormous, which counted as 3 Bulk for every wield.
        if (HasComp<VirtualItemComponent>(item))
            return 0;

        if (EntityManager.System<CFConditionSystem>().Petrified(item))
        {
            return EntityManager.System<CFSizeSystem>().Size(item) switch
            {
                CFSize.Tiny => 20,
                CFSize.Small => 60,
                CFSize.Large => 240,
                CFSize.Huge => 480,
                CFSize.Gargantuan => 960,
                _ => 120,
            };
        }

        if (CompOrNull<Content.Shared.CF.Alchemy.CFOiledComponent>(item)?.Weightless == true)
            return 0;

        if (TryComp(item, out CFBulkComponent? bulk))
            return CFBulk.ToTenths(bulk.Bulk);

        return TryComp(item, out ItemComponent? stock) ? CFBulk.FromItemSize(stock.Size.Id) : 0;
    }

    /// <summary>
    /// Everything in the creature's hands and inventory slots, and inside those, in tenths of Bulk. A holstered weapon or
    /// shield counts half (<see cref="IsHolstered"/>).
    /// </summary>
    public int CarriedTenths(EntityUid uid)
    {
        var total = 0;
        var regiment = CompOrNull<Content.Shared.CF.Combat.CFCombatOptionsComponent>(uid)?.ArmorRegimentTraining == true;
        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            var own = ItemTenths(item);

            // Armor Regiment Training: heavy armor is 1 Bulk lighter.
            if (regiment && TryComp(item, out Content.Shared.CF.Combat.CFArmorComponent? armor) && armor.Category == Content.Shared.CF.Combat.CFArmorCategory.Heavy)
                own = Math.Max(0, own - 10);

            total += (IsHolstered(uid, item) ? HolsteredTenths(own) : own) + ContentsTenths(item);
        }

        return total;
    }

    /// <summary>
    /// A weapon or shield worn in a holster slot (belt, back or neck) on <paramref name="wearer"/>. Being strapped down,
    /// it counts half its Bulk. This is CarpFinder's rule, not PF2e's, to make carrying gear less of a chore.
    /// </summary>
    public bool IsHolstered(EntityUid wearer, EntityUid item)
    {
        if (!HasComp<CFWeaponComponent>(item)
            || !_containers.TryGetContainingContainer((item, null, null), out var container)
            || container.Owner != wearer)
            return false;

        return Array.IndexOf(HolsterSlots, container.ID) >= 0;
    }

    /// <summary>Half, rounded up, so a light item stays light rather than weighing nothing.</summary>
    public static int HolsteredTenths(int tenths)
    {
        return (tenths + 1) / 2;
    }

    public int ItemAndContentsTenths(EntityUid item)
    {
        return ItemTenths(item) + ContentsTenths(item);
    }

    /// <summary>The Bulk of what is inside an extradimensional space, which the item itself does not count.</summary>
    public int InsideTenths(Entity<CFExtradimensionalComponent> space)
    {
        var total = 0;
        foreach (var container in _containers.GetAllContainers(space))
        {
            foreach (var inner in container.ContainedEntities)
            {
                total += ItemAndContentsTenths(inner);
            }
        }

        return total;
    }

    private int ContentsTenths(EntityUid item)
    {
        var total = 0;
        // What is in another space weighs nothing here.
        if (HasComp<CFExtradimensionalComponent>(item) || !TryComp(item, out ContainerManagerComponent? manager))
            return total;

        foreach (var container in _containers.GetAllContainers(item, manager))
        {
            foreach (var inner in container.ContainedEntities)
            {
                total += ItemAndContentsTenths(inner);
            }
        }

        return total;
    }

    [SubscribeLocalEvent]
    private void OnPickupAttempt(EntityUid uid, CFEncumbranceComponent comp, PickupAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var after = comp.CarriedTenths + ItemAndContentsTenths(args.Item);
        if (!CFBulk.IsOverMaximum(after, Strength(uid)))
            return;

        args.Cancel();
        if (args.ShowPopup && _timing.IsFirstTimePredicted)
            _popup.PopupEntity(Loc.GetString("cf-bulk-too-heavy"), uid, uid);
    }

    /// <summary>The Strength the Bulk limits are worked out from. Hefty Hauler raises both limits by the same 2.</summary>
    public int Strength(EntityUid uid)
    {
        var strength = TryComp(uid, out CFAbilityScoreComponent? abilities) ? abilities.GetModifier(CFAbility.Strength) : 0;
        strength += _bonuses.Total(uid, CFBonusStat.BulkLimit);
        if (!TryComp(uid, out CFCombatOptionsComponent? options))
            return strength;

        if (options.HeftyHauler)
            strength += 2;

        // Adrenaline Rush: more while raging.
        return options.Raging ? strength + options.RageBulk : strength;
    }
}
