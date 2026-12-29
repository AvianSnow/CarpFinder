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

    /// <summary>A resistance that lasts while a creature is inside (Forge Warden's fire).</summary>
    [DataField]
    public CFActiveResistance? Resistance;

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

    /// <summary>
    /// Run on a creature as it comes inside, with the aura's owner as the user. A save is a
    /// <c>!type:CFSaveOrEffect</c> here (Frightful Presence).
    /// </summary>
    [DataField]
    public List<CFEffect> OnEnter = new();

    /// <summary>Run on a creature as it goes out, or as the aura ends around it.</summary>
    [DataField]
    public List<CFEffect> OnLeave = new();

    /// <summary>Run on everyone inside every <see cref="PulseSeconds"/>, and first as the effect starts working.</summary>
    [DataField]
    public List<CFEffect> Pulse = new();

    [DataField]
    public float PulseSeconds = 6f;

    /// <summary>
    /// After <see cref="OnEnter"/> has run on a creature, it does not run on that creature again for this long, however
    /// often it comes back. 0 runs it every time.
    /// </summary>
    [DataField]
    public float ImmunitySeconds;

    /// <summary>
    /// Only a creature that can make the owner out, with nothing solid between them, counts as inside.
    /// </summary>
    [DataField]
    public bool NeedsSight;

    /// <summary>
    /// What <see cref="OnEnter"/>, <see cref="OnLeave"/> and <see cref="Pulse"/> are, for saves and immunities: a
    /// creature immune to one of these is left alone.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<CFTraitPrototype>> Traits = new();

    /// <summary>False draws no border for this effect, as for a monster's presence that would give away where it is.</summary>
    [DataField]
    public bool Ring = true;
}

/// <summary>
/// One effect of an aura as it runs on one creature: which effect, who is inside it now, and when it ends. Made by
/// <see cref="CFAuraSystem"/>, kept on <see cref="CFAuraComponent.Entries"/>, and never saved or sent.
/// </summary>
public sealed class CFAuraEntry
{
    /// <summary>
    /// What added it, a colon, and a number, as <c>feat:CFAuraofCourage:3</c>. Its bonuses are filed under it, and
    /// <see cref="CFAuraSystem.Remove"/> takes away everything one source added.
    /// </summary>
    public string Id = string.Empty;

    public CFAuraEffect Effect = default!;

    /// <summary>When it ends by itself. <see cref="TimeSpan.MaxValue"/> lasts as long as the aura.</summary>
    public TimeSpan Until = TimeSpan.MaxValue;

    public HashSet<EntityUid> Inside = new();

    /// <summary>Until when <see cref="CFAuraEffect.OnEnter"/> leaves each creature alone. Null until it is needed.</summary>
    public Dictionary<EntityUid, TimeSpan>? Immune;

    public TimeSpan NextPulse;

    /// <summary>
    /// The spell action this emanation is (Bless, Bane): a creature that comes inside is resolved against it, and what it
    /// left on the creature ends as the creature goes out.
    /// </summary>
    public EntityUid? Spell;

    /// <summary>What <see cref="CFCounteractSystem"/> files that spell's effects under.</summary>
    public string? SpellKey;

    /// <summary>
    /// Whether the spell took hold of each creature that has come inside. A creature rolls once for one casting.
    /// </summary>
    public Dictionary<EntityUid, bool>? Resolved;

    /// <summary>It has been taken out of its aura. A check already under way then leaves it alone.</summary>
    public bool Ended;
}

/// <summary>
/// An emanation that follows a creature. Everything it does is in <see cref="Entries"/>, which <c>CFGrantAura</c>, a
/// composition and a lasting emanation spell add to.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFAuraComponent : Component
{
    [DataField, AutoNetworkedField]
    public int SizeFeet = 15;

    /// <summary>The aura is doing something right now, so the client draws its border.</summary>
    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>The sizes in feet of the effects helping allies right now, one border each.</summary>
    [DataField, AutoNetworkedField]
    public List<int> AllySizes = new();

    /// <summary>The sizes in feet of the effects working on enemies right now, one border each, in another colour.</summary>
    [DataField, AutoNetworkedField]
    public List<int> EnemySizes = new();

    /// <summary>A Commander can move the banner's aura to their animal without moving other effects.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? BannerBearer;

    [DataField, AutoNetworkedField]
    public int CarriedBannerFeet;

    /// <summary>
    /// What the aura does by its prototype, as a monster's has. Everything added in play, by a grant, a composition or a
    /// spell, is only in <see cref="Entries"/>.
    /// </summary>
    [DataField]
    public List<CFAuraEffect> Effects = new();

    /// <summary>
    /// Every effect running in the aura. Read it through <see cref="CFAuraSystem.Entries"/>, which first puts
    /// <see cref="Effects"/> in it.
    /// </summary>
    [ViewVariables]
    public List<CFAuraEntry> Entries = new();

    /// <summary><see cref="Effects"/> are in <see cref="Entries"/>.</summary>
    public bool Seeded;

    /// <summary>The number the next entry's id ends in.</summary>
    public int NextId;

    /// <summary>The aura is being checked right now, so a check that an effect sets off waits for the next one.</summary>
    public bool Refreshing;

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
