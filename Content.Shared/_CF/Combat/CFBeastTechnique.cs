namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFMaulerComponent : Component
{
    [DataField]
    public int Bonus = 2;
}

public enum CFBeastTechnique : byte
{
    Rush,
    BoarCharge,
    LurchingCharge,
    LeapingCharge,
    ScreechingAdvance,
    Coil,
    Worry,
    DraconicFrenzy,
}

/// <summary>Special melee actions available to both an NPC and its ghost controller.</summary>
[RegisterComponent]
public sealed partial class CFBeastTechniqueComponent : Component
{
    [DataField(required: true)]
    public CFBeastTechnique Technique;

    /// <summary>Some dragons have a different reaction, even though they share Draconic Frenzy.</summary>
    [DataField] public bool TwistingTail = true;

    public bool Prepared;
    public bool Coiled;
    public bool GrabOnHit;
}

/// <summary>Raised after paying for a normal swing. A two-action technique pays the remaining action itself.</summary>
[ByRefEvent]
public record struct CFBeastSwingEvent(IReadOnlySet<EntityUid> Targets, bool Handled = false);
