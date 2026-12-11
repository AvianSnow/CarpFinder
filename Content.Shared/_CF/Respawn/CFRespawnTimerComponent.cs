using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.Respawn;

/// <summary>
/// On a ghost: when its player may respawn. Set as the ghost appears, so the wait is counted from becoming a ghost.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CFRespawnTimerComponent : Component
{
    /// <summary>How long a new ghost waits before it may respawn.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ReadyAt;
}
