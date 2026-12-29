using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Effects;

public enum CFAuraAffects : byte
{
    Allies,
    Enemies,
}

public enum CFAuraNeeds : byte
{
    Nothing,

    /// <summary>The owner cast Shields of the Spirit and still has the shield raised.</summary>
    SpiritShields,

    HoldingRegalia,
    HoldingLantern,
    HasBanner,

    /// <summary>The ikon named by <see cref="CFAuraEffect.Ikon"/> holds the owner's divine spark.</summary>
    Immanence,

    /// <summary>
    /// The owner is performing the composition named by <see cref="CFAuraEffect.Composition"/>, and
    /// <see cref="CFAuraComponent.CompositionUntil"/> has not passed. Courageous Anthem is the composition "Anthem".
    /// </summary>
    Composition,

    /// <summary>The owner is in the stance named by <see cref="CFAuraEffect.Stance"/>.</summary>
    Stance,

    /// <summary>The owner wears medium or heavy armor (Area Armor).</summary>
    MediumOrHeavyArmor,
}

/// <summary>One thing an aura does to the creatures inside it. See <see cref="CFAuraSystem"/>.</summary>
[DataDefinition]
public sealed partial class CFAuraEffect
{
    [DataField(required: true)]
    public CFAuraAffects Affects;

    [DataField]
    public CFAuraNeeds Needs;

    /// <summary>For <see cref="CFAuraNeeds.Composition"/>: which composition.</summary>
    [DataField]
    public string Composition = string.Empty;

    /// <summary>With <see cref="CFBonusStat.SkillChecks"/>, the bonus only counts for this skill (Song of Strength's Athletics).</summary>
    [DataField]
    public string? Skill;

    /// <summary>For <see cref="CFAuraNeeds.Immanence"/>.</summary>
    [DataField]
    public string Ikon = string.Empty;

    /// <summary>For <see cref="CFAuraNeeds.Stance"/>: the stance action's prototype id.</summary>
    [DataField]
    public string Stance = string.Empty;

    /// <summary>The ground inside is difficult terrain for those it affects (Hampering Stance).</summary>
    [DataField]
    public bool DifficultTerrain;

    /// <summary>This effect's own emanation, in feet. 0 uses the aura's <see cref="CFAuraComponent.SizeFeet"/>.</summary>
    [DataField]
    public int SizeFeet;

    /// <summary>An ally effect also counts on the owner.</summary>
    [DataField]
    public bool IncludeSelf;

    /// <summary>The stat of a bonus that lasts while a creature is inside. Null means no bonus.</summary>
    [DataField]
    public CFBonusStat? Stat;

    [DataField]
    public CFBonusType Type;

    /// <summary>Negative for a penalty.</summary>
    [DataField]
    public int Value;

    /// <summary>When set, the bonus only counts against a source with this trait.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? Trait;

    /// <summary>Every 6 seconds, those inside lose 1 from frightened.</summary>
    [DataField]
    public bool EasesFrightened;

    /// <summary>Those inside cannot get frightened down below 1 by themselves.</summary>
    [DataField]
    public bool KeepsFrightened;

    /// <summary>The die of the damage an enemy takes each time it attacks someone inside. 0 means none.</summary>
    [DataField]
    public int RetaliateDie;

    [DataField]
    public ProtoId<CFDamageTypePrototype>? RetaliateType;
}

/// <summary>
/// An emanation that follows a creature. Everything it does is in <see cref="Effects"/>, which <c>CFGrantAura</c> adds to.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFAuraComponent : Component
{
    [DataField, AutoNetworkedField]
    public int SizeFeet = 15;

    /// <summary>The aura is doing something right now, so the client draws its border.</summary>
    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>The sizes in feet of the effects working right now, one border each.</summary>
    [DataField, AutoNetworkedField]
    public List<int> ActiveSizes = new();

    /// <summary>A Commander can move the banner's aura to their animal without moving other effects.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? BannerBearer;

    [DataField, AutoNetworkedField]
    public int CarriedBannerFeet;

    [DataField]
    public List<CFAuraEffect> Effects = new();

    /// <summary>Who each entry of <see cref="Effects"/> is on right now, by index.</summary>
    public Dictionary<int, HashSet<EntityUid>> Inside = new();

    /// <summary>An empty set to fill with who is inside next, so a check that finds nothing new allocates nothing.</summary>
    public HashSet<EntityUid> Spare = new();

    [DataField]
    public TimeSpan NextCheck;

    [DataField]
    public TimeSpan NextEase;

    /// <summary>Shields of the Spirit lasts until this time.</summary>
    [DataField]
    public TimeSpan SpiritShieldsUntil;

    /// <summary>
    /// The composition the creature is performing, or last performed. A Bard has one going at a time: starting another
    /// ends it. Playing an instrument keeps this one going.
    /// </summary>
    [DataField]
    public string Composition = string.Empty;

    /// <summary>The composition lasts until this time. Playing an instrument keeps pushing it on.</summary>
    [DataField]
    public TimeSpan CompositionUntil;
}

/// <summary>On a creature inside an aura that hurts whoever attacks it.</summary>
[RegisterComponent]
public sealed partial class CFAuraRetaliationComponent : Component
{
    [DataField]
    public EntityUid AuraOwner;

    [DataField]
    public int Die;

    [DataField]
    public string DamageType = string.Empty;
}

/// <summary>An action that cannot be used without a shield in hand.</summary>
[RegisterComponent]
public sealed partial class CFNeedsShieldComponent : Component
{
}
