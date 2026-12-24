using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Templates;

/// <summary>
/// On a creature with templates: which it has, and what they changed, so that every change can undo exactly that and
/// apply them again. Removed with the last template.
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

    /// <summary>What the templates changed, worked out the last time they were applied. Server-only.</summary>
    [ViewVariables]
    public CFTemplateChanges Changes = new();

    /// <summary>Whether the templates gave the creature its light, so only that light is taken away.</summary>
    [DataField]
    public bool AddedLight;
}

/// <summary>
/// What the templates changed on a creature, as the difference between before and after they were applied. Taking
/// them off undoes only this, so whatever another system changed meanwhile (a troop's lost segments, a battle form's
/// AC, a spell's slowed) is left as it is. A value one template raised to a floor (a fly Speed) goes back only if it is
/// still what the template set.
/// </summary>
public sealed class CFTemplateChanges
{
    /// <summary>The name before the templates, and the name they set.</summary>
    public string? BaseName;
    public string? Name;

    public int Level, MaxHp, ArmorClass, StrikeAdjustment;
    public int Fortitude, Reflex, Will, Perception, Attack, Damage, RangedDamage;
    public readonly Dictionary<string, int> Skills = new();

    public CFTemplateRaise Fly, Swim, Imprecise;

    public readonly HashSet<ProtoId<CFTraitPrototype>> TraitsAdded = new();
    public readonly HashSet<ProtoId<CFTraitPrototype>> TraitsRemoved = new();
    public readonly HashSet<CFConditionKind> ImmuneConditions = new();
    public readonly HashSet<ProtoId<CFTraitPrototype>> ImmuneTraits = new();
    public bool ImmunePrecision, ImmuneCriticalHits, Darkvision, LowLightVision, VoidHealing, NoReactions;

    public readonly List<ProtoId<CFLanguagePrototype>> Languages = new();
    public bool CreatedLanguages;

    public string? NaturalTypeBefore, NaturalTypeAfter;
    public readonly List<CFTemplateAttackChange> Attacks = new();
    public readonly List<CFTemplateInnateChange> Innate = new();
    public readonly List<EntityUid> Actions = new();
}

/// <summary>A value raised to at least something: put back to <see cref="Before"/> only while it is still <see cref="After"/>.</summary>
public record struct CFTemplateRaise(int Before, int After);

/// <summary>What the templates changed on one of the creature's attacks, found again by reference.</summary>
public sealed class CFTemplateAttackChange
{
    public required CFMonsterAttack Attack;
    public int AttackBonus, Bonus, Dice;
    public string TypeBefore = string.Empty, TypeAfter = string.Empty;
    public readonly List<CFEffect> OnHit = new();
}

/// <summary>A condition a template gives by nature, and whether it was the template that set the condition's value.</summary>
public sealed class CFTemplateInnateChange
{
    public CFConditionKind Kind;
    public int Before, Set;
    public bool Marked;
}

