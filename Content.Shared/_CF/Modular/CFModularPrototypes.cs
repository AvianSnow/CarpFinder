using Content.Shared.Hands.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Modular;

/// <summary>A place on a modular item a piece can go: arms, chest, legs, guard, grip, inlay.</summary>
[Prototype("modularSlot")]
public sealed partial class CFModularSlotPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;
}

/// <summary>
/// A cosmetic piece: the sprite layers it adds to an item of its <see cref="Group"/> in its <see cref="Slot"/>.
/// After CP14's <c>CP14ModularCraftPartPrototype</c>, without its modifiers.
/// </summary>
[Prototype("modularPart")]
public sealed partial class CFModularPartPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public ProtoId<CFModularSlotPrototype> Slot;

    /// <summary>The <see cref="CFModularComponent.Group"/> this piece fits.</summary>
    [DataField(required: true)]
    public string Group = string.Empty;

    /// <summary>The RSI the default layers come from, relative to <c>/Textures</c>.</summary>
    [DataField]
    public ResPath? RsiPath;

    [DataField]
    public string IconState = "icon";

    /// <summary>The worn state. Null is <c>equipped-SLOT</c>, as CP14 had.</summary>
    [DataField]
    public string? EquippedState;

    [DataField]
    public Color? Color;

    [DataField]
    public List<PrototypeLayerData>? IconSprite;

    [DataField]
    public Dictionary<HandLocation, List<PrototypeLayerData>>? InhandVisuals;

    [DataField]
    public Dictionary<HandLocation, List<PrototypeLayerData>>? WieldedInhandVisuals;

    [DataField]
    public Dictionary<string, List<PrototypeLayerData>>? ClothingVisuals;
}
