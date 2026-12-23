using Content.Shared.CF.Combat;

namespace Content.Shared.CF.Character.Grants;

public sealed partial class CFGrantImprovisation : CFGrant
{
    [DataField]
    public bool TrainedActions;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        var combat = entities.EnsureComponent<CFCombatantComponent>(args.Mob);
        combat.UntrainedImprovisation = true;
        combat.CleverImproviser |= TrainedActions;
        entities.Dirty(args.Mob, combat);
    }
}
