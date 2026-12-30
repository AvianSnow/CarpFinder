using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Fundamental and property runes etched on a weapon.
/// Potency is an item bonus to attack rolls; striking adds weapon damage dice.
/// A weapon holds as many property runes as its potency.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFWeaponRunesComponent : Component
{
    /// <summary>+1 to +3.</summary>
    [DataField, AutoNetworkedField]
    public int Potency;

    /// <summary>1 striking, 2 greater striking, 3 major striking: that many extra weapon damage dice.</summary>
    [DataField, AutoNetworkedField]
    public int Striking;

    [DataField, AutoNetworkedField]
    public List<ProtoId<CFPropertyRunePrototype>> Property = new();
}

/// <summary>
/// Fundamental runes etched on armor. Potency is an item bonus to AC; resilient is an item bonus to saves.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFArmorRunesComponent : Component
{
    /// <summary>+1 to +3 item bonus to AC.</summary>
    [DataField, AutoNetworkedField]
    public int Potency;

    /// <summary>1 resilient, 2 greater, 3 major: +1 to +3 item bonus to saving throws.</summary>
    [DataField, AutoNetworkedField]
    public int Resilient;

    /// <summary>Property runes. As many work as the potency.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<CFPropertyRunePrototype>> Property = new();
}

/// <summary>A rune on clothes, shoes or a weapon that takes no property slot. An item holds one.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFAccessoryRuneComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<CFPropertyRunePrototype> Rune;
}

/// <summary>A reinforcing rune on a shield, and the shield's own numbers under it, so a better rune starts from them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFReinforcingRuneComponent : Component
{
    /// <summary>1 minor, 2 lesser, 3 moderate.</summary>
    [DataField, AutoNetworkedField]
    public int Grade;

    [DataField]
    public int Hardness;

    [DataField]
    public int MaxHp;

    [DataField]
    public int BrokenThreshold;
}

/// <summary>What a property rune can be put on.</summary>
public enum CFRuneHost : byte
{
    Weapon,
    Armor,

    /// <summary>Anything worn that is not armor.</summary>
    Clothing,
    Footwear,

    /// <summary>A clan dagger. It takes none of the dagger's property slots.</summary>
    ClanDagger,
}

/// <summary>What a rune gives whoever wears or holds the item it is on, as <see cref="CFWornMagicComponent"/> does.</summary>
[DataDefinition]
public sealed partial class CFRuneMagic
{
    [DataField]
    public List<CFWornBonus> Bonuses = new();

    [DataField]
    public List<CFActiveResistance> Resistances = new();

    [DataField]
    public List<EntProtoId> Actions = new();

    [DataField]
    public List<CFReaction> Reactions = new();

    [DataField]
    public ComponentRegistry WearerHas = new();

    [DataField]
    public bool WaterWalking;
}

/// <summary>The item's runes have changed. Raised on it.</summary>
[ByRefEvent]
public readonly record struct CFRunesChangedEvent;

/// <summary>
/// A property rune. A weapon's effects run on the target after a Strike with the weapon hits, with the Strike's degree,
/// so a <c>CFDamageEffect</c> here doubles on a critical hit. What a rune does for its bearer, on armor or a weapon, is
/// <see cref="Bearer"/>.
/// </summary>
[Prototype("cfPropertyRune")]
public sealed partial class CFPropertyRunePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name { get; private set; } = "";

    [DataField]
    public int Level;

    [DataField]
    public CFRarity Rarity = CFRarity.Common;

    /// <summary>Price in copper pieces.</summary>
    [DataField]
    public int Price;

    [DataField]
    public string Summary { get; private set; } = "";

    /// <summary>What it goes on.</summary>
    [DataField]
    public CFRuneHost On = CFRuneHost.Weapon;

    /// <summary>Grades of one rune share a family. A higher one replaces a lower, and an item never has two.</summary>
    [DataField]
    public string? Family;

    /// <summary>Only a melee weapon.</summary>
    [DataField]
    public bool MeleeOnly;

    /// <summary>Only a weapon with the thrown trait.</summary>
    [DataField]
    public bool ThrownOnly;

    /// <summary>Only a weapon that deals one of these types of damage. Empty means any.</summary>
    [DataField]
    public List<string> DamageTypes = new();

    /// <summary>Only a weapon with this trait.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? NeedsTrait;

    /// <summary>Only armor of these categories. Empty means any.</summary>
    [DataField]
    public List<CFArmorCategory> Armor = new();

    /// <summary>The hit effects only work on a creature with one of these traits. Empty means any.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> Against = new();

    /// <summary>The hit effects run at most once in this long. 0 means every hit.</summary>
    [DataField]
    public float CooldownSeconds;

    /// <summary>What the hit effects are, for saves and immunities.</summary>
    [DataField]
    public HashSet<ProtoId<CFTraitPrototype>> EffectTraits = new();

    /// <summary>Traits the weapon has while it carries the rune.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> Traits = new();

    /// <summary>The weapon harms incorporeal creatures as if they had bodies.</summary>
    [DataField]
    public bool GhostTouch;

    /// <summary>The weapon's critical specialization does more.</summary>
    [DataField]
    public bool Grievous;

    /// <summary>What it does for whoever wears the armor or holds the weapon.</summary>
    [DataField]
    public CFRuneMagic? Bearer;

    /// <summary>Runs on every hit, critical or not.</summary>
    [DataField]
    public List<CFEffect> OnHit = new();

    /// <summary>Runs on a critical hit, after <see cref="OnHit"/>.</summary>
    [DataField]
    public List<CFEffect> OnCriticalHit = new();
}
