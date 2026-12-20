using Content.Shared.CF.Adventure;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.Airship;

/// <summary>How fast a helm lets its airship fly.</summary>
[Serializable, NetSerializable]
public enum CFAirshipSpeedMode : byte
{
    /// <summary>Slow, for coming alongside a quay or another ship.</summary>
    Docking,

    /// <summary>Ordinary flying. What a ship starts in.</summary>
    Cruise,

    /// <summary>As fast as the ship can go.</summary>
    Full,
}

/// <summary>
/// The speed mode of an airship, on the ship's grid so every helm aboard agrees. Given the first time a helm on
/// the ship is opened. <c>CFAirshipHelmSystem</c> on the server turns the mode into the ship's top speed.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFAirshipHelmComponent : Component
{
    [DataField, AutoNetworkedField]
    public CFAirshipSpeedMode Mode = CFAirshipSpeedMode.Cruise;

    /// <summary>Top speed in tiles a second while docking.</summary>
    [DataField]
    public float DockingSpeed = 3f;

    /// <summary>Top speed in tiles a second while cruising.</summary>
    [DataField]
    public float CruiseSpeed = 12f;

    /// <summary>The ship's own top speed, noted when this component is added. 0 until then.</summary>
    [DataField]
    public float FullSpeed;
}

/// <summary>
/// On an airship while it rises or sinks a level. Timed climbs are automatic; pilot-controlled climbs read held
/// vertical lift input and ease to the nearest level when it is released. Pilot-controlled movement uses a temporary
/// transit map so the client can draw both adjacent z-levels at fractional depth; timed climbs keep the existing scale.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CFAirshipClimbComponent : Component
{
    /// <summary>1 to rise a level, -1 to sink one.</summary>
    [DataField, AutoNetworkedField]
    public int Offset = 1;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndsAt;

    /// <summary>How long the whole climb takes, so the client can tell how far along it is and draw it to scale.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration;

    /// <summary>Whether this climb is currently controlled by held pilot lift input.</summary>
    [DataField, AutoNetworkedField]
    public bool PilotControlled;

    /// <summary>Height through the gap to the level above, from 0 to 1.</summary>
    [DataField, AutoNetworkedField]
    public float Progress;

    /// <summary>Vertical speed in levels per second.</summary>
    [DataField, AutoNetworkedField]
    public float VerticalSpeed;

    /// <summary>The helm the order came from, where a refusal at the end is shown.</summary>
    [DataField]
    public EntityUid? Helm;
}

/// <summary>A helm's up or down arrow, sent on <see cref="ShuttleConsoleUiKey.Key"/>.</summary>
[Serializable, NetSerializable]
public sealed class CFAirshipLevelMessage(bool up) : BoundUserInterfaceMessage
{
    public readonly bool Up = up;
}

/// <summary>A helm's speed button, sent on <see cref="ShuttleConsoleUiKey.Key"/>.</summary>
[Serializable, NetSerializable]
public sealed class CFAirshipSpeedMessage(CFAirshipSpeedMode mode) : BoundUserInterfaceMessage
{
    public readonly CFAirshipSpeedMode Mode = mode;
}

/// <summary>
/// A helm's Land button (<see cref="Land"/> true) or Take off button (false), sent on <see cref="ShuttleConsoleUiKey.Key"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFAirshipLandMessage(bool land) : BoundUserInterfaceMessage
{
    public readonly bool Land = land;
}


/// <summary>Starts or stops held vertical lift from a helm control.</summary>
[Serializable, NetSerializable]
public sealed class CFAirshipVerticalInputMessage(int direction, bool pressed) : BoundUserInterfaceMessage
{
    public readonly int Direction = Math.Clamp(direction, -1, 1);
    public readonly bool Pressed = pressed;
}
