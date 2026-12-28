using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// Reads and takes out one liquid of a puddle. A tile has one puddle for everything spilled on it, so whatever ends
/// (a Grease spell, a healing puddle) takes its own liquid away and leaves the blood and water it lay in.
/// </summary>
public sealed partial class CFSurfaceLiquidSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>How much of a liquid is in a puddle. Zero for something that is no puddle, or is going away.</summary>
    public FixedPoint2 Amount(EntityUid puddle, ProtoId<ReagentPrototype> reagent)
    {
        if (TerminatingOrDeleted(puddle)
            || !TryComp(puddle, out PuddleComponent? comp)
            || !_solutions.TryGetSolution(puddle, comp.SolutionName, out _, out var solution))
        {
            return FixedPoint2.Zero;
        }

        return solution.GetTotalPrototypeQuantity(reagent);
    }

    /// <summary>
    /// Takes a liquid out of a puddle, all of it or at most <paramref name="limit"/>. The puddle goes by itself when
    /// nothing is left in it.
    /// </summary>
    public void Drain(EntityUid puddle, ProtoId<ReagentPrototype> reagent, FixedPoint2? limit = null)
    {
        if (TerminatingOrDeleted(puddle)
            || !TryComp(puddle, out PuddleComponent? comp)
            || !_solutions.TryGetSolution(puddle, comp.SolutionName, out var soln, out var solution))
        {
            return;
        }

        // The same liquid can be in there more than once, with other data. A copy: removing changes the list.
        var found = new List<ReagentQuantity>();
        foreach (var quantity in solution.Contents)
        {
            if (quantity.Reagent.Prototype == reagent)
                found.Add(quantity);
        }

        var left = limit ?? FixedPoint2.MaxValue;
        foreach (var quantity in found)
        {
            if (left <= FixedPoint2.Zero)
                return;

            var taken = FixedPoint2.Min(left, quantity.Quantity);
            _solutions.RemoveReagent(soln.Value, new ReagentQuantity(quantity.Reagent, taken));
            left -= taken;
        }
    }
}
