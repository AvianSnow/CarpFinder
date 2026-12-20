using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.CF.Rest;

/// <summary>Tracks a single uninterrupted sleep in a bed.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFBedSleepComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WakeAt;
}
