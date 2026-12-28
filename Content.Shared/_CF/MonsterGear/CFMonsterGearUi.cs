using Content.Shared.CF.Traits;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.MonsterGear;

[Serializable, NetSerializable]
public enum CFGearJob : byte
{
    Refine,
    Imbue,
    Salvage,
}

/// <summary>Asks the bench to work the parts lying on it into an item, or to take the item apart.</summary>
[Serializable, NetSerializable]
public sealed class CFWorkbenchGearMessage(
    NetEntity item,
    CFGearJob job,
    ProtoId<CFImbuedPowerPrototype>? power = null,
    ProtoId<CFTraitPrototype>? against = null) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
    public readonly CFGearJob Job = job;
    public readonly ProtoId<CFImbuedPowerPrototype>? Power = power;
    public readonly ProtoId<CFTraitPrototype>? Against = against;
}

/// <summary>A power the parts on the bench could go to now, and the copper it would gain.</summary>
[Serializable, NetSerializable]
public readonly record struct CFGearOffer(ProtoId<CFImbuedPowerPrototype> Power, ProtoId<CFTraitPrototype>? Against, int Gain);

/// <summary>
/// One weapon or armor on the bench. <see cref="Blocked"/> is the locale id of why it takes no parts.
/// <see cref="Gain"/> is what refining would add now.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct CFWorkbenchGearEntry(
    NetEntity Item,
    CFGearKind Kind,
    string? Blocked,
    int Copper,
    int Gain,
    List<CFImbuedPower> Powers,
    List<CFGearOffer> Offers);

[Serializable, NetSerializable]
public sealed class CFWorkbenchGearState(List<CFWorkbenchGearEntry> items, int levelCap, bool trained)
{
    public readonly List<CFWorkbenchGearEntry> Items = items;

    /// <summary>The user's level: no item goes higher in their hands.</summary>
    public readonly int LevelCap = levelCap;

    public readonly bool Trained = trained;
}

[Serializable, NetSerializable]
public sealed partial class CFGearDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public NetEntity Item;

    [DataField]
    public CFGearJob Job;

    [DataField]
    public ProtoId<CFImbuedPowerPrototype>? Power;

    [DataField]
    public ProtoId<CFTraitPrototype>? Against;

    public override DoAfterEvent Clone() => this;
}
