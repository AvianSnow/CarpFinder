using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// A creature over an opening to the level below. Until <see cref="Ends"/> its z-gravity is off, so it stays at floor
/// height; then the server rolls for it: the Reflex save at a hole in a floor, or Grab an Edge over open air. The
/// component stays, <see cref="Expired"/>, while it falls, so crossing more of the opening does not start it again,
/// and goes once it is over floor. <see cref="CFLedgeGraceSystem"/> runs it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class CFLedgeGraceComponent : Component
{
    /// <summary>When the roll is made: at once at a hole in a floor, after the grace over open air.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Ends;

    /// <summary>It was not held: gravity is back and it falls. The marker goes once it is over floor again.</summary>
    [DataField, AutoNetworkedField]
    public bool Expired;

    /// <summary>A creature with the Flying trait: it is held up for as long as it can act, and never rolls.</summary>
    [DataField, AutoNetworkedField]
    public bool Forever;

    /// <summary>Remove air movement on landing only when this system granted it.</summary>
    public bool GaveAirMovement;

    /// <summary>
    /// There is no floor on the level straight below: an island's edge or a ship's deck in flight, not a hole in a
    /// floor. The server's, decided as the marker is added.
    /// </summary>
    [ViewVariables]
    public bool OpenAir;
}
