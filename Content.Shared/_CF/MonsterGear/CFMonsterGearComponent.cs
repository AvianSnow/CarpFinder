using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.MonsterGear;

[Serializable, NetSerializable]
public enum CFGearKind : byte
{
    Weapon,
    Armor,
}

/// <summary>
/// A weapon or armor refined with monster parts. What refining gives is written to the item's rune components, so
/// everything that reads those works. An item with this takes no item runes. <see cref="CFMonsterGearSystem"/> runs it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFMonsterGearComponent : Component
{
    /// <summary>The worth of the parts refined into it, in copper.</summary>
    [DataField, AutoNetworkedField]
    public int Refined;

    [DataField, AutoNetworkedField]
    public List<CFImbuedPower> Powers = new();
}

/// <summary>One power in an item and the parts that went into it.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class CFImbuedPower
{
    [DataField(required: true)]
    public ProtoId<CFImbuedPowerPrototype> Power;

    /// <summary>The creature type a bane is against, or null.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? Against;

    [DataField]
    public int Copper;
}

/// <summary>A power monster parts put in gear: an element or a bane, by the might or the technique path.</summary>
[Prototype("imbuedPower")]
public sealed partial class CFImbuedPowerPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Its name. <c>$kind</c> is the damage type or the creature type.</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public CFGearKind Gear = CFGearKind.Weapon;

    /// <summary>The energy: parts fit from a monster with this trait or that deals this damage. Armor resists it.</summary>
    [DataField]
    public ProtoId<CFDamageTypePrototype>? DamageType;

    /// <summary>A bane: the creature types it can be against. Parts fit from a creature of the type chosen.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> Against = new();

    /// <summary>What it does by level. Only the highest one reached works.</summary>
    [DataField]
    public List<CFImbuedTier> Tiers = new();

    public CFImbuedTier? TierAt(int level)
    {
        CFImbuedTier? best = null;
        foreach (var tier in Tiers)
        {
            if (tier.Level <= level && (best == null || tier.Level > best.Level))
                best = tier;
        }

        return best;
    }

    public CFImbuedTier? NextTier(int level)
    {
        CFImbuedTier? next = null;
        foreach (var tier in Tiers)
        {
            if (tier.Level > level && (next == null || tier.Level < next.Level))
                next = tier;
        }

        return next;
    }
}

[DataDefinition]
public sealed partial class CFImbuedTier
{
    [DataField(required: true)]
    public int Level;

    [DataField(required: true)]
    public LocId Summary;

    /// <summary>Run on a creature the weapon hits. Damage of the type <c>Bludgeoning</c> becomes the weapon's own for a bane.</summary>
    [DataField]
    public List<CFEffect> OnHit = new();

    [DataField]
    public List<CFEffect> OnCriticalHit = new();
}
