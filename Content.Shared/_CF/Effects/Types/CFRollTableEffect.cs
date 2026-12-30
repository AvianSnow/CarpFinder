using Robust.Shared.Random;

namespace Content.Shared.CF.Effects;

/// <summary>One line of a <see cref="CFRollTableEffect"/>.</summary>
[DataDefinition]
public sealed partial class CFRollEntry
{
    /// <summary>How many faces of the die it takes up.</summary>
    [DataField]
    public int Weight = 1;

    /// <summary>What everyone near reads as it comes up.</summary>
    [DataField]
    public LocId? Popup;

    /// <summary>What it does to the target.</summary>
    [DataField]
    public List<CFEffect> Target = new();

    /// <summary>What it does to the user.</summary>
    [DataField]
    public List<CFEffect> User = new();
}

/// <summary>Rolls on a table, once for each target, and runs what comes up (Madcap Top).</summary>
public sealed partial class CFRollTableEffect : CFEffect
{
    [DataField(required: true)]
    public List<CFRollEntry> Rolls = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var faces = 0;
        foreach (var roll in Rolls)
        {
            faces += roll.Weight;
        }

        if (faces > 0)
            Run(entities, args, IoCManager.Resolve<IRobustRandom>().Next(faces));
    }

    /// <summary>What a face of the die does, counted from 0. Public for tests.</summary>
    public void Run(IEntityManager entities, CFEffectArgs args, int face)
    {
        foreach (var roll in Rolls)
        {
            face -= roll.Weight;
            if (face >= 0)
                continue;

            if (roll.Popup is { } popup)
            {
                entities.System<Content.Shared.Popups.SharedPopupSystem>().PopupEntity(Loc.GetString(popup), args.User,
                    Content.Shared.Popups.PopupType.Medium);
            }

            var effects = entities.System<CFEffectSystem>();
            effects.Run(roll.Target, args);
            CFOnUserEffect.RunOn(entities, roll.User, args);
            return;
        }
    }
}

/// <summary>Runs its effects on the user, beside what the source does to its target (Lover's Gloves).</summary>
public sealed partial class CFOnUserEffect : CFEffect
{
    [DataField(required: true)]
    public List<CFEffect> Effects = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args) => RunOn(entities, Effects, args);

    public static void RunOn(IEntityManager entities, List<CFEffect> effects, CFEffectArgs args)
    {
        if (effects.Count == 0)
            return;

        var own = args with
        {
            Target = args.User,
            Position = entities.GetComponent<TransformComponent>(args.User).Coordinates,
        };
        entities.System<CFEffectSystem>().Run(effects, own);
    }
}

/// <summary>Ends conditions on the target.</summary>
public sealed partial class CFEndConditionsEffect : CFEffect
{
    [DataField(required: true)]
    public List<Content.Shared.CF.Combat.CFConditionKind> Conditions = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target)
            return;

        var system = entities.System<Content.Shared.CF.Combat.CFConditionSystem>();
        foreach (var kind in Conditions)
        {
            system.EndCondition(target, kind);
        }
    }
}
