using Content.Shared.CF.Companions;
using Content.Shared.CF.GOAP;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Sensors;

/// <summary>
/// Facts for a creature that keeps a lair. <see cref="CFGOAPFact.Guarding"/> keeps it from closing on a far target, and
/// <see cref="CFGOAPFact.LeftLair"/> sends it home. Home is <see cref="CFGOAPComponent"/>'s, and "at home" is what the home
/// sensor says, so this runs after it.
/// </summary>
public sealed partial class CFGOAPLairSensorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFGOAPSystem _goap = default!;

    /// <summary>How much further from the creature a target must move between thinks to count as running away, in tiles.</summary>
    private const float GettingAway = 0.1f;

    /// <summary>A target that has not moved away for this long has stopped running.</summary>
    private static readonly TimeSpan StoppedAfter = TimeSpan.FromSeconds(1);

    /// <summary>What the sight sensor said about a target this think, which no longer holds once it is given up.</summary>
    private const CFGOAPFact ChaseFacts =
        CFGOAPFact.TargetVisible | CFGOAPFact.TargetInReach | CFGOAPFact.KnowsLkp | CFGOAPFact.AtLkp;

    [SubscribeLocalEvent(after: [typeof(CFGOAPSightSensorSystem), typeof(CFGOAPHomeSensorSystem)])]
    private void OnSense(ref CFGOAPSenseEvent args)
    {
        var creature = args.Creature;
        if (!TryComp(creature, out CFGOAPLairComponent? lair))
            return;

        if (args.Has(CFGOAPFact.TargetVisible) && creature.Comp.Target is { } target)
        {
            var distance = (_transform.GetMapCoordinates(target).Position - args.Here.Position).Length();
            if (distance > lair.EngageTiles)
                args.Facts |= CFGOAPFact.Guarding;
        }

        var now = _timing.CurTime;
        CheckGettingAway(creature, lair, ref args, now);

        // A companion its master sent at a creature keeps after it while that creature lives, within its order leash.
        // Pointing is an order.
        if (TryComp(creature, out CFCompanionComponent? companion) && companion.Target.IsValid() && !companion.Recalled)
        {
            var pastOrderLeash = lair.OrderLeashTiles > 0
                                 && _goap.TryGetHome(creature, out var master, anyLevel: true)
                                 && (master.MapId != args.Here.MapId
                                     || (master.Position - args.Here.Position).Length() > lair.OrderLeashTiles);
            if (!pastOrderLeash)
            {
                lair.AwaySince = null;
                lair.Returning = false;
                return;
            }

            GiveUp(creature, lair, companion.Target);
            args.Facts &= ~ChaseFacts;
        }

        if (args.Has(CFGOAPFact.AtHome))
        {
            lair.AwaySince = null;
            lair.Returning = false;
            return;
        }

        lair.AwaySince ??= now;
        // Another level is always too far: it was led up or down a stair.
        var tooFar = _goap.TryGetHome(creature, out var home, anyLevel: true)
                     && (home.MapId != args.Here.MapId || (home.Position - args.Here.Position).Length() > lair.LeashTiles);
        if (tooFar || now - lair.AwaySince.Value >= lair.ChaseTime)
            lair.Returning = true;

        if (lair.Returning)
            args.Facts |= CFGOAPFact.LeftLair;
    }

    /// <summary>
    /// Pursuit decay: a target out of reach that keeps running away, or is lost from sight, for
    /// <see cref="CFGOAPLairComponent.GiveUpSeconds"/> is given up. Running away means it moved further from where the
    /// creature stands now, so a runner as fast as its chaser counts. One that stops for <see cref="StoppedAfter"/> or
    /// comes into reach resets it.
    /// </summary>
    private void CheckGettingAway(Entity<CFGOAPComponent> creature, CFGOAPLairComponent lair, ref CFGOAPSenseEvent args,
        TimeSpan now)
    {
        if (lair.GiveUpSeconds <= TimeSpan.Zero || creature.Comp.Target is not { } target || args.Has(CFGOAPFact.TargetInReach))
        {
            ResetChase(lair);
            return;
        }

        // A new target starts with a clean slate: another creature's running is not this one's.
        if (lair.TrackedTarget != target)
        {
            ResetChase(lair);
            lair.TrackedTarget = target;
        }

        var fled = true;
        if (args.Has(CFGOAPFact.TargetVisible))
        {
            var position = _transform.GetMapCoordinates(target).Position;
            fled = lair.LastTargetPosition is { } last
                   && (position - args.Here.Position).Length() > (last - args.Here.Position).Length() + GettingAway;
            lair.LastTargetPosition = position;
        }

        // Out of sight counts as running away.
        if (fled)
        {
            lair.LastFledAt = now;
            lair.OutpacedSince ??= now;
        }
        else if (now - lair.LastFledAt > StoppedAfter)
        {
            lair.OutpacedSince = null;
        }

        if (lair.OutpacedSince is not { } since || now - since < lair.GiveUpSeconds)
            return;

        GiveUp(creature, lair, target);
        args.Facts &= ~ChaseFacts;
    }

    /// <summary>
    /// Drops the chase: the brain forgets the target and where it was, a companion's order ends, and it heads home,
    /// leaving that creature alone for <see cref="CFGOAPLairComponent.IgnoreGivenUpFor"/> unless it comes within reach.
    /// </summary>
    public void GiveUp(Entity<CFGOAPComponent> creature, CFGOAPLairComponent lair, EntityUid target)
    {
        creature.Comp.Target = null;
        creature.Comp.Lkp = null;
        creature.Comp.LkpReached = false;

        // Only an order on this very creature ends. A fetch, or an order on another, carries on.
        if (TryComp(creature, out CFCompanionComponent? companion) && companion.Target == target)
        {
            companion.Target = EntityUid.Invalid;
            Dirty(creature, companion);
        }

        lair.GaveUpOn = target;
        lair.GaveUpUntil = _timing.CurTime + lair.IgnoreGivenUpFor;
        lair.Returning = true;
        lair.AwaySince = null;
        ResetChase(lair);
    }

    /// <summary>Forgets how its last target ran: a new target, an order, or nothing to chase.</summary>
    public static void ResetChase(CFGOAPLairComponent lair)
    {
        lair.TrackedTarget = null;
        lair.LastTargetPosition = null;
        lair.OutpacedSince = null;
    }

    /// <summary>
    /// Its master sent it at something: nothing it gave up stays given up, and the chase starts afresh.
    /// </summary>
    public static void ClearGiveUp(CFGOAPLairComponent lair)
    {
        lair.GaveUpOn = null;
        lair.GaveUpUntil = TimeSpan.Zero;
        ResetChase(lair);
    }

    /// <summary>Whether the creature gave this target up a short while ago and still leaves it alone.</summary>
    public bool IsGivenUp(EntityUid creature, EntityUid target)
    {
        return TryComp(creature, out CFGOAPLairComponent? lair)
               && lair.GaveUpOn == target
               && _timing.CurTime < lair.GaveUpUntil;
    }
}
