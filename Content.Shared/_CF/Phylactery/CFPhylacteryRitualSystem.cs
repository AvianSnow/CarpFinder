using Content.Shared.Stunnable;

namespace Content.Shared.CF.Phylactery;

/// <summary>
/// A character in a Phylactery's ritual cannot get up. Both sides run this, so the client does not show it standing
/// and then being put back down.
/// </summary>
public sealed partial class CFPhylacteryRitualSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnStandAttempt(Entity<CFPhylacteryRitualComponent> ent, ref StandUpAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
