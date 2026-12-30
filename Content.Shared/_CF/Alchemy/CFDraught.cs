using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// What a potion or an oil goes on doing after it is drunk: an unseen thing kept inside whoever drank it, with a
/// <c>CFWornMagic</c> that works for as long as it is there. So a potion can give bonuses, resistances, actions,
/// reactions and components with no code of its own. <c>CFDraughtSystem</c> on the server gives, times and ends it.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFDraughtComponent : Component
{
    /// <summary>The container on the drinker.</summary>
    public const string Container = "cf-draughts";

    /// <summary>One of each family works at a time: a new one takes the old one's place. Empty means its own prototype.</summary>
    [DataField]
    public string Family = string.Empty;

    /// <summary>How long it lasts. 0 is until something ends it.</summary>
    [DataField]
    public float Seconds = 60f;

    [ViewVariables, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Shown to the drinker as it takes and as it wears off.</summary>
    [DataField]
    public LocId? Begins;

    [DataField]
    public LocId? Ends = "cf-draught-ends";

    /// <summary>Run on the drinker, as if by the drinker.</summary>
    [DataField]
    public List<CFEffect> OnBegin = new();

    [DataField]
    public List<CFEffect> OnEnd = new();

    /// <summary>The size the drinker has meanwhile. It does nothing to one that small already.</summary>
    [DataField]
    public CFSize? Size;

    /// <summary>The size to go back to, once <see cref="Size"/> has changed it, and how the body was drawn.</summary>
    [ViewVariables]
    public CFSize? SizeBefore;

    [ViewVariables]
    public float HeightBefore = 1f;

    [ViewVariables]
    public float WidthBefore = 1f;

    [ViewVariables]
    public EntityUid? Drinker;
}

/// <summary>On an action a draught gives: using it ends the draught.</summary>
[RegisterComponent]
public sealed partial class CFEndsDraughtComponent : Component
{
}

/// <summary>Asks the server to give <paramref name="Drinker"/> a draught.</summary>
[ByRefEvent]
public readonly record struct CFDraughtRequestEvent(EntityUid Drinker, EntProtoId Draught);

/// <summary>The target has this draught in it from now on.</summary>
public sealed partial class CFDraughtEffect : CFEffect
{
    [DataField(required: true)]
    public EntProtoId Draught;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var request = new CFDraughtRequestEvent(args.Target ?? args.User, Draught);
        entities.EventBus.RaiseEvent(EventSource.Local, ref request);
    }
}

/// <summary>Runs effects made for their user, such as flight, on whoever drank the potion, whoever held the bottle.</summary>
public sealed partial class CFAsDrinkerEffect : CFEffect
{
    [DataField(required: true)]
    public List<CFEffect> Effects = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } drinker)
            entities.System<CFEffectSystem>().Run(Effects, args with { User = drinker });
    }
}

/// <summary>
/// An aura of energy that burns whoever touches this creature: an unarmed Strike always does, and any melee Strike from
/// beside it when <see cref="Weapons"/> is set (a potion of retaliation). <c>CFStrikeSystem</c> asks.
/// </summary>
[RegisterComponent]
public sealed partial class CFRetaliationComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CFDamageTypePrototype> DamageType;

    [DataField]
    public int Dice;

    [DataField]
    public int Die = 4;

    [DataField]
    public int Flat;

    [DataField]
    public bool Weapons;

    /// <summary>What the attacker is touched by, drawn on its tile.</summary>
    [DataField]
    public EntProtoId? Fill;
}

/// <summary>Fast healing that waits for the first wound (life-boosting oil).</summary>
[RegisterComponent]
public sealed partial class CFLifeBoostComponent : Component
{
    [DataField(required: true)]
    public int Amount;

    [DataField]
    public float Seconds = 24f;
}

/// <summary>Anchored in place: nothing under this DC moves the creature or knocks it down (immovable potion).</summary>
[RegisterComponent]
public sealed partial class CFImmovableComponent : Component
{
    [DataField]
    public int Dc = 40;
}

/// <summary>Cannot tell a lie. Whoever looks closely can tell (truth potion).</summary>
[RegisterComponent]
public sealed partial class CFTruthfulComponent : Component
{
}

/// <summary>Holds one memory, written by whoever puts it there and read by whoever drinks it.</summary>
[RegisterComponent]
public sealed partial class CFMemoryPotionComponent : Component
{
    public const int MaxLength = 500;

    [DataField]
    public string Memory = string.Empty;
}

/// <summary>Asks the server to tell the drinker what the bottle remembers.</summary>
[ByRefEvent]
public readonly record struct CFMemoryRequestEvent(EntityUid Drinker, EntityUid Bottle);

public sealed partial class CFRecallMemoryEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var request = new CFMemoryRequestEvent(args.Target ?? args.User, args.Source);
        entities.EventBus.RaiseEvent(EventSource.Local, ref request);
    }
}

/// <summary>A pad that takes one potion and is stuck to the skin. Its action drinks the potion through the skin.</summary>
[RegisterComponent]
public sealed partial class CFPotionPatchComponent : Component
{
    public const string Container = "cf-patch-potion";

    [DataField]
    public int MaxLevel = 10;
}

/// <summary>Asks the server to work the potion of the patch the action belongs to.</summary>
[ByRefEvent]
public readonly record struct CFPatchRequestEvent(EntityUid User, EntityUid Patch);

public sealed partial class CFUsePatchEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (Content.Shared.CF.Items.CFWornMagicComponent.ItemOf(entities, args.Source) is not { } patch)
            return;

        var request = new CFPatchRequestEvent(args.User, patch);
        entities.EventBus.RaiseEvent(EventSource.Local, ref request);
    }
}

/// <summary>Heals only what void heals, such as the undead (oil of unlife).</summary>
public sealed partial class CFUnlifeEffect : CFEffect
{
    [DataField]
    public int Dice = 1;

    [DataField]
    public int Flat;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target || !CFVitalEnergies.Heals(entities, target, CFVitalEnergy.Void))
            return;

        var system = entities.System<CFEffectSystem>();
        system.Heal(args.User, target, system.Roll(Dice, 8, Flat), voidEnergy: true);
    }
}

/// <summary>A new save at once against every poison in the target. It can only help (quenching potion).</summary>
public sealed partial class CFFlushPoisonEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<Content.Shared.CF.Afflictions.CFAfflictionSystem>().Flush(target, CFConditionKind.Poisoned);
    }
}
