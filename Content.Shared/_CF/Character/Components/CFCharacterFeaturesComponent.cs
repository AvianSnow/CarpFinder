using Content.Shared.CF.Combat;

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
}
