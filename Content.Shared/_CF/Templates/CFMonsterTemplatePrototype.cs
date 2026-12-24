using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Templates;

/// <summary>Elite and Weak, which adjust the finished creature and always apply last.</summary>
public enum CFTemplateAdjustment : byte
{
    None,
    Elite,
    Weak,
}

/// <summary>
/// A creature template, as Pathfinder's: data a GM can put on a monster in play and take off again. What it changes
/// is listed here; <see cref="CFMonsterTemplateSystem"/> applies it to a snapshot of the creature, so templates
/// stack and come off in any order. Text in <c>monster-templates.ftl</c>.
/// </summary>
[Prototype("monsterTemplate")]
public sealed partial class CFMonsterTemplatePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The word put before the creature's name, as "zombie" in "zombie wolf".</summary>
    [DataField(required: true)]
    public LocId Adjective;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>Lower applies first. Elite and Weak ignore it and apply after every other template.</summary>
    [DataField]
    public int Priority;

    [DataField]
    public CFTemplateAdjustment Adjustment;

    /// <summary>Levels added (or taken, if negative). Elite and Weak work theirs out from the level instead.</summary>
    [DataField]
    public int LevelStep;

    /// <summary>Added to AC, attack rolls, damage, saves, Perception and skills.</summary>
    [DataField]
    public int Numbers;

    [DataField]
    public List<ProtoId<CFTraitPrototype>> AddTraits = new();

    [DataField]
    public List<ProtoId<CFTraitPrototype>> RemoveTraits = new();

    /// <summary>The creature needs one of these traits for the template to fit.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> RequiresTraits = new();

    /// <summary>The template does not fit a creature with any of these traits.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> ForbidsTraits = new();

    /// <summary>Templates that cannot be on the same creature as this one.</summary>
    [DataField]
    public List<ProtoId<CFMonsterTemplatePrototype>> Excludes = new();

    [DataField]
    public List<ProtoId<CFLanguagePrototype>> Languages = new();

    [DataField]
    public HashSet<CFConditionKind> ImmuneConditions = new();

    /// <summary>Effects with any of these traits do nothing to the creature (poison, disease, death, ...).</summary>
    [DataField]
    public HashSet<ProtoId<CFTraitPrototype>> ImmuneTraits = new();

    [DataField]
    public bool ImmunePrecision;

    [DataField]
    public bool ImmuneCriticalHits;

    [DataField]
    public List<CFTemplateResistance> Resistances = new();

    [DataField]
    public bool Darkvision;

    [DataField]
    public bool LowLightVision;

    /// <summary>A fly Speed equal to the creature's highest Speed, as an air or ghost creature has.</summary>
    [DataField]
    public bool FlyFromHighestSpeed;

    [DataField]
    public CFTemplateStrike? Strikes;

    /// <summary>Conditions the creature has by nature while the template is on.</summary>
    [DataField]
    public Dictionary<CFConditionKind, int> InnateConditions = new();

    /// <summary>Actions the creature is given while the template is on, taken away with it.</summary>
    [DataField]
    public List<EntProtoId> Actions = new();

    [DataField]
    public CFTemplateLook? Look;

    /// <summary>
    /// Hit Points and a resistance or weakness amount by level, as Book of the Dead and Rage of Elements print them.
    /// The first row whose <see cref="CFTemplateLevelRow.MaxLevel"/> the creature's level is at or under counts.
    /// </summary>
    [DataField]
    public List<CFTemplateLevelRow> LevelTable = new();

    /// <summary>Added to saves alone, as the ghoul's -1.</summary>
    [DataField]
    public int Saves;

    /// <summary>An imprecise sense this far, in feet, as the earth creature's tremorsense.</summary>
    [DataField]
    public int ImpreciseFeet;

    /// <summary>A fly Speed, from <see cref="FlyFromLevel"/> up.</summary>
    [DataField]
    public int FlyFeet;

    [DataField]
    public int FlyFromLevel;

    [DataField]
    public int SwimFeet;

    /// <summary>The swim Speed from level 8 up, when it is more.</summary>
    [DataField]
    public int SwimFeetFromEight;

    /// <summary>Void heals it and vitality hurts it, as the undead.</summary>
    [DataField]
    public bool VoidHealing;

    /// <summary>It cannot use reactions, as a zombie.</summary>
    [DataField]
    public bool NoReactions;
}

/// <summary>One row of a template's table by level.</summary>
[DataDefinition]
public sealed partial class CFTemplateLevelRow
{
    [DataField(required: true)]
    public int MaxLevel;

    /// <summary>Hit Points added, or taken away if negative.</summary>
    [DataField]
    public int Hp;

    /// <summary>The amount of a resistance or weakness with <c>byLevel</c>.</summary>
    [DataField]
    public int Amount;
}

/// <summary>A resistance, weakness or immunity a template gives.</summary>
[DataDefinition]
public sealed partial class CFTemplateResistance
{
    [DataField(required: true)]
    public ProtoId<CFDamageTypePrototype> DamageType;

    [DataField]
    public bool Weakness;

    /// <summary>Immunity: a resistance of 9999, as every immunity to a damage type is.</summary>
    [DataField]
    public bool Immunity;

    [DataField]
    public int Amount;

    /// <summary>
    /// The amount comes from the template's level table, or <see cref="CFTemplateRules.GhostTable"/> without one.
    /// </summary>
    [DataField]
    public bool ByLevel;
}

/// <summary>What a template does to the creature's Strikes.</summary>
[DataDefinition]
public sealed partial class CFTemplateStrike
{
    /// <summary>Every Strike deals this type instead (a zombie's void, say).</summary>
    [DataField]
    public ProtoId<CFDamageTypePrototype>? ReplaceType;

    /// <summary>
    /// The element's damage: an attack with several dice has one die of it, and one with a single die adds 1 of it.
    /// </summary>
    [DataField]
    public ProtoId<CFDamageTypePrototype>? ElementType;

    /// <summary>The Strikes count as magical.</summary>
    [DataField]
    public bool Magical;
}

/// <summary>How a template looks on the creature: the sprite multiplied by a colour, faded, and lit.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class CFTemplateLook
{
    [DataField]
    public Color Color = Color.White;

    [DataField]
    public float Alpha = 1f;

    /// <summary>A glow of this radius in tiles; 0 is none.</summary>
    [DataField]
    public float LightRadius;

    [DataField]
    public Color LightColor = Color.White;
}
