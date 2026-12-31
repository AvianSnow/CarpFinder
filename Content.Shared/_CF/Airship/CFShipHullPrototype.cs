using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Airship;

/// <summary>
/// The hull drawn under an airship whose deck is laid with a tile naming this (<c>cfShipHull</c> on the tile). It is
/// only seen: nothing collides with it or stands on it. Lengths are in pixels, 32 to a tile. They hold for a ship up to
/// <see cref="KeelBeam"/> tiles wide, which has a V keel. A wider one is flatter, shallower and rounder, as real ships
/// are, until <see cref="FlatBeam"/>, where the bottom is flat like a tanker's.
/// </summary>
[Prototype("shipHull")]
public sealed partial class CFShipHullPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>From the deck's edge down to the keel, before <see cref="Raise"/>.</summary>
    [DataField]
    public float KeelDepth = 80f;

    /// <summary>Lifts the foot of the straight side and the keel together, toward the deck.</summary>
    [DataField]
    public float Raise = 20f;

    /// <summary>How far the side goes straight down before it slants in, before <see cref="Raise"/>.</summary>
    [DataField]
    public float StraightSide = 30f;

    /// <summary>How far in the hull has drawn at the keel, 1 being to a line.</summary>
    [DataField]
    public float Sharpness = 0.8f;

    /// <summary>How much of its depth the keel loses at the bow. The stern loses about half as much.</summary>
    [DataField]
    public float Rise = 0.6f;

    /// <summary>How far from a corner the outline begins to bend round it.</summary>
    [DataField]
    public float CornerRound = 20f;

    /// <summary>The widest ship, in tiles, with the full V keel.</summary>
    [DataField]
    public int KeelBeam = 5;

    /// <summary>The narrowest ship, in tiles, with a flat bottom.</summary>
    [DataField]
    public int FlatBeam = 11;

    /// <summary>The planks of the hull: 32 pixels high, a variant every 32 pixels across.</summary>
    [DataField(required: true)]
    public ResPath Planks;

    /// <summary>A wood edge piece, of which the top five rows trim the hull's rim, crease and keel.</summary>
    [DataField(required: true)]
    public ResPath Trim;

    /// <summary>A wood edge piece, of which the top five rows are bent round the deck.</summary>
    [DataField(required: true)]
    public ResPath Rim;

    /// <summary>The deck's own planks, which fill the little gaps where the rim bends round an inner corner.</summary>
    [DataField(required: true)]
    public ResPath Deck;
}
