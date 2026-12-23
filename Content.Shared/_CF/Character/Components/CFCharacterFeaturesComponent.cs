using Content.Shared.CF.Combat;
using Content.Shared.CF.Character.Grants;

namespace Content.Shared.CF.Character;

/// <summary>Which character options have run their grants, so none runs twice. Server-only.</summary>
[RegisterComponent, Access(typeof(CFCharacterFeatureSystem))]
public sealed partial class CFCharacterFeaturesComponent : Component
{
    [DataField]
    public HashSet<string> Applied = new();

    // A class and a feat can both give the same option, for example Battle Medicine.
    public readonly Dictionary<CFCombatOption, HashSet<string>> OptionSources = new();
    public readonly Dictionary<EntityUid, HashSet<string>> ActionSources = new();
    public readonly Dictionary<string, (CFClassPrototype Class, CFClassFeature Feature)> ClassSources = new();
    public readonly Dictionary<string, Dictionary<string, CFProficiencyRank>> ProficiencySources = new();

    // Keep only reversible sensory contributions. Replaying all grants would also give out gear again.
    public readonly List<(string Source, CFGrant Grant)> SensoryGrants = new();
    public readonly HashSet<string> RetiredSources = new();
    public readonly HashSet<(string Source, CFSpriteDream Ability)> Dreams = new();
    public readonly List<(string Source, CFGrantUnarmedAttack Attack)> NaturalAttacks = new();
    public CFGrantUnarmedAttack? OriginalAttack;
    public bool? OriginalDarkvision;
    public bool? OriginalLowLight;
    public CFGrantSeek? OriginalSeek;
    public (float Radius, float Energy, Color Color, bool CastShadows, bool Enabled)? OriginalLight;
}
