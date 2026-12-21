using Content.Shared.Interaction;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Shop;

/// <summary>
/// Clicking a shopkeeper with an empty hand, or using them, opens their shop. It runs on both sides so the client does
/// not predict a hug in its place.
/// </summary>
public sealed partial class CFShopkeeperSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    /// <summary>Apply a negotiated discount only for this speaker at this NPC's shop.</summary>
    public int MarkupFor(Entity<CFShopkeeperComponent> keeper, EntityUid buyer)
    {
        if (!TryComp(buyer, out CFShopkeeperDealComponent? deal)
            || !deal.Offers.TryGetValue(GetNetEntity(keeper.Owner), out var offer)
            || _timing.CurTime >= offer.Until)
            return keeper.Comp.Markup;

        return Math.Max(100, keeper.Comp.Markup * (100 - offer.Discount) / 100);
    }

    [SubscribeLocalEvent(before: [typeof(InteractionPopupSystem)])]
    private void OnInteractHand(Entity<CFShopkeeperComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Open(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnActivate(Entity<CFShopkeeperComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        Open(ent, args.User);
    }

    private void Open(Entity<CFShopkeeperComponent> ent, EntityUid user)
    {
        // One who is leaving sells nothing more.
        if (_net.IsClient || ent.Comp.LeaveAt != null)
            return;

        _ui.TryOpenUi(ent.Owner, CFShopkeeperUiKey.Key, user);
    }
}
