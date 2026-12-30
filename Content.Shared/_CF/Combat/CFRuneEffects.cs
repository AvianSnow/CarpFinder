using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>When each property rune with a cooldown works again. On the weapon.</summary>
[RegisterComponent]
public sealed partial class CFRuneCooldownsComponent : Component
{
    [DataField]
    public Dictionary<string, TimeSpan> ReadyAt = new();
}

/// <summary>An authorized rune's weapon: its needles hurt anyone who takes it up but its owner.</summary>
[RegisterComponent]
public sealed partial class CFAuthorizedWeaponComponent : Component
{
    public const string Rune = "Authorized";

    /// <summary>Whose blood is on it. Null on one that was found: the first to take it up is its owner.</summary>
    [DataField]
    public EntityUid? Wielder;
}

/// <summary>A returning weapon on its way back to whoever threw it.</summary>
[RegisterComponent]
public sealed partial class CFReturningFlightComponent : Component
{
    [DataField]
    public EntityUid Thrower;

    [DataField]
    public TimeSpan At;
}

/// <summary>A weapon that a shifting rune has given another shape. It sells for what it was, not for what it is.</summary>
[RegisterComponent]
public sealed partial class CFShiftedWeaponComponent : Component
{
    [DataField]
    public int Copper;
}

/// <summary>The serrating rune's shards are spinning: the next hit is a 1d12.</summary>
[RegisterComponent]
public sealed partial class CFSpinningShardsComponent : Component
{
    [DataField]
    public TimeSpan Until;
}

/// <summary>Holds a conducting weapon. A spell that deals energy damage runs into the weapon for a moment.</summary>
[RegisterComponent]
public sealed partial class CFConductorComponent : Component
{
    [DataField]
    public string? DamageType;

    [DataField]
    public TimeSpan Until;
}

/// <summary>Trackless rune: no scent trail.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFTracklessComponent : Component;

/// <summary>Aim-aiding rune: this creature is no cover for its enemies against its friends' shots.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAimAidingComponent : Component;

/// <summary>Unnerving rune: whoever hits this creature in melee has -1 to its next melee Strike at it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFUnnervingComponent : Component;

/// <summary>Advancing rune: an enemy that drops lets the wearer leave reach freely for a moment.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAdvancingComponent : Component
{
    /// <summary>About as long as 15 feet takes at a run.</summary>
    [DataField]
    public float Seconds = 2f;
}

/// <summary>Quenching rune: the flat check that ends persistent acid or fire damage is easier.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFQuenchingComponent : Component
{
    [DataField(required: true)]
    public int Dc = 12;
}

/// <summary>Swallow-spike rune: as a reaction to being grabbed, the armor's spikes attack whoever does it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFSwallowSpikeComponent : Component
{
    [DataField]
    public int Attack = 14;

    [DataField]
    public int Dice = 2;

    [DataField]
    public int Die = 6;
}

/// <summary>A creature has been grabbed. Raised on it.</summary>
[ByRefEvent]
public readonly record struct CFGrabbedEvent(EntityUid Grabber);

/// <summary>Finds the weapon an effect belongs to: the source itself, or the item that lends the action.</summary>
public static class CFRuneWeapon
{
    public static EntityUid? Of(IEntityManager entities, EntityUid source)
    {
        if (entities.HasComponent<CFWeaponComponent>(source))
            return source;

        return entities.TryGetComponent(source, out ActionComponent? action)
               && action.Container is { } item
               && entities.HasComponent<CFWeaponComponent>(item)
            ? item
            : null;
    }
}

/// <summary>Damage of the weapon's own type (Bane), and of the weapon's own dice (Swarming).</summary>
public sealed partial class CFWeaponDamageEffect : CFEffect
{
    [DataField]
    public int Dice;

    [DataField]
    public int Die = 6;

