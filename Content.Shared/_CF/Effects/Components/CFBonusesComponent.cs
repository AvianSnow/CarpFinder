using Content.Shared.CF.Checks;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Effects;

/// <summary>
/// Bonuses and penalties on a creature: timed ones such as bless, shield and heroism, and lasting ones from equipment
/// and character options. Only the bonuses reach the client, for the HUD and sheet. Read totals with <see cref="CFBonusSystem.Total"/>, which applies the remaster stacking rules.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(CFBonusSystem))]
public sealed partial class CFBonusesComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<CFActiveBonus> Bonuses = new();

    /// <summary>Save results made a degree better. Applied by <see cref="CFBonusSystem.UpgradeSave"/>.</summary>
    [DataField]
    public List<CFSaveUpgrade> SaveUpgrades = new();

    /// <summary>The next attack roll is rolled twice and the higher result used (sure strike). Until this time.</summary>
    [DataField]
    public TimeSpan FortuneUntil;

    /// <summary>Until this time the next saving throw is rolled twice, and the better result kept (Bit of Luck).</summary>
    [DataField]
    public TimeSpan SaveFortuneUntil;

    /// <summary>
    /// Until this time the next attack roll or skill check is rolled twice and the lower result used (Ill Omen).
    /// A fortune effect on the same roll cancels it.
    /// </summary>
    [DataField]
    public TimeSpan MisfortuneUntil;

    /// <summary>Every such roll until <see cref="MisfortuneUntil"/>, not only the next one (Ill Omen's critical failure).</summary>
    [DataField]
    public bool MisfortuneLasts;

    /// <summary>Non-zero while quickened or slowed has replaced the action cap.</summary>
    [DataField]
    public int ActionCap;

    [DataField]
    public TimeSpan ActionCapUntil;
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class CFActiveBonus
{
    [DataField]
    public CFBonusStat Stat;

    [DataField]
    public CFBonusType Type;

    /// <summary>Negative for a penalty.</summary>
    [DataField]
    public int Value;

    [DataField]
    public TimeSpan Expires;

    /// <summary>Set for bonuses from worn equipment. They last until the equipment changes, not for a time.</summary>
    [DataField]
    public CFEquipmentBonusSlot? Equipment;

    /// <summary>When set, this only counts against a source with this trait.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? Trait;

    /// <summary>When set on <see cref="CFBonusStat.SkillChecks"/>, this only counts for this skill.</summary>
    [DataField]
    public string? Skill;

    /// <summary>What added a bonus that can end early, such as a stance. See <see cref="CFBonusSystem.RemoveBonusesFrom"/>.</summary>
    [DataField]
    public string? Source;

    /// <summary>What the chat's Log calls it, already worded. A spell's or an aura's name comes from its source.</summary>
    [DataField]
    public string? Label;
}

/// <summary>One save result that becomes a degree better, such as a success against fear.</summary>
[DataDefinition]
public sealed partial class CFSaveUpgrade
{
    /// <summary>Grant that owns this upgrade. Innate upgrades have no source.</summary>
    [DataField]
    public string? Source;

    /// <summary>Null means every save.</summary>
    [DataField]
    public CFDefenseType? Save;

    /// <summary>When set, this only works against a source with this trait.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? Trait;

    [DataField]
    public CFDegree From = CFDegree.Success;

    /// <summary>Only while the creature has a shield raised (Shield Your Eyes).</summary>
    [DataField]
    public bool WhileShieldRaised;
}

/// <summary>Where a lasting equipment bonus comes from, so re-equipping replaces it instead of adding another.</summary>
public enum CFEquipmentBonusSlot : byte
{
    ArmorPotency,
    ArmorResilient,
}

/// <summary>What a bonus applies to.</summary>
public enum CFBonusStat : byte
{
    ArmorClass,
    AttackRoll,

    /// <summary>All saving throws.</summary>
    Saves,
    Perception,
    SkillChecks,

    /// <summary>Damage on melee Strikes (enlarge).</summary>
    MeleeDamage,

    /// <summary>Extra weapon damage dice on Strikes (runic weapon). Not a typed bonus: the highest applies.</summary>
    WeaponDice,

    /// <summary>Every damage roll: melee, ranged and spells. Counts as one stat with <see cref="MeleeDamage"/> for stacking.</summary>
    Damage,

    /// <summary>One save. Counts as one stat with <see cref="Saves"/> for stacking.</summary>
    Fortitude,
    Reflex,
    Will,

    /// <summary>All Speeds, in feet. <c>CFArmorSystem</c> reads it with the other Speed penalties.</summary>
    Speed,

    /// <summary>Athletics checks to Shove, Trip, Disarm, Grapple or Reposition.</summary>
    Maneuvers,

    /// <summary>The DC against someone Shoving, Tripping, Disarming, Grappling or Repositioning this creature.</summary>
    ManeuverDc,

    /// <summary>Extra Hit Points each time a spell heals this creature (Healer's Blessing).</summary>
    SpellHealing,

    /// <summary>Attack rolls of ranged Strikes only, on top of <see cref="AttackRoll"/> (Cover Fire).</summary>
    RangedAttackRoll,

    /// <summary>
    /// Acrobatics checks to Tumble Through only (Hummingbird Mothfolk). Counts as one stat with
    /// <see cref="SkillChecks"/> for stacking.
    /// </summary>
    TumbleThrough,

    /// <summary>The potency of unarmed attacks: an item bonus to their attack rolls that does not add to a weapon's (Runic Body).</summary>
    UnarmedPotency,

    /// <summary>Extra damage dice on unarmed attacks, as a striking rune would give (Runic Body). The highest applies.</summary>
    UnarmedDice,

    /// <summary>Survival checks to Track only (Tracker's Goggles). Counts as one stat with <see cref="SkillChecks"/>.</summary>
    Track,

    /// <summary>Athletics checks to High Jump and Long Jump only (Boots of Bounding). As <see cref="Track"/>.</summary>
    Jump,

    /// <summary>Thievery checks to Pick a Lock only (Skeleton Key). As <see cref="Track"/>.</summary>
    PickLock,

    /// <summary>Feet added to a Leap, in steps of 5.</summary>
    LeapFeet,

    /// <summary>Feet a fall counts as shorter.</summary>
    FallFeet,

    /// <summary>Added to both Bulk limits (Lifting Belt).</summary>
    BulkLimit,

    /// <summary>Hit Points added to what this creature's own Heal spells restore (staff of healing).</summary>
    HealSpells,

    /// <summary>Acrobatics to Balance only.</summary>
    Balance,

    /// <summary>Acrobatics to Escape and to Squeeze only (slick rune).</summary>
    Escape,
}

/// <summary>Bonuses of the same type do not stack: the highest bonus and the worst penalty of each type apply.</summary>
public enum CFBonusType : byte
{
    Status,
    Circumstance,
    Item,

    /// <summary>Untyped bonuses and penalties all stack.</summary>
    Untyped,
}
