using Content.Shared.CF.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Content.Shared.Wieldable;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>
/// An action that loads the held weapon from what the user carries. <see cref="CFReloadSystem"/> runs it. With
/// <see cref="Then"/> it is a slinger's reload: the basic action is paid for, and the reload comes free with it.
/// </summary>
[RegisterComponent]
public sealed partial class CFReloadActionComponent : Component
{
    [DataField]
    public CFBasicAction? Then;
}

/// <summary>
/// A weapon with reload 0 (a bow) that has just been shot. <see cref="CFReloadSystem"/> nocks the next round from what
/// <see cref="User"/> carries at <see cref="At"/>. Server only.
/// </summary>
[RegisterComponent]
public sealed partial class CFPendingNockComponent : Component
{
    [DataField]
    public EntityUid User;

    [DataField]
    public TimeSpan At;
}

/// <summary>
/// Loads a held bow, crossbow or firearm from carried ammunition. A shot costs 1 action. A weapon with reload 0 nocks its
/// next round by itself, for free, a moment after each shot. Anything with a reload is loaded by the player, with use in
/// hand (Z), the Reload alternative verb (Alt+Z) or by clicking it with a round, and that costs its reload in actions.
/// A reload that comes inside another action (a slinger's reload, Reloading Strike, a tactic) is free.
/// </summary>
public sealed partial class CFReloadSystem : EntitySystem
{
    private const string Slot = "projectiles";

    /// <summary>How soon a bow has its next arrow after a shot.</summary>
    private static readonly TimeSpan NockDelay = TimeSpan.FromSeconds(0.1);

    /// <summary>A bag in a bag is as deep as anyone reaches in a fight.</summary>
    private const int MaxDepth = 2;

    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private CFGunslingerSystem _gunslinger = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Loads the held weapon if it is empty.</summary>
    /// <param name="free">
    /// The reload comes inside another action, which has paid for it. Otherwise it costs the weapon's reload in actions.
    /// </param>
    /// <param name="needsHand">
    /// A one-handed weapon is loaded with the other hand, so that hand has to be empty, or holding the round. Reloading
    /// Strike does without, and so does Dual-Weapon Reload with a one-handed weapon there.
    /// </param>
    public bool TryReload(EntityUid user, bool free, bool needsHand = true)
    {
        if (!TryHeld(user, out var gun, out var ranged))
        {
            _popup.PopupEntity(Loc.GetString("cf-reload-no-weapon"), user, user);
            return false;
        }

        return TryLoad(user, (gun, ranged), free, needsHand, null);
    }

