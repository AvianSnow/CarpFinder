using Robust.Shared.GameStates;

namespace Content.Shared.CF.Companions;

[RegisterComponent]
public sealed partial class CFGallopActionComponent : Component;

/// <summary>A horse's two Strides at increased Speed. Only the current speed bonus needs prediction.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFGallopComponent : Component
{
    public const int SpeedBonus = 10;

    [AutoNetworkedField]
    public bool Active;

    public EntityUid? Action;
    public TimeSpan ReadyAt;
    public float RemainingFeet;
}
