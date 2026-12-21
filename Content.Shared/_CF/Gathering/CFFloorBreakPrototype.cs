using Content.Shared.Maps;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Gathering;

/// <summary>
/// A floor tile a tool breaks in a few swings, one stage at a time: a wooden floor into its planks, planks into a hole.
/// A tile is matched by <see cref="Tiles"/> first, then by <see cref="OnBase"/>. <see cref="CFFloorWorkSystem"/> reads them.
/// </summary>
[Prototype("floorBreak")]
public sealed partial class CFFloorBreakPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The tiles this breaks, by id.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> Tiles = new();

    /// <summary>Also any tile whose <c>baseTurf</c> is this, such as every wooden floor laid on planks.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? OnBase;

    /// <summary>The kind of tool work that breaks it: an axe chops, a pick mines.</summary>
    [DataField(required: true)]
    public CFToolWork Kind;

    /// <summary>How many swings of the tool it takes, a second each.</summary>
    [DataField]
    public int Hits = 3;

    /// <summary>What a swing sounds like. Left null, the tool's own hit sound.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>What the last swing sounds like, as the tile gives way. Left null, as <see cref="Sound"/>.</summary>
    [DataField]
    public SoundSpecifier? BreakSound;

    /// <summary>
    /// What the tile becomes. Left null, a hole where there is floor on the level straight below
    /// (<see cref="CFFloorWorkSystem.HoleAllowed"/>), and the tile's own <c>baseTurf</c> anywhere else.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? Into;
}
