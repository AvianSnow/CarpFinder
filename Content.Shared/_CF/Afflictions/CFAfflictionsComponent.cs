using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Afflictions;

/// <summary>Afflictions running on a creature. Server-only state.</summary>
[RegisterComponent]
public sealed partial class CFAfflictionsComponent : Component
{
    [DataField]
    public List<CFActiveAffliction> Active = new();
}

[DataDefinition]
public sealed partial class CFActiveAffliction
{
    [DataField]
    public ProtoId<CFAfflictionPrototype> Id;

    /// <summary>Current stage, from 1. Zero during the onset.</summary>
    [DataField]
    public int Stage;

    /// <summary>The stage the onset leads to.</summary>
    [DataField]
    public int PendingStage;

    [DataField] public TimeSpan AcquiredAt;

    /// <summary>When the onset ends or the next save is due.</summary>
    [DataField]
    public TimeSpan NextTick;

    [DataField]
    public TimeSpan NextExposure;

    /// <summary>One successful recovery save toward the pair needed for a virulent affliction.</summary>
    [DataField]
    public bool RecoveryStarted;

    /// <summary>Treat Poison or Treat Disease: a circumstance bonus, or penalty, to the next save. Then it is gone.</summary>
    [DataField]
    public int TreatBonus;

    /// <summary>The worst persistent sickness reached during this infection.</summary>
    [DataField]
    public int SickenedUntilCured;

    /// <summary>Cleanse Affliction can lower the stage only once during this infection.</summary>
    [DataField]
    public bool CleansedStage;

    /// <summary>A stronger infused dose can raise the DC for the duration of this case.</summary>
    [DataField] public int InfusedDc;

    /// <summary>A Toxicologist can substitute acid damage when the dose takes effect.</summary>
    [DataField] public bool Acid;

    /// <summary>When the affliction's maximum duration runs out. Zero is never.</summary>
    [DataField]
    public TimeSpan EndsAt;
}
