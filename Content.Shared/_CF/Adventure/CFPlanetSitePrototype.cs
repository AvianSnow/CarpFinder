using Content.Shared.CF.Planet;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// A kind of planet a random adventure is built from: its ground, and the adventure site built on it.
/// The adventure (<see cref="CFAdventurePrototype"/>) says which level its encounters are for.
/// </summary>
[Prototype("planetSite")]
public sealed partial class CFPlanetSitePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The ground: tiles, plants and rocks everywhere outside the site.</summary>
    [DataField(required: true)]
    public ProtoId<BiomeTemplatePrototype> Biome;

    /// <summary>The dungeon, with its creature pool and encounters.</summary>
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    [DataField]
    public Color Light = Color.FromHex("#D8B059");

    /// <summary>
    /// Decals strewn over the ground kept clear for the landing pad, the road and round a walled site, where the biome
    /// grows nothing and lays no decals of its own (<c>siteDecals</c>, in <c>site_decals.yml</c>).
    /// </summary>
    [DataField]
    public ProtoId<CFSiteDecalsPrototype>? Decals;

    /// <summary>How far the site's middle is from the landing pad, in tiles. Keep it past the pad and the layout's size.</summary>
    [DataField]
    public int SiteDistance = 64;

    /// <summary>On an adventure built as a world: a hill's wall where it borders open ground.</summary>
    [DataField]
    public EntProtoId HillEdge = "CFWallDirt";

    /// <summary>On an adventure built as a world: a hill's wall inside, round its caves.</summary>
    [DataField]
    public EntProtoId HillStone = "CFWallStone";

    /// <summary>On an adventure built as a world: the trunks of its trees, by wood.</summary>
    [DataField]
    public List<EntProtoId> Trunks = new() { "CFWallWooden", "CFWallWoodenBirch", "CFWallWoodenSpruce" };

    [DataField]
    public EntProtoId Leaves = "CFWallLeaf";

    [DataField]
    public EntProtoId AutumnLeaves = "CFWallLeafAutumn";

    /// <summary>On an adventure built as a world: its hills and trees, unless the adventure sets its own.</summary>
    [DataField]
    public CFPlanetTerrainSettings Terrain = new();
}
