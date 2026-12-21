using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Companions;

public enum CFSupportAid : byte
{
    None,
    Cover,
    Climb,
    Shove,
    Foliage,
    Terrain,
    Beetle,
    Spit,
    Draw,
    Fetch,
    Dander,
}

/// <summary>The mechanical part of a pet's support entry.</summary>
[DataDefinition]
public sealed partial class CFCompanionSupport
{
    [DataField] public CFSupportAid Aid;
    [DataField] public bool Mounted;
    [DataField] public bool Charge;
    [DataField] public bool Once;
    [DataField] public bool Prone;
    [DataField] public int AttackBonus;
    [DataField] public CFConditionKind? Condition;
    [DataField] public float Seconds = 6f;
    [DataField] public int BleedDie;
    [DataField] public ProtoId<CFDamageTypePrototype>? DamageType;
    [DataField] public int Die;
    [DataField] public bool Scales = true;
}

[RegisterComponent]
public sealed partial class CFCompanionSupportActionComponent : Component
{
    [DataField] public bool Push;
    [DataField] public CFSupportAid TargetAid;
}

/// <summary>On the owner. The pet must still be alive, nearby and bonded when the Strike lands.</summary>
[RegisterComponent]
public sealed partial class CFCompanionSupportComponent : Component
{
    public EntityUid Pet;
    public CFCompanionSupport Benefit = default!;
    public bool Push;
    public float MovedFeet;
    public TimeSpan Until;
}
