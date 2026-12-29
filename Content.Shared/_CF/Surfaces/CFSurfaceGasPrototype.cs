using Content.Shared.CF.Combat;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// A gas that hangs over the floor: smoke, steam, a toxic breath. What it does to whoever is in it, and what fire, cold
/// and other gases do to it. A tile of it is an entity with <see cref="CFGasTileComponent"/>.
/// <see cref="CFSurfaceReactionSystem"/> runs it.
/// </summary>
[Prototype("surfaceGas")]
public sealed partial class CFSurfaceGasPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>One tile of it.</summary>
    [DataField(required: true)]
    public EntProtoId Entity;

    [DataField]
    public float Seconds = 12f;

    /// <summary>Creatures in it are concealed from everyone, and everyone from them.</summary>
    [DataField]
    public bool Conceals;

    /// <summary>Magical darkness: no light gets in or out, whatever shines there (<c>CFLightSystem</c>).</summary>
    [DataField]
    public bool Darkens;

    /// <summary>With <see cref="Darkens"/>: darkvision sees no more than shapes in it, and only greater darkvision sees clearly.</summary>
    [DataField]
    public bool FoilsDarkvision;

    /// <summary>It leaves creatures in it wet (<see cref="CFWetComponent"/>).</summary>
    [DataField]
    public bool Soaks;

    /// <summary>What cold turns a tile of it into. It lands in the tile's puddle and mixes as any liquid.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Reagent;

    [DataField]
    public float Units = 5f;

    /// <summary>Fire runs through all of it that touches, and does this once to each creature in it.</summary>
    [DataField]
    public CFSurfaceBlast? Flash;

    /// <summary>Gases it takes with it when they meet on a tile, as steam does poison.</summary>
    [DataField]
    public HashSet<ProtoId<CFSurfaceGasPrototype>> Clears = new();
}

/// <summary>One tile of a gas. The gas is set in YAML, so the client knows it too.</summary>
[RegisterComponent]
public sealed partial class CFGasTileComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CFSurfaceGasPrototype> Gas;

    /// <summary>When it is gone. Not used by a breath's cloud, which thins out by itself.</summary>
    [DataField]
    public TimeSpan Until;

    /// <summary>The breath it is part of (<c>CFBreathGasSystem</c>), if any.</summary>
    [DataField]
    public EntityUid? Cloud;
}
