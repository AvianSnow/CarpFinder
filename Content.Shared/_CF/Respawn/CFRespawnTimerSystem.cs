using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Respawn;

/// <summary>A ghost waits before it may respawn, and agrees to the New Life rule first.</summary>
public sealed partial class CFRespawnTimerSystem : EntitySystem
{
    /// <summary>What a player types to agree to the New Life rule.</summary>
    public const string Phrase = "NEWLIFERULE";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFRespawnTimerComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Wait;
        Dirty(ent);
    }

    /// <summary>How long this body still has to wait. Zero for anything that is not a waiting ghost.</summary>
    public TimeSpan Remaining(EntityUid? uid)
    {
        if (uid == null || !TryComp<CFRespawnTimerComponent>(uid, out var timer))
            return TimeSpan.Zero;

        var left = timer.ReadyAt - _timing.CurTime;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Whether what was typed agrees to the New Life rule. Case and spaces around it do not matter.</summary>
    public static bool Agrees(string? typed)
    {
        return typed != null && string.Equals(typed.Trim(), Phrase, StringComparison.OrdinalIgnoreCase);
    }
}
