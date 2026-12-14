using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Preferences;

/// <summary>
/// A ready-made level 1 character a player can add to their slots from the lobby, for those still learning the rules. Once
/// added it is an ordinary character: the player edits or deletes it like any other. <see cref="CFPremadeHeroes.CreateProfile"/>
/// turns one into a profile.
/// </summary>
[Prototype("premadeHero")]
public sealed partial class CFPremadeHeroPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The character's name. A name, so it is not translated.</summary>
    [DataField(required: true)]
    public string CharacterName = string.Empty;

    /// <summary>One line for the list: what kind of hero this is and how it plays.</summary>
    [DataField(required: true)]
    public LocId Summary;

    /// <summary>The flavor text the character starts with.</summary>
    [DataField]
    public LocId? FlavorText;

    /// <summary>Lower comes first in the list.</summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Offered in the Premade heroes window. A build kept for a companion that is a character, as the cleric
    /// companion is, sets this false.
    /// </summary>
    [DataField]
    public bool Listed = true;

    [DataField(required: true)]
    public ProtoId<SpeciesPrototype> Species;

    [DataField]
    public Sex Sex = Sex.Male;

    [DataField]
    public Gender Gender = Gender.Male;

    [DataField]
    public int Age = 25;

    [DataField]
    public Color SkinColor = Color.White;

    [DataField]
    public Color EyeColor = Color.Black;

    /// <summary>Hair, beards and the like. A marking the species cannot wear is dropped.</summary>
    [DataField]
    public List<CFPremadeMarking> Markings = new();

    /// <summary>The job set to High. The gear is bought for this job.</summary>
    [DataField(required: true)]
    public ProtoId<JobPrototype> Job;

    /// <summary>Loadouts bought from the starting coin, one copy each.</summary>
    [DataField]
    public List<ProtoId<LoadoutPrototype>> Gear = new();

    [DataField(required: true)]
    public CFCharacterBuildData Build = new();
}

[DataDefinition]
public sealed partial class CFPremadeMarking
{
    [DataField(required: true)]
    public ProtoId<MarkingPrototype> Id;

    [DataField]
    public Color Color = Color.White;
}
