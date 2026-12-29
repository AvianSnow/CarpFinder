using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared.CF.Items;

/// <summary>
/// The inside of this bag is another space: what it holds adds nothing to the Bulk of whoever carries it. It takes
/// <see cref="Bulk"/> and no more, and never another such space.
/// </summary>
[RegisterComponent]
public sealed partial class CFExtradimensionalComponent : Component
{
    [DataField(required: true)]
    public int Bulk;

    /// <summary>The most Bulk one item may have (a Sleeve of Storage). 0 is no limit.</summary>
    [DataField]
    public int MaxItemBulk;
}

public sealed partial class CFExtradimensionalSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFEncumbranceSystem _bulk = default!;

    [SubscribeLocalEvent]
    private void OnInsertAttempt(Entity<CFExtradimensionalComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        // Only the bag's inside: its own actions live in a container too.
        if (args.Cancelled || !HasComp<Content.Shared.Item.ItemComponent>(args.EntityUid))
            return;

        // The client may not know everything inside, so the server decides about weight.
        var tenths = _bulk.ItemAndContentsTenths(args.EntityUid);
        if (HasComp<CFExtradimensionalComponent>(args.EntityUid)
            || ent.Comp.MaxItemBulk > 0 && tenths > ent.Comp.MaxItemBulk * 10
            || _net.IsServer && _bulk.InsideTenths(ent) + tenths > ent.Comp.Bulk * 10)
        {
            args.Cancel();
        }
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFExtradimensionalComponent> ent, ref Content.Shared.Examine.ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-extradimensional-examine",
            ("held", _bulk.InsideTenths(ent) / 10f), ("bulk", ent.Comp.Bulk)));
    }
}
