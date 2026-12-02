using Content.Shared.Procedural;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// How an adventure site lays out its ground: a cave, rooms and corridors, houses, a forest.
/// Written on an <c>adventureSite</c> as <c>generator: !type:CFCaveGenerator</c> and the like.
/// It holds data only. The server's <c>CFAdventureSiteSystem</c> turns it into a <see cref="CFSiteShape"/> and builds that.
/// </summary>
[ImplicitDataDefinitionForInheritors]
[MeansImplicitUse]
public abstract partial class CFSiteGenerator;

/// <summary>
/// A cave: a blob of floor from a stock dungeon layout, walled in all round.
/// </summary>
public sealed partial class CFCaveGenerator : CFSiteGenerator
{
    /// <summary>The stock layout that makes the blob of floor.</summary>
    [DataField(required: true)]
    public ProtoId<DungeonConfigPrototype> Layout;
}
