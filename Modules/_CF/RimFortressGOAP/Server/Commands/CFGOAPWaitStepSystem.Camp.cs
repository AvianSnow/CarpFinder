using Content.Server.CF.GOAP.Camp;
using Content.Shared.CF.GOAP;

namespace Content.Server.CF.GOAP.Steps;

public sealed partial class CFGOAPWaitStepSystem
{
    [Dependency] private CFCampSystem _camp = default!;

    // Native Wait actions continue indefinitely. Only these two commands have a completion condition.
    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        return action.ID switch
        {
            CFCampSystem.Rest => _camp.RunRest(ent),
            CFCampSystem.Talk => _camp.RunConversation(ent),
            _ => base.Run(ent, action),
        };
    }

    public override void End(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (action.ID is CFCampSystem.Rest or CFCampSystem.Talk)
            _camp.Finish(ent.Owner, action.ID);
    }
}
