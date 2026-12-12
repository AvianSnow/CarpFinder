using Content.Client.Eye;
using Robust.Client.Player;

namespace Content.Client.CF.Adventure;

/// <summary>
/// For a player aboard a climbing airship, the world scales round the ship instead of the ship scaling: the camera's
/// drawn zoom is multiplied by the scale the ship is drawn at, so the ship and everyone on it look as ever and the
/// world, the levels below and the sky shrink away as it rises and grow toward it as it sinks. Someone not aboard
/// sees the ship scale, as <see cref="CFAirshipClimbVisualsSystem"/> draws it.
/// </summary>
/// <remarks>
/// Only <c>Eye.Zoom</c>, what is drawn, is written, and always worked out from <see cref="EyeComponent.Zoom"/>: that
/// is the player's own zoom, which <see cref="EyeLerpingSystem"/> reads and eases each tick, and the engine's
/// <c>SetZoom</c> skips writing the drawn zoom while it is unchanged, so a factor applied to the drawn zoom alone
/// would pile up. Off a climbing ship the drawn zoom is set back to the player's own, which the engine keeps them at.
/// </remarks>
public sealed partial class CFAirshipClimbZoomSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(EyeLerpingSystem));
        UpdatesAfter.Add(typeof(CFAirshipClimbVisualsSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_player.LocalEntity is not { } local ||
            !TryComp<EyeComponent>(local, out var eye) ||
            eye.Eye is not { } drawn)
        {
            return;
        }

        var factor = TryComp<CFAirshipClimbScaledComponent>(local, out var scaled) && scaled.Applied
            ? scaled.Factor
            : 1f;

        var zoom = eye.Zoom * factor;
        if (drawn.Zoom != zoom)
            drawn.Zoom = zoom;
    }
}