    /// <summary>The weapon's damage dice this many times over, instead of <see cref="Dice"/>.</summary>
    [DataField]
    public int WeaponDice;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target
            || CFRuneWeapon.Of(entities, args.Source) is not { } weapon
            || !entities.System<CFWeaponSystem>().TryStats(weapon, out var stats))
        {
            return;
        }

        var effects = entities.System<CFEffectSystem>();
        var multiplier = effects.DamageMultiplier(args);
        if (multiplier <= 0f)
        {
            effects.ShowMiss(target, stats.DamageType);
            return;
        }

        var rolled = WeaponDice > 0 ? effects.Roll(WeaponDice * stats.DamageDice, stats.DamageDie, 0) : effects.Roll(Dice, Die, 0);
        effects.DealDamage(args.User, target, (int) (rolled * multiplier), stats.DamageType, critical: multiplier >= 2f, magical: true, area: args.AreaDamage);
    }
}

/// <summary>Earthbinding: the target cannot fly for a while.</summary>
public sealed partial class CFGroundEffect : CFEffect
{
    [DataField(required: true)]
    public float Seconds;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<Content.Shared.CF.ZLevels.Flight.CFCreatureFlightSystem>().Ground(target, Seconds);
    }
}

/// <summary>Cunning: a free Recall Knowledge about the target, with the weapon's potency, and 2 more on a critical hit.</summary>
public sealed partial class CFBloodLoreEffect : CFEffect
{
    private const string Source = "rune:cunning";

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target)
            return;

        // They are there for this one check only.
        var bonuses = entities.System<CFBonusSystem>();
        var potency = entities.GetComponentOrNull<CFWeaponRunesComponent>(args.Source)?.Potency ?? 0;
        bonuses.AddBonus(args.User, CFBonusStat.SkillChecks, CFBonusType.Item, potency, 1f, source: Source);
        if (args.Degree == CFDegree.CriticalSuccess)
            bonuses.AddBonus(args.User, CFBonusStat.SkillChecks, CFBonusType.Circumstance, 2, 1f, source: Source);

        entities.System<CFManeuverSystem>().TryRecall(args.User, target, free: true);
        bonuses.RemoveBonusesFrom(args.User, Source);
    }
}

/// <summary>Conducting: a hit within a moment of an energy spell carries that energy.</summary>
public sealed partial class CFConductEffect : CFEffect
{
    [DataField]
    public int Die = 8;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target
            || !entities.TryGetComponent(args.User, out CFConductorComponent? conductor)
            || conductor.DamageType is not { } type
            || IoCManager.Resolve<IGameTiming>().CurTime > conductor.Until)
        {
            return;
        }

        var effects = entities.System<CFEffectSystem>();
        var critical = effects.DamageMultiplier(args) >= 2f;
        effects.DealDamage(args.User, target, effects.Roll(1, Die, 0) * (critical ? 2 : 1), type, critical, magical: true);
        if (args.Degree == CFDegree.CriticalSuccess)
            entities.System<CFBonusSystem>().AddPersistent(target, type, 1, Die, 0, args.User);
    }
}

/// <summary>Serrating: 1d4 more slashing, or 1d12 on the first hit after the shards were set spinning.</summary>
public sealed partial class CFSerratingEffect : CFEffect
{
    /// <summary>Sets the shards spinning instead. For the rune's action.</summary>
    [DataField]
    public bool Spin;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (CFRuneWeapon.Of(entities, args.Source) is not { } weapon)
            return;

        var now = IoCManager.Resolve<IGameTiming>().CurTime;
        if (Spin)
        {
            entities.EnsureComponent<CFSpinningShardsComponent>(weapon).Until = now + TimeSpan.FromSeconds(6);
            return;
        }

        if (args.Target is not { } target)
            return;

        var die = 4;
        if (entities.TryGetComponent(weapon, out CFSpinningShardsComponent? shards))
        {
            if (now <= shards.Until)
                die = 12;

            entities.RemoveComponent<CFSpinningShardsComponent>(weapon);
        }

        var effects = entities.System<CFEffectSystem>();
        var critical = effects.DamageMultiplier(args) >= 2f;
        effects.DealDamage(args.User, target, effects.Roll(1, die, 0) * (critical ? 2 : 1), "Slashing", critical, magical: true);
    }
}
