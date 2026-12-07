using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// A named pool of monsters an adventure site draws its encounters from (<c>adventureSite</c> <c>creatures</c>).
/// It can list monsters, take every monster with a creature-type trait (so a new undead joins every pool of
/// <c>Undead</c> by itself), leave some out, and include other pools. Pools are in <c>creatures.yml</c>.
/// </summary>
/// <remarks>
/// A monster, for <see cref="Traits"/>, is a non-abstract entity with <c>CFCombatant</c> that dies at zero Hit Points
/// and has <c>CFTrait</c>. Test-only creatures (an id with <c>Test</c> in it), summoned creatures, companions, thralls
/// and eidolons never count. The site resolves its pools at the start of each build, so the encounters then only
/// take those within 4 levels of the party.
/// </remarks>
[Prototype("creaturePool")]
public sealed partial class CFCreaturePoolPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Monsters in the pool by id.</summary>
    [DataField]
    public List<EntProtoId> Creatures = new();

    /// <summary>Every monster with any of these traits is in the pool too.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> Traits = new();

    /// <summary>Monsters left out, whatever else would put them in.</summary>
    [DataField]
    public List<EntProtoId> Exclude = new();

    /// <summary>Other pools whose monsters are in this one too.</summary>
    [DataField]
    public List<ProtoId<CFCreaturePoolPrototype>> Includes = new();
}
