using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>Breaking a <see cref="CFRefinableComponent"/> item down into its reagents, in a mortar or a cauldron.</summary>
public sealed partial class CFRefiningSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFRefinableComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Yields.Count == 0)
            return;

        var parts = ent.Comp.Yields.Select(y => Loc.GetString("cf-refine-yield",
            ("amount", y.Value), ("reagent", _prototypes.Index(y.Key).LocalizedName)));
        args.PushMarkup(Loc.GetString("cf-refine-examine", ("yields", string.Join(", ", parts))));
    }

    /// <summary>What one of the item gives. A bottled brew gives its dose back when <paramref name="bottles"/> is set.</summary>
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2>? Yields(EntityUid item, bool bottles)
    {
        if (TryComp(item, out CFRefinableComponent? refinable) && refinable.Yields.Count > 0)
            return refinable.Yields;

        return bottles && TryComp(item, out CFBottledBrewComponent? brew)
            ? new Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> { [brew.Reagent] = CFBrewSystem.Dose }
            : null;
    }

    /// <summary>
    /// Uses the item up and adds what it gives to the solution. False, with the item untouched, when it gives nothing
    /// or there is no room for all of it. Server only.
    /// </summary>
    public bool TryRefine(EntityUid item, Entity<SolutionComponent> into, bool bottles)
    {
        if (!_net.IsServer || TerminatingOrDeleted(item) || Yields(item, bottles) is not { } yields)
            return false;

        var total = FixedPoint2.Zero;
        foreach (var amount in yields.Values)
        {
            total += amount;
        }

        var solution = into.Comp.Solution;
        if (solution.AvailableVolume < total)
            return false;

        // At the liquid's own heat, or each herb would cool the pot.
        var temperature = solution.Volume > FixedPoint2.Zero ? solution.Temperature : (float?) null;
        foreach (var (reagent, amount) in yields)
        {
            _solutions.TryAddReagent(into, reagent, amount, out _, temperature);
        }

        Del(item);
        return true;
    }
}
