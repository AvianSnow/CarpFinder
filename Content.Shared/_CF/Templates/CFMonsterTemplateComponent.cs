using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Traits;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Templates;

/// <summary>
/// On a creature with templates: which it has, and the creature as it was before the first, which every change
/// starts from. Removed with the last template, when the creature is put back as it was.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), Access(typeof(CFMonsterTemplateSystem))]
public sealed partial class CFMonsterTemplateComponent : Component
{
    /// <summary>The templates on the creature, in the order they were put on (they apply in their own order).</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<CFMonsterTemplatePrototype>> Templates = new();

    /// <summary>How the templates together look, for the client. Null with none that has a look.</summary>
    [DataField, AutoNetworkedField]
    public CFTemplateLook? Look;

    /// <summary>The creature before its first template. Server-only.</summary>
    [DataField]
    public CFTemplateSnapshot Snapshot = new();

    /// <summary>The actions the templates gave, taken away again on each change. Server-only.</summary>
    [DataField]
    public List<EntityUid> AddedActions = new();

    /// <summary>Whether the templates gave the creature its light, so only that light is taken away.</summary>
    [DataField]
    public bool AddedLight;
}

/// <summary>Every field a template can change, as it was before the first template went on.</summary>
[DataDefinition]
public sealed partial class CFTemplateSnapshot
{
    [DataField] public string Name = string.Empty;
    [DataField] public int Level;
    [DataField] public int MaxHp;
    [DataField] public int ArmorClass;
    [DataField] public int StrikeAdjustment;
    [DataField] public int? PrintedFortitude;
    [DataField] public int? PrintedReflex;
    [DataField] public int? PrintedWill;
    [DataField] public int? PrintedPerception;
    [DataField] public int? PrintedAttack;
    [DataField] public int? PrintedDamage;
    [DataField] public int? PrintedRangedDamage;
    [DataField] public Dictionary<string, int> PrintedSkills = new();
    [DataField] public int SpeedFeet;
    [DataField] public int FlySpeedFeet;
    [DataField] public string NaturalType = string.Empty;

    /// <summary>One entry per monster attack, by index. The list itself and the one in use are never touched.</summary>
    [DataField] public List<CFTemplateAttackSnapshot> Attacks = new();

    [DataField] public bool HadTraits;
    [DataField] public HashSet<ProtoId<CFTraitPrototype>> Traits = new();

    [DataField] public bool HadImmunity;
    [DataField] public HashSet<CFConditionKind> ImmuneConditions = new();
    [DataField] public HashSet<ProtoId<CFTraitPrototype>> ImmuneTraits = new();
    [DataField] public bool ImmuneCriticalHits;
    [DataField] public bool ImmunePrecision;

    [DataField] public bool HadSenses;
    [DataField] public bool Darkvision;
    [DataField] public bool LowLightVision;
    [DataField] public int ImpreciseFeet;

    [DataField] public bool HadWalker;
    [DataField] public int SwimFeet;

    [DataField] public bool VoidHealing;
    [DataField] public bool NoReactions;

    [DataField] public bool HadLanguages;
    [DataField] public List<ProtoId<CFLanguagePrototype>> Languages = new();

    [DataField] public bool HadInnate;
    [DataField] public Dictionary<CFConditionKind, int> InnateConditions = new();

    [DataField] public FixedPoint2? CriticalThreshold;
    [DataField] public FixedPoint2? DeadThreshold;
}

[DataDefinition]
public sealed partial class CFTemplateAttackSnapshot
{
    [DataField] public int Attack;
    [DataField] public int Bonus;
    [DataField] public int Dice;
    [DataField] public string DamageType = string.Empty;
    [DataField] public List<ProtoId<CFTraitPrototype>> Traits = new();
    [DataField] public List<CFEffect> OnHit = new();
}
