using Robust.Shared.GameStates;

namespace Content.Shared.CF.Character;

/// <summary>Senses beyond normal sight, from <see cref="Grants.CFGrantSense"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSensesComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool LowLightVision;

    [DataField, AutoNetworkedField]
    public bool Darkvision;

    [DataField, AutoNetworkedField]
    public bool GreaterDarkvision;

    [DataField, AutoNetworkedField]
    public bool DefiesDarkness;

    /// <summary>The reach of the longest imprecise sense. An undetected creature inside it is only hidden.</summary>
    [DataField, AutoNetworkedField]
    public int ImpreciseFeet;

    /// <summary>A shark's imprecise scent extends to a mile for blood in the water.</summary>
    [DataField, AutoNetworkedField]
    public bool BloodScent;

    [DataField, AutoNetworkedField]
    public int PreciseScentFeet;

    [DataField, AutoNetworkedField]
    public int FoeScentFeet;

    [DataField, AutoNetworkedField]
    public int EcholocationFeet;

    [DataField, AutoNetworkedField]
    public int ImpreciseEchoFeet;

    [DataField, AutoNetworkedField]
    public int MotionSenseFeet;

    [DataField, AutoNetworkedField]
    public bool Sightless;

    [DataField, AutoNetworkedField]
    public bool SeeThroughSmoke;

    [DataField, AutoNetworkedField]
    public bool SeeThroughRain;

    /// <summary>
    /// An imprecise sense that lasts a moment, from <c>CFBriefSenseEffect</c> (Antennae Sense): it counts as
    /// <see cref="ImpreciseFeet"/> does until <see cref="BriefUntil"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int BriefFeet;

    [DataField, AutoNetworkedField]
    public TimeSpan BriefUntil;
}

public enum CFSense : byte
{
    LowLightVision,
    Darkvision,
    Scent,
    Tremorsense,
    Smokeworker,
    Stormtossed,
    GreaterDarkvision,
    DefyDarkness,
}
