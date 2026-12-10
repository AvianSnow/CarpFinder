using Robust.Shared.GameStates;

namespace Content.Shared.CF.Effects;

/// <summary>
/// A sigil drawn on the ground: it draws itself in through <see cref="Appear"/>, stays on <see cref="Hold"/>, and
/// comes apart through <see cref="Vanish"/> as its time ends. Spawn one with <see cref="CFSigilVfxSystem.Spawn"/>
/// and end it sooner with <see cref="CFSigilVfxSystem.End"/>. Only for show: the client steps the sprite.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSigilVfxComponent : Component
{
    /// <summary>The sprite states it draws itself in with, in order.</summary>
    [DataField(required: true)]
    public List<string> Appear = new();

    /// <summary>The states it shows while whole, round and round.</summary>
    [DataField(required: true)]
    public List<string> Hold = new();

    /// <summary>The states it comes apart with, in order.</summary>
    [DataField(required: true)]
    public List<string> Vanish = new();

    /// <summary>Seconds each state of <see cref="Appear"/> and <see cref="Vanish"/> shows.</summary>
    [DataField]
    public float FrameTime = 0.08f;

    /// <summary>Seconds each state of <see cref="Hold"/> shows.</summary>
    [DataField]
    public float HoldFrameTime = 0.15f;

    /// <summary>How far it dims and brightens while whole, from 0 (steady) to 1.</summary>
    [DataField]
    public float Pulse = 0.25f;

    [DataField, AutoNetworkedField]
    public TimeSpan StartedAt;

    /// <summary>When the last of it is gone. It starts to come apart <see cref="Vanish"/> before this.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan EndsAt;
}
