using Content.Shared.Item;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>
/// Work orders: one member asks the leader for something, the leader gives it to the member whose job it is, and that
/// member says so when it is done. Every hand-off is spoken, within earshot. The steps are chores (<see cref="CFChoreKind"/>).
/// </summary>
public sealed partial class CFGOAPTribeSystem
{
    private static readonly ProtoId<StackPrototype> PlankStack = "CFWoodenPlanks";
    private static readonly ProtoId<StackPrototype> DirtStack = "CFDirt";

    /// <summary>The job whose work an order is.</summary>
    public static CFTribeJob JobFor(CFWorkOrderKind kind)
    {
        return kind == CFWorkOrderKind.BuildSeedbed ? CFTribeJob.Builder : CFTribeJob.Gatherer;
    }

    public bool IsPlank(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid) && TryComp(uid, out StackComponent? stack) && stack.StackTypeId == PlankStack;
    }

    public bool IsDirt(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid) && TryComp(uid, out StackComponent? stack) && stack.StackTypeId == DirtStack;
    }

    /// <summary>What the fire burns: logs and coal. Planks are kept for building.</summary>
    public bool IsFirewood(EntityUid uid)
    {
        return IsFuel(uid) && !IsPlank(uid);
    }

    public int StackCount(EntityUid uid)
    {
        return TryComp(uid, out StackComponent? stack) ? stack.Count : 1;
    }

    /// <summary>An order of this kind is waiting or being worked on.</summary>
    public bool HasOrder(CFGOAPTribeComponent tribe, CFWorkOrderKind kind)
    {
        foreach (var order in tribe.Orders)
        {
            if (order.Kind == kind)
                return true;
        }

        return false;
    }

    /// <summary>An order of this kind may be asked for now: none is open, and none was given up a little while ago.</summary>
    public bool MayOrder(CFGOAPTribeComponent tribe, CFWorkOrderKind kind)
    {
        return !HasOrder(tribe, kind)
               && (!tribe.OrderRetryAt.TryGetValue(kind, out var retry) || _timing.CurTime >= retry);
    }

    /// <summary>The leader takes on an order. It tells the member whose job it is next.</summary>
    public CFWorkOrder PostOrder(CFGOAPTribeComponent tribe, CFWorkOrderKind kind, EntityUid? asker)
    {
        var order = new CFWorkOrder { Kind = kind, State = CFWorkOrderState.Posted, Asker = asker, Since = _timing.CurTime };
        tribe.Orders.Add(order);
        return order;
    }

    /// <summary>The order the leader should give out next: posted, and with a living member in that job besides itself.</summary>
    public CFWorkOrder? OrderToTell(Entity<CFGOAPTribeComponent> tribe, out EntityUid worker)
    {
        worker = default;
        foreach (var order in tribe.Comp.Orders)
        {
            if (order.State != CFWorkOrderState.Posted)
                continue;

            foreach (var member in Members(tribe))
            {
                if (member == tribe.Comp.Leader || !TryComp(member, out CFGOAPSocialComponent? social) || social.Job != JobFor(order.Kind))
                    continue;

                worker = member;
                return order;
            }
        }

        return null;
    }

    /// <summary>The leader gives the order to the member, aloud.</summary>
    public void TellOrder(CFWorkOrder order, EntityUid leader, EntityUid worker)
    {
        order.State = CFWorkOrderState.Told;
        order.Worker = worker;
        if (leader == worker)
            return;

        var name = CompOrNull<CFGOAPSocialComponent>(worker)?.Name ?? string.Empty;
        Say(leader, Loc.GetString($"cf-tribe-line-order-{order.Kind.ToString().ToLowerInvariant()}", ("name", name)));
    }

    /// <summary>
    /// The worker tells the leader it is done. Dirt brought in becomes a seedbed to build; anything else is finished.
    /// </summary>
    public void FinishOrder(Entity<CFGOAPTribeComponent> tribe, CFWorkOrder order, EntityUid worker)
    {
        Say(worker, Loc.GetString($"cf-tribe-line-done-{order.Kind.ToString().ToLowerInvariant()}"));
        if (order.Kind == CFWorkOrderKind.FetchDirt)
        {
            order.Kind = CFWorkOrderKind.BuildSeedbed;
            order.State = CFWorkOrderState.Posted;
            order.Worker = null;
            order.Since = _timing.CurTime;
            return;
        }

        tribe.Comp.Orders.Remove(order);
    }

    /// <summary>
    /// Once a second: orders whose worker is gone go back to the leader, orders that took too long are given up aloud,
    /// the leader sends for wood when the stores run low on logs, and an order the leader does itself is its own at once.
    /// </summary>
    private void UpkeepOrders(Entity<CFGOAPTribeComponent> ent)
    {
        var tribe = ent.Comp;
        if (tribe.Leader is not { } leader)
            return;

        var now = _timing.CurTime;
        for (var i = tribe.Orders.Count - 1; i >= 0; i--)
        {
            var order = tribe.Orders[i];
            if (now >= order.Since + tribe.OrderTimeout)
            {
                Say(leader, Loc.GetString($"cf-tribe-line-failed-{order.Kind.ToString().ToLowerInvariant()}"));
                tribe.OrderRetryAt[order.Kind] = now + tribe.OrderRetry;
                tribe.Orders.RemoveAt(i);
                continue;
            }

            if (order.State == CFWorkOrderState.Told
                && (order.Worker is not { } worker || TerminatingOrDeleted(worker) || !_mobState.IsAlive(worker)))
            {
                order.State = CFWorkOrderState.Posted;
                order.Worker = null;
            }

            // The leader's own job, or one nobody holds that it covers: it needs telling by nobody.
            if (order.State == CFWorkOrderState.Posted && Does(ent, leader, JobFor(order.Kind)))
                TellOrder(order, leader, leader);
        }

        if (tribe.Fires.Count > 0 && MayOrder(tribe, CFWorkOrderKind.FetchWood) && StoredFirewood(tribe) < tribe.LowLogs)
            PostOrder(tribe, CFWorkOrderKind.FetchWood, leader);
    }

    /// <summary>Logs and coal in the tribe's shared stores, as far as it knows.</summary>
    public int StoredFirewood(CFGOAPTribeComponent tribe)
    {
        // Packs count: a gatherer whose stores were full stashed the logs on its back, and they are still the tribe's.
        var count = 0;
        foreach (var (store, record) in tribe.Stock)
        {
            if (!TerminatingOrDeleted(store))
                count += record.Fuel;
        }

        return count;
    }
}
