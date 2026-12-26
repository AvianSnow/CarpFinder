using Robust.Client.State;
using Robust.Shared.Timing;

namespace Content.Client.CF.Performance;

/// <summary>
/// Writes to the client's log how long the game stood still whenever two frames are more than a second apart. The
/// engine only says "Cannot keep up", with neither how long nor where. <see cref="CFSlowStep"/> lines just before one
/// say what it was doing; none means it was the drawing, the driver or the network.
/// </summary>
public sealed partial class CFFreezeLogSystem : EntitySystem
{
    private static readonly TimeSpan Freeze = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IStateManager _state = default!;

    private TimeSpan? _lastFrame;

    protected override string SawmillName => "cf.freeze";

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        if (_lastFrame is { } last && now - last > Freeze)
            Log.Info($"The game stood still for {(now - last).TotalSeconds:0.0} seconds in {_state.CurrentState.GetType().Name}, with {EntityManager.EntityCount} entities.");

        _lastFrame = now;
    }
}
