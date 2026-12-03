using Content.Shared.CF.Adventure.Generation;
using Content.Shared.EntityTable;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// A kind of generated adventure site: its layout, and what can live there.
/// Replaces CP14's demiplanes, with PF2e encounter budgets in place of their danger modifiers.
/// </summary>
[Prototype("adventureSite")]
public sealed partial class CFAdventureSitePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>How the ground is laid out: a cave, rooms, houses or a forest.</summary>
    [DataField(required: true)]
    public CFSiteGenerator Generator = default!;

    /// <summary>Solid wall around the open floor, for a site that is walled in.</summary>
    [DataField(required: true)]
    public EntProtoId Wall;

    /// <summary>One encounter each, in order from the entrance to the deepest point.</summary>
    [DataField(required: true)]
    public List<CFThreat> Encounters = new();

    /// <summary>
    /// Monster pools (<c>creaturePool</c>, in <c>creatures.yml</c>) to build encounters from. Only monsters within 4
    /// levels of the party are used.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<CFCreaturePoolPrototype>> Creatures = new();

    [DataField]
    public List<EntProtoId> Hazards = new();

    [DataField]
    public int HazardCount;

    [DataField]
    public Color Light = Color.FromHex("#3A4250");

    /// <summary>
    /// A roof over the floor and walls (stock <c>RoofComponent</c> on the grid), so no daylight or weather reaches
    /// inside: a cave, dungeon or crypt is dark but for its torches. Only a walled-in site is roofed.
    /// </summary>
    [DataField]
    public bool Roofed;

    /// <summary>Decals strewn over the site's free ground once it is laid (<c>siteDecals</c>, in <c>site_decals.yml</c>).</summary>
    [DataField]
    public ProtoId<CFSiteDecalsPrototype>? Decals;

    /// <summary>
    /// Loot tables (stock <c>entityTable</c>s in <c>loot.yml</c>) an encounter's treasure crate draws items from.
    /// Each item is weighed by its chance in the tables. Only those at most one level above the party are picked,
    /// and only while their price fits what is left of the treasure; the rest goes in as coins.
    /// </summary>
    [DataField]
    public List<ProtoId<EntityTablePrototype>> Loot = new();

    /// <summary>Loot tables of art objects a treasure crate can hold, under the same rules as <see cref="Loot"/>.</summary>
    [DataField]
    public List<ProtoId<EntityTablePrototype>> Art = new();

    /// <summary>The chance, in percent, that each item a treasure crate takes is from <see cref="Art"/> rather than <see cref="Loot"/>.</summary>
    [DataField]
    public int ArtPercent = 30;

    /// <summary>The crate each encounter's treasure is put in, beside the encounter.</summary>
    [DataField]
    public EntProtoId LootCrate = "CFLargeWoodenCrate";

    /// <summary>The share of each encounter's treasure, in percent, left as coins with the monsters. The rest is in the crate.</summary>
    [DataField]
    public int CoinPercent = 40;
}

/// <summary>Touching this generates its site for the toucher's company, and turns it into a two-way portal.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAdventureRiftComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    /// <summary>True while the site is being generated, so a second touch does not start another.</summary>
    [DataField]
    public bool Opening;
}
