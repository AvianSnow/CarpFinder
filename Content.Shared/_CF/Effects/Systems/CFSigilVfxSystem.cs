using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>Sigils drawn on the ground for a while (<see cref="CFSigilVfxComponent"/>).</summary>
public sealed partial class CFSigilVfxSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    /// Draws a sigil at a place. It is whole for <paramref name="whole"/>, counting the time it takes to draw
    /// itself in, and then comes apart. Null on the client, or if the prototype is no sigil.
    /// </summary>
    public EntityUid? Spawn(EntProtoId prototype, EntityCoordinates coordinates, TimeSpan whole)
    {
        if (!_net.IsServer)
            return null;

        var uid = SpawnAttachedTo(prototype, coordinates);
        if (!TryComp(uid, out CFSigilVfxComponent? sigil))
        {
            Del(uid);
            return null;
        }

        sigil.StartedAt = _timing.CurTime;
        sigil.EndsAt = sigil.StartedAt + whole + VanishTime(sigil);
        Dirty(uid, sigil);
        Despawn(uid, sigil);
        return uid;
    }

    /// <summary>Makes a sigil come apart now, if it has not begun to already.</summary>
    public void End(EntityUid uid)
    {
        if (!_net.IsServer || TerminatingOrDeleted(uid) || !TryComp(uid, out CFSigilVfxComponent? sigil))
            return;

        var end = _timing.CurTime + VanishTime(sigil);
        if (end >= sigil.EndsAt)
            return;

        sigil.EndsAt = end;
        Dirty(uid, sigil);
        Despawn(uid, sigil);
    }

    /// <summary>How long a sigil takes to come apart.</summary>
    public static TimeSpan VanishTime(CFSigilVfxComponent sigil)
    {
        return TimeSpan.FromSeconds(sigil.Vanish.Count * sigil.FrameTime);
    }

    private void Despawn(EntityUid uid, CFSigilVfxComponent sigil)
    {
        // A little after the last state, so a client a moment behind still shows it.
        var left = (float) (sigil.EndsAt - _timing.CurTime).TotalSeconds;
        EnsureComp<TimedDespawnComponent>(uid).Lifetime = Math.Max(0.1f, left + 0.3f);
    }
}
