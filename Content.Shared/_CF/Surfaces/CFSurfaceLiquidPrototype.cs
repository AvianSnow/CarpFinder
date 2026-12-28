using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Traits;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// How a liquid behaves on the floor: what fire, cold and electricity do to it, and what it does to whoever stands in
/// it. The id is the reagent's own, and a reagent with none of these is only wet. <see cref="CFSurfaceReactionSystem"/>
/// reads them.
/// </summary>
[Prototype("surfaceLiquid")]
public sealed partial class CFSurfaceLiquidPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Fire sets it alight, which uses it up.</summary>
    [DataField]
    public bool Burns;

    /// <summary>It puts out a burning floor, and grease under more of it than there is grease does not catch.</summary>
    [DataField]
    public bool Quenches;

    /// <summary>Electricity runs through it, and into the puddles beside it.</summary>
    [DataField]
    public bool Conducts;

    /// <summary>What cold turns it into.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? FreezesInto;

    /// <summary>What fire, or a minute, turns it back into.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? MeltsInto;

    /// <summary>Whoever goes over it faster than a walk makes a Reflex save or falls prone.</summary>
    [DataField]
    public bool Slick;

    /// <summary>1d4 damage of this type to whoever stands in it, with a basic save.</summary>
    [DataField]
    public ProtoId<CFDamageTypePrototype>? Damage;

    [DataField]
    public CFDefenseType Save = CFDefenseType.Reflex;

    /// <summary>What the save is against, for immunities and bonuses.</summary>
    [DataField]
    public HashSet<ProtoId<CFTraitPrototype>> Traits = new();
}
