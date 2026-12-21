using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.GOAP;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>
/// Puts what it holds in the pack on its back, for 1 action. With <c>food</c> on the action it is the food a tribe
/// member carries home, and the tribe's count of what the pack holds follows. Otherwise it is a spare thing it is
/// not using (<see cref="CFGOAPPackSystem.IsSpare"/>). One item a step: thinking sees what is left and plans again.
/// A full pack is only found out here when something changed since thinking, and the step simply ends.
/// </summary>
public sealed partial class CFGOAPStowStepSystem : CFGOAPStepSystem
{
    private const int StowActions = 1;

    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFGOAPPackSystem _pack = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Stow;

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        Steering.Hold(ent);
    }

    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (!TryPickItem(ent, action, out var item) || !_pack.CanStow(ent, item))
            return true;

        if (!_actions.CanAffordActions(ent, StowActions))
            return false;

        if (!_pack.TryStow(ent, item))
            return true;

        _actions.TrySpendActions(ent, StowActions);
        if (action.Food && _tribes.TryGetTribe(ent, out var tribe) && _pack.TryGetPack(ent, out var pack))
            _tribes.NoteStored(tribe.Comp, pack, item);

        return true;
    }

    private bool TryPickItem(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action, out EntityUid item)
    {
        if (action.Food)
            return _tribes.TryHeldFood(ent, out item);

        return _pack.TryFindSpare(ent, Goap.Health(ent) < Goap.Profile(ent).HurtHealth, out item);
    }
}
