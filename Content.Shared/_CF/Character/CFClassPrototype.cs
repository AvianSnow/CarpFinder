using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

[Prototype("cfClass")]
public sealed partial class CFClassPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>Which book the class is from, for the guidebook: Player Core, or Player Core 2 and later.</summary>
    [DataField]
    public CFClassBook Book = CFClassBook.Core;

    [DataField(required: true)]
    public int HitPoints;

    [DataField(required: true)]
    public CFAbility KeyAbility;

    [DataField(required: true)]
    public CFAbility HitPointsAbility;

    [DataField(required: true)]
    public LocId ClassDC;

    [DataField]
    public CFClassProficiencies Proficiencies = new();

    [DataField]
    public List<CFAbilityBoost> AbilityBoosts = new();

    /// <summary>
    /// Free skill trainings at level 1, before Intelligence modifier
    /// (final slots = this + max(0, Int mod)).
    /// </summary>
    [DataField]
    public int AdditionalSkillTrainings;

    [DataField]
    public CFSpellcasting? Spellcasting;

    /// <summary>Class features from level 1 through 5.</summary>
    [DataField]
    public List<CFClassFeature> Features = new();

    [DataField]
    public CFRarity Rarity = CFRarity.Common;

    /// <summary>True for classes that follow a deity. The builder then offers a <see cref="CFDeityPrototype"/>.</summary>
    [DataField]
    public bool UsesDeity;

    /// <summary>Levels with a skill feat on top of the even levels every class has. A Rogue has 1, 3 and 5.</summary>
    [DataField]
    public List<int> BonusSkillFeats = new();

    /// <summary>Levels with a skill increase on top of the odd levels from 3 that every class has. A Rogue has 2 and 4.</summary>
    [DataField]
    public List<int> BonusSkillIncreases = new();
}

/// <summary>One class feature gained by the given level. Later levels are not imported.</summary>
[DataDefinition]
public sealed partial class CFClassFeature
{
    [DataField]
    public int Level = 1;

    [DataField(required: true)]
    public string Name { get; private set; } = "";

    [DataField]
    public string Description { get; private set; } = "";

    /// <summary>What the player picks for this feature, in the lobby.</summary>
    [DataField]
    public List<CFOptionChoice> Choices = new();

    /// <summary>The title of the pick screen, when this has <see cref="Choices"/>.</summary>
    [DataField]
    public LocId? ChoiceTitle;

    /// <summary>What this gives a character when <see cref="Level"/> is reached. See <see cref="CFGrant"/>.</summary>
    [DataField]
    public List<CFGrant> Grants = new();

    /// <summary>True when none of this feature works yet. One with part of its rules working only says which part in its text.</summary>
    public bool Unfinished => Grants.Count == 0 && Choices.Count == 0 && Description.Contains("TBA");
}

/// <summary>
/// Prepared or spontaneous spell slots for a class. Rank 1 is <see cref="Slots"/> index 0.
/// </summary>
[DataDefinition]
public sealed partial class CFSpellcasting
{
    [DataField(required: true)]
    public CFSpellTradition Tradition;

    [DataField(required: true)]
    public CFAbility Ability;

    [DataField]
    public int Cantrips = 5;

    [DataField]
    public List<int> Slots = new();

    /// <summary>Slots per rank at each level from 2, one list per level. Empty means <see cref="Slots"/> at every level.</summary>
    [DataField]
    public List<List<int>> LaterSlots = new();

    /// <summary>Slots per rank at a level, starting from rank 1.</summary>
    public List<int> SlotsAt(int level)
    {
        if (level <= 1 || LaterSlots.Count == 0)
            return Slots;

        return LaterSlots[Math.Min(level - 2, LaterSlots.Count - 1)];
    }

    /// <summary>The same with cantrips at index 0, as <see cref="CFSpellbookComponent.Slots"/> holds them.</summary>
    public List<int> AllSlotsAt(int level)
    {
        var all = new List<int> { Cantrips };
        all.AddRange(SlotsAt(level));
        return all;
    }

    [DataField]
    public int FocusPoints;

    /// <summary>
    /// Prepared casters fill their slots from the character-sheet preparation window.
    /// Spontaneous casters cast the spells they know.
    /// </summary>
    [DataField]
    public bool Prepared;
}

[DataDefinition]
public sealed partial class CFClassProficiencies
{
    [DataField]
    public CFProficiencyList Perception = new();

    [DataField]
    public CFProficiencyList SavingThrows = new();

    [DataField]
    public CFProficiencyList Skills = new();

    [DataField]
    public CFProficiencyList Attacks = new();

    [DataField]
    public CFProficiencyList Defenses = new();
}

[DataDefinition]
public sealed partial class CFProficiencyList
{
    [DataField]
    public List<string> Trained = new();

    [DataField]
    public List<string> Expert = new();

    [DataField]
    public List<string> Master = new();

    [DataField]
    public List<string> Legendary = new();
}

public enum CFClassBook : byte
{
    Core,
    Expanded,
}
