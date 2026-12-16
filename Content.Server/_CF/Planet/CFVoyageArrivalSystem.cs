using Content.Shared.Shuttles.Systems;
using Content.Shared.Timing;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Timing;

namespace Content.Server.CF.Planet;

/// <summary>
/// Keeps an airship in hyperspace while the voyage world it flies to is still being built, so arriving does not lag.
/// The hold ends at <see cref="MaxHold"/> even if the world never finishes.
/// </summary>
public sealed partial class CFVoyageArrivalSystem : EntitySystem
{
    /// <summary>The longest a ship is held.</summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromSeconds(120);

    [Dependency] private CFPlanetBelowSystem _planet = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Whether a ship should stay in hyperspace.</summary>
    public static bool ShouldHold(bool busy, TimeSpan heldFor, TimeSpan max)
    {
        return busy && heldFor < max;
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<FTLComponent>();
        while (query.MoveNext(out var uid, out var ftl))
        {
            if (ftl.State != FTLState.Travelling)
            {
                RemCompDeferred<CFHeldInFtlComponent>(uid);
                continue;
            }

            var map = _transform.GetMap(ftl.TargetCoordinates);
            if (map == null || !TryComp(map.Value, out CFPlanetBelowComponent? below) || !_planet.Busy(below))
                continue;

            var held = EnsureComp<CFHeldInFtlComponent>(uid);
            if (held.GaveUp)
                continue;

            if (held.Since == TimeSpan.Zero)
                held.Since = _timing.CurTime;

            if (!ShouldHold(true, _timing.CurTime - held.Since, MaxHold))
            {
                held.GaveUp = true;
                Log.Warning($"The world {ToPrettyString(map.Value)} was still building after {MaxHold.TotalSeconds} seconds, so {ToPrettyString(uid)} arrives anyway.");
                continue;
            }

            ftl.StateTime = StartEndTime.FromCurTime(_timing, 1f);
        }
    }
}
