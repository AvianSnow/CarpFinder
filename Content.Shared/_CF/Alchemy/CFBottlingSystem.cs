using Content.Shared.CF.Cooking;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;

namespace Content.Shared.CF.Alchemy;

/// <summary>Filling an empty vial from a puddle, a cauldron or any vessel that can be drained.</summary>
public sealed partial class CFBottlingSystem : EntitySystem
{
    [Dependency] private CFBrewSystem _brews = default!;
    [Dependency] private CFCookingSystem _items = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<CFEmptyVialComponent> vial, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryGetLiquid(target, out _))
            return;

        args.Handled = true;
        if (_net.IsServer && TryFill(vial, target) == null)
            _popup.PopupEntity(Loc.GetString("cf-vial-too-little", ("amount", CFBrewSystem.Dose)), target, args.User);
    }

    /// <summary>
    /// Turns the vial into the potion it draws from the target, in the same hand. Null, with the vial untouched, when
    /// no brew there comes to a full dose. Server only.
    /// </summary>
    public EntityUid? TryFill(Entity<CFEmptyVialComponent> vial, EntityUid target)
    {
        if (!_net.IsServer || !TryGetLiquid(target, out var soln)
            || !_brews.TryFindDose(soln.Value.Comp.Solution, out var reagent, out var item))
        {
            return null;
        }

        _solutions.RemoveReagent(soln.Value, new ReagentQuantity(reagent, CFBrewSystem.Dose));
        _audio.PlayPvs(vial.Comp.FillSound, vial);
        return _items.Replace(vial, item);
    }

    private bool TryGetLiquid(EntityUid target, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Entity<SolutionComponent>? soln)
    {
        return TryComp(target, out PuddleComponent? puddle)
            ? _solutions.TryGetSolution(target, puddle.SolutionName, out soln, out _)
            : _solutions.TryGetDrainableSolution(target, out soln, out _);
    }
}