    /// <summary>Loads this weapon from what the user carries, or with <paramref name="round"/> when it is given.</summary>
    private bool TryLoad(EntityUid user, Entity<CFRangedWeaponComponent> gun, bool free, bool needsHand, EntityUid? round, bool quiet = false)
    {
        if (!_slots.TryGetSlot(gun.Owner, Slot, out var slot))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("cf-reload-no-weapon"), user, user);
            return false;
        }

        if (EntityManager.System<CFWeaponSystem>().BrokenMechanism(gun))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("cf-mechanism-needs-repair"), gun, user);
            return false;
        }

        // A jam is cleared first, for 1 action.
        if (!_gunslinger.TryClear(gun, user))
            return false;

        if (slot.HasItem)
            return true;

        if (needsHand && !HandFree(user, gun, slot))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("cf-reload-needs-hand"), user, user);
            return false;
        }

        if (round is not { } found || !Fits(found, slot))
        {
            if (!TryFindRound(user, slot, out found))
            {
                _popup.PopupEntity(Loc.GetString("cf-reload-no-ammo"), user, user);
                return false;
            }
        }

        var cost = free ? 0 : Math.Max(0, gun.Comp.Reload);
        if (!_pool.CanAffordActions(user, cost))
        {
            _pool.TrySpendActions(user, cost);
            return false;
        }

        // No user, so the insert is ours and not one that has to pay (OnInsertAttempt).
        if (!_slots.TryInsert(gun, slot, found, null))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("cf-reload-no-ammo"), user, user);
            return false;
        }

        if (cost > 0)
            _pool.TrySpendActions(user, cost, stealthy: true);

        return true;
    }

    /// <summary>
    /// A weapon with reload 0 has been shot, or had its round taken by a Strike action. Its next round is nocked shortly,
    /// for free, if <paramref name="user"/> still holds it then and carries one.
    /// </summary>
    public void ScheduleNock(EntityUid weapon, EntityUid user)
    {
        if (!_net.IsServer
            || !TryComp(weapon, out CFRangedWeaponComponent? ranged)
            || ranged.Reload > 0
            || !HasComp<ContainerAmmoProviderComponent>(weapon))
        {
            return;
        }

        var pending = EnsureComp<CFPendingNockComponent>(weapon);
        pending.User = user;
        pending.At = _timing.CurTime + NockDelay;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var done = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFPendingNockComponent, CFRangedWeaponComponent>();
        while (query.MoveNext(out var uid, out var pending, out var ranged))
        {
            if (now < pending.At)
                continue;

            done.Add(uid);
            var user = pending.User;
            if (!Exists(user) || !_hands.IsHolding(user, uid) || ranged.Jammed)
                continue;

            TryLoad(user, (uid, ranged), free: true, needsHand: true, round: null, quiet: true);
        }

        foreach (var uid in done)
        {
            RemComp<CFPendingNockComponent>(uid);
        }
    }

    /// <summary>Whether the user has a hand to load this weapon with. A two-handed one lends one of its own.</summary>
    private bool HandFree(EntityUid user, EntityUid gun, ItemSlot slot)
    {
        if (CompOrNull<CFWeaponComponent>(gun)?.Hands != CFWeaponHands.One)
            return true;

        var dual = CompOrNull<CFCombatOptionsComponent>(user)?.DualWeaponReload == true;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (held == gun || Fits(held, slot))
                continue;

            if (dual && TryComp(held, out CFWeaponComponent? other) && other.Hands == CFWeaponHands.One)
                continue;

            return false;
        }

        return true;
    }

    private bool TryHeld(EntityUid user, out EntityUid gun, out CFRangedWeaponComponent ranged)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp(held, out CFRangedWeaponComponent? shooter) && HasComp<ContainerAmmoProviderComponent>(held))
            {
                gun = held;
                ranged = shooter;
                return true;
            }
        }

        gun = default;
        ranged = default!;
        return false;
    }

    private bool TryFindRound(EntityUid user, ItemSlot slot, out EntityUid round)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (Fits(held, slot))
            {
                round = held;
                return true;
            }

            if (TryFindIn(held, slot, 1, out round))
                return true;
        }

        var worn = _inventory.GetSlotEnumerator(user);
        while (worn.MoveNext(out var container))
        {
            if (container.ContainedEntity is not { } item)
                continue;

            if (Fits(item, slot))
            {
                round = item;
                return true;
            }

            if (TryFindIn(item, slot, 1, out round))
                return true;
        }

        round = default;
        return false;
    }

    private bool TryFindIn(EntityUid item, ItemSlot slot, int depth, out EntityUid round)
    {
        round = default;
        if (depth > MaxDepth || !_containers.TryGetContainer(item, StorageComponent.ContainerId, out var storage))
            return false;

        foreach (var inside in storage.ContainedEntities)
        {
            if (Fits(inside, slot))
            {
                round = inside;
                return true;
            }

            if (TryFindIn(inside, slot, depth + 1, out round))
                return true;
        }

        return false;
    }

    private bool Fits(EntityUid item, ItemSlot slot)
    {
        return _whitelist.IsWhitelistPass(slot.Whitelist, item);
    }

    private void Perform(Entity<CFReloadActionComponent> ent, EntityUid user, EntityUid? target)
    {
        if (ent.Comp.Then is not { } then)
        {
            TryReload(user, free: false);
            return;
        }

        if (!_maneuvers.CanUse(user, then, target))
        {
            if (then == CFBasicAction.TakeCover)
                _popup.PopupEntity(Loc.GetString("cf-cover-nothing"), user, user);
            return;
        }

        _maneuvers.TryUse(user, then, target);
        TryReload(user, free: true);
    }

    /// <summary>Whether this is a weapon the player loads by hand, and it needs loading or clearing now.</summary>
    private bool NeedsLoading(Entity<CFRangedWeaponComponent> gun)
    {
        return gun.Comp.Reload > 0
            && _slots.TryGetSlot(gun.Owner, Slot, out var slot)
            && (gun.Comp.Jammed || !slot.HasItem);
    }

    /// <summary>
    /// Use in hand (Z) loads an empty crossbow or firearm, or clears a jam. A loaded one goes on to stock: a two-handed
    /// weapon is wielded.
    /// </summary>
    [SubscribeLocalEvent(before: [typeof(SharedWieldableSystem)])]
    private void OnUseInHand(Entity<CFRangedWeaponComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !NeedsLoading(ent))
            return;

        args.Handled = true;
        if (_net.IsServer)
            TryLoad(args.User, ent, free: false, needsHand: true, round: null);
    }

    /// <summary>Alt+Z on an empty crossbow or firearm: the same reload as use in hand.</summary>
    [SubscribeLocalEvent]
    private void OnAltVerbs(Entity<CFRangedWeaponComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || !NeedsLoading(ent))
            return;

        var user = args.User;
        var gun = ent;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("cf-reload-verb", ("actions", ent.Comp.Reload)),
            Priority = 20,
            Act = () =>
            {
                if (_net.IsServer)
                    TryLoad(user, gun, free: false, needsHand: true, round: null);
            },
        });
    }

    /// <summary>Clicking a crossbow or firearm with a round loads it as a reload, paid for, rather than for free.</summary>
    [SubscribeLocalEvent(before: [typeof(ItemSlotsSystem)])]
    private void OnInteractUsing(Entity<CFRangedWeaponComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled
            || ent.Comp.Reload <= 0
            || !_slots.TryGetSlot(ent.Owner, Slot, out var slot)
            || !Fits(args.Used, slot))
        {
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
            TryLoad(args.User, ent, free: false, needsHand: true, round: args.Used);
    }

    /// <summary>
    /// Nobody loads a crossbow or firearm through stock's insert, which would be free: every load by a player goes
    /// through <see cref="TryLoad"/>, which inserts with no user.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnInsertAttempt(Entity<CFRangedWeaponComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (args.User != null && ent.Comp.Reload > 0 && args.SlotEntity == ent.Owner)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnInstant(Entity<CFReloadActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_net.IsServer)
            Perform(ent, args.Performer, null);
    }

    [SubscribeLocalEvent]
    private void OnTarget(Entity<CFReloadActionComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_net.IsServer)
            Perform(ent, args.Performer, args.Target);
    }
}
