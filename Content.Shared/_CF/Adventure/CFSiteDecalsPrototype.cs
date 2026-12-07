using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// Decals scattered over a generated site's open ground once it is laid: grass, flowers, bushes, rocks and pebbles.
/// An <c>adventureSite</c> names one in its <c>decals</c>. Each layer is rolled for every free tile of the site, so a
/// set can grass the meadow, flower it in patches and strew pebbles over everything, each with its own odds.
/// </summary>
[Prototype("siteDecals")]
public sealed partial class CFSiteDecalsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<CFSiteDecalLayer> Layers = new();
}

/// <summary>One kind of decal strewn over a site, and where and how thickly.</summary>
[DataDefinition]
public sealed partial class CFSiteDecalLayer
{
    /// <summary>The decals to pick from, one at random for each tile that gets one.</summary>
    [DataField(required: true)]
    public List<ProtoId<DecalPrototype>> Decals = new();

    /// <summary>The chance each tile it may go on gets one, inside a clump when there are clumps.</summary>
    [DataField]
    public float Chance = 0.1f;

    /// <summary>Only on these tiles. Empty means any free tile of the site, inside its buildings too.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> Tiles = new();

    /// <summary>
    /// How large the clumps are, as noise frequency: small is larger. 0 spreads the decals evenly instead.
    /// Only where the noise is above <see cref="ClumpThreshold"/> (-1 to 1) do they go.
    /// </summary>
    [DataField]
    public float ClumpFrequency;

    [DataField]
    public float ClumpThreshold = 0.2f;
}
