using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// A flask, vial or bottle that breaks when it is thrown and leaves its liquid on the floor, wherever it comes down.
/// What else breaking it does is another component's: <see cref="CFBombComponent"/>, <see cref="CFSmashPotionComponent"/>.
/// <see cref="CFShatterSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class CFShatterComponent : Component
{
    /// <summary>What it spills. The same liquid a spell or a monster leaves, so they mix. Nothing when unset.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Reagent;

    [DataField]
    public float Units = 15f;

    [DataField]
    public SoundSpecifier BreakSound = new SoundCollectionSpecifier("GlassBreak");

    /// <summary>Already broken this tick: a throw can both hit and land.</summary>
    public bool Broken;
}

/// <summary>
/// Raised on a flask that broke on the floor or on an object, not on a creature.
/// </summary>
/// <param name="User">Who threw it, if anyone did.</param>
/// <param name="Puddle">The puddle its liquid went into, or null when it left none.</param>
[ByRefEvent]
public readonly record struct CFShatteredEvent(EntityUid? User, EntityCoordinates Coordinates, EntityUid? Puddle);
