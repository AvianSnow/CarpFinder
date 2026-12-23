using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Actions;

/// <summary>
/// Makes an action a stance. What the stance does is all data here, read by <see cref="CFStanceSystem"/>.
/// Parent an action on <c>CFActStanceBase</c> and grant it with <c>CFGrantAction</c>.
/// </summary>
[RegisterComponent]
public sealed partial class CFStanceComponent : Component
{
    /// <summary>The stance can only be entered, and only lasts, while no armor is worn.</summary>
    [DataField]
    public bool RequiresUnarmored;

    /// <summary>Needs a ranged weapon in hand, and ends when the creature lets go of its last one.</summary>
    [DataField]
    public bool RequiresRangedWeapon;

    /// <summary>Needs a melee weapon in hand.</summary>
    [DataField]
    public bool RequiresMeleeWeapon;

    [DataField]
    public bool RequiresHaft;

    /// <summary>Needs a hand free.</summary>
    [DataField]
    public bool RequiresFreeHand;

    /// <summary>Exactly one one-handed melee weapon, with all other hands empty.</summary>
    [DataField]
    public bool RequiresDuelingWeapon;

    /// <summary>Needs a shield in hand that is not broken.</summary>
    [DataField]
    public bool RequiresShield;

    /// <summary>Lasts as long as the stance does.</summary>
    [DataField]
    public List<CFStanceBonus> Bonuses = new();

    /// <summary>Replaces the creature's fists while in the stance.</summary>
    [DataField]
    public CFStanceAttack? Attack;

    /// <summary>The stance's <see cref="Attack"/> is the only Strike the creature can make.</summary>
    [DataField]
    public bool OnlyStanceStrikes;

    /// <summary>The most Dexterity that counts toward AC.</summary>
    [DataField]
    public int? DexCap;

    /// <summary>Ignore volley and add 2 damage inside the first range increment (Point-Blank Stance).</summary>
    [DataField]
    public bool PointBlank;

    /// <summary>
    /// This much of each stretch of difficult terrain is crossed at full Speed (Dragon Stance's first square).
    /// <c>CFTerrainSystem</c> reads it.
    /// </summary>
    [DataField]
    public int FreeTerrainFeet;

    /// <summary>
    /// Channeler's Stance: an apparition or vessel spell deals its rank more damage, and one that restores Hit Points heals
    /// its rank more. <c>CFEffectSystem.PotencyBonus</c> reads it.
    /// </summary>
    [DataField]
    public bool Channeler;
}

[DataDefinition]
public sealed partial class CFStanceBonus
{
    [DataField(required: true)]
    public CFBonusStat Stat;

    [DataField(required: true)]
    public CFBonusType Type;

    /// <summary>Negative for a penalty.</summary>
    [DataField(required: true)]
    public int Value;

    /// <summary>With <see cref="CFBonusStat.SkillChecks"/>, the bonus only counts for this skill (Stumbling Stance's Feint).</summary>
    [DataField]
    public string? Skill;
}

[DataDefinition]
public sealed partial class CFStanceAttack
{
    [DataField]
    public int Dice = 1;

    [DataField(required: true)]
    public int Die;

    [DataField(required: true)]
    public string DamageType = string.Empty;

    [DataField]
    public List<ProtoId<CFTraitPrototype>> Traits = new();

    /// <summary>Wolf jaws gain the trip trait only against a foe the user is flanking.</summary>
    [DataField]
    public bool TripWhileFlanking;

    /// <summary>A critical hit that deals damage also deals one die of this size as persistent bleed (Tiger Stance).</summary>
    [DataField]
    public int CriticalBleedDie;
}

/// <summary>On a creature that has used a stance. It stays after the stance ends, to keep the wait for the next one.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFActiveStanceComponent : Component
{
    /// <summary>The action prototype of the stance the creature is in. Null when it is in none.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? Stance;

    /// <summary>The temporary action also represents the haft for weapon proficiency and critical specialization.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? HaftStrike;

    /// <summary>A stance action cannot be used again before this time.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan NextStance;

    // Server deadline for the single breath taken on entering Flood Stance.
    public TimeSpan FloodUntil;
    public bool InDisarmingStance => Stance?.Id == "CFActDisarmingStance";
    public bool InFloodStance => Stance?.Id == "CFActFloodStance";
}
