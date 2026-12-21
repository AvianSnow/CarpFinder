using Content.Shared.CF.Actions;
using Content.Shared.CF.GOAP;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>
/// Takes an item of the kind the action names out of the pack on its back, for 1 action: an Interact, as drawing a
/// sidearm is. A full hand is put away first, or let go of when the pack has no room (<see cref="CFGOAPPackSystem.TryRetrieve"/>).
/// It is done once the item is in hand or the pack has none, so it never waits on something that is not there.
/// </summary>
public sealed partial class CFGOAPRetrieveStepSystem : CFGOAPStepSystem
{
    private const int RetrieveActions = 1;

    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFGOAPPackSystem _pack = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Retrieve;

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        Steering.Hold(ent);
    }

    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (!_pack.TryFindStowed(ent, action.Item, out var item))
            return true;

        if (!_actions.CanAffordActions(ent, RetrieveActions))
            return false;

        if (_pack.TryRetrieve(ent, item))
            _actions.TrySpendActions(ent, RetrieveActions);

        return true;
    }
}
