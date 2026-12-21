using Content.Shared.CF.ZLevels.Flight;

namespace Content.Shared.CF.Character.Grants;

/// <summary>A permanent fly Speed for a creature that can cross openings under its own power.</summary>
public sealed partial class CFGrantMovement : CFGrant
{
    [DataField] public int FlyFeet;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        entities.System<CFCreatureFlightSystem>().Grant(args.Mob, FlyFeet);
    }
}
