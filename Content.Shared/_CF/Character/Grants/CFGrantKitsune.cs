using Content.Shared.CF.Combat;

namespace Content.Shared.CF.Character.Grants;

public sealed partial class CFGrantKitsune : CFGrant
{
    [DataField] public bool Fox;
    [DataField] public bool Dark;
    [DataField] public bool Celestial;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        var kit = entities.EnsureComponent<CFKitsuneComponent>(args.Mob);
        kit.Fox = Fox;
        kit.Dark = Dark;
        kit.Celestial = Celestial;
        entities.EnsureComponent<CFCombatOptionsComponent>(args.Mob);
        entities.System<CFCharacterFeatureSystem>().GrantAction(args.Mob, "CFActKitsuneShape", args.Source);
    }
}

public sealed partial class CFGrantStarOrb : CFGrant
{
    [DataField] public bool Rekindle;

    public override void Apply(IEntityManager entities, CFGrantArgs args)
    {
        var orb = entities.EnsureComponent<CFStarOrbComponent>(args.Mob);
        orb.Rekindle |= Rekindle;
        entities.System<CFKitsuneSystem>().EnsureOrb(args.Mob, orb);
    }
}
