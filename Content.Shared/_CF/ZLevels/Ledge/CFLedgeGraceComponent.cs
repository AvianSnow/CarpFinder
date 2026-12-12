using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// A creature over an opening to the level below. Until <see cref="Ends"/> its z-gravity is off, so it stays at floor
/// height and can get across or back; then it tries Grab an Edge and, failing, falls. The component stays,
/// <see cref="Expired"/>, while it falls, so crossing more of the opening does not start the grace again, and goes once
/// it is over floor. <see cref="CFLedgeGraceSystem"/> runs it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class CFLedgeGraceComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Ends;

    /// <summary>The grace is over: gravity is back and it falls.</summary>
    [DataField, AutoNetworkedField]
    public bool Expired;

    /// <summary>A Flying creature: the grace never ends.</summary>
    [DataField, AutoNetworkedField]
    public bool Forever;
}
