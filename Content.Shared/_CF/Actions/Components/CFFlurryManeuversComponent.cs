namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFFlurryManeuversComponent : Component
{
    [DataField] public bool Followup;
}

/// <summary>One paid Flurry attack remains. The second target and maneuver can be different.</summary>
[RegisterComponent]
public sealed partial class CFFlurryPendingComponent : Component
{
    public EntityUid Source;
    public EntityUid Followup;
    public bool FirstWasStrike;
    public int Attacks;
    public TimeSpan Expires;
}

[ByRefEvent]
public readonly record struct CFFlurryRepositionEvent(EntityUid Target, EntityUid Source, int Feet);

/// <summary>Discard any unused placement before the next attack or when the activity ends.</summary>
[ByRefEvent]
public readonly record struct CFFlurryContinueEvent();
