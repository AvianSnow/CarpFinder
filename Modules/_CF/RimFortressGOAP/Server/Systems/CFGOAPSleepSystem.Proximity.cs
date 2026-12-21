using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Sleep;

public sealed partial class CFGOAPSleepSystem
{
    private TimeSpan? _campSample;
    private List<MapCoordinates> _campPlayers = new();

    // Share a snapshot among all tribes. AlwaysAwake tribes still tend their crops and eat
    // offscreen, but optional camp scenes only run in range of a living player.
    internal bool InCampRange(Entity<CFGOAPComponent> ent)
    {
        if (_campSample != _timing.CurTime)
        {
            _campSample = _timing.CurTime;
            _campPlayers = PlayerPositions();
        }

        return IsPlayerNear(ent, ent.Comp, _campPlayers);
    }

    internal bool CanRunCampAction(Entity<CFGOAPComponent> ent)
    {
        return ent.Comp.Awake && !ent.Comp.Paused && Manages(ent) && !IsBusy(ent);
    }
}
