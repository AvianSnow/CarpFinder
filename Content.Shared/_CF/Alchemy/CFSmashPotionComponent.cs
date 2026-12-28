using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// A potion or elixir that works when thrown. Against a living creature it works on that creature as if drunk. Against
/// anything else, or the floor, one that heals leaves a puddle that still does (<see cref="CFHealingPuddleComponent"/>),
/// and any other is only spilled. Goes beside <see cref="CFShatterComponent"/>, which breaks it and says what it spills.
/// <see cref="CFSmashPotionSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class CFSmashPotionComponent : Component
{
}

/// <summary>
/// A healing potion on the floor, spilled or mixed there. The first hurt creature that steps in it, friend or enemy, or
/// that drinks it, is healed and uses it up. Mopping it up loses it. Server only.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFHealingPuddleComponent : Component
{
    /// <summary>Which liquid of the puddle does the healing.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> Reagent = "CFHealingDraught";

    [DataField]
    public int HealDice = 1;

    [DataField]
    public int HealDie = 8;

    [DataField]
    public int HealBonus;

    /// <summary>A spilled potion spoils after this. A brew on the floor keeps.</summary>
    [DataField, AutoPausedField]
    public TimeSpan Expires;

    [DataField, AutoPausedField]
    public TimeSpan NextCheck;
}

[Serializable, NetSerializable]
public sealed partial class CFDrinkPuddleDoAfterEvent : SimpleDoAfterEvent;
