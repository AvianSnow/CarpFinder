using Content.Shared.CF.Combat;

namespace Content.Shared.CF.Effects;

/// <summary>Bon Mot and Dirty Trick also have consequences for their user on critical failure.</summary>
public sealed partial class CFBonMotEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFConditionSystem>().BonMot(args.User, target, args.Degree);
    }
}

public sealed partial class CFDirtyTrickEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFConditionSystem>().DirtyTrick(args.User, target, args.Degree);
    }
}
