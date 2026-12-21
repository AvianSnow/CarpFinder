using Content.Shared.CF.ZLevels.Flight;

namespace Content.Shared.CF.Character.Grants;

/// <summary>Permanent flight or a distance for a single Fly action.</summary>
public sealed partial class CFGrantMovement : CFGrant
{
    [DataField] public int FlyFeet;
    [DataField] public int BurstFeet;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        var flight = entities.System<CFCreatureFlightSystem>();
        if (FlyFeet > 0)
            flight.Grant(args.Mob, FlyFeet);
        if (BurstFeet > 0)
            flight.GrantBurst(args.Mob, BurstFeet);
    }
}
