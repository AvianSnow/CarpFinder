using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.CF.GOAP.Sleep;
using Content.Server.CF.GOAP.Society;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.Examine;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Camp;

/// <summary>Offers at most one optional task to the normal planner. No independent NPC tick.</summary>
public sealed partial class CFCampSystem : EntitySystem
{
    internal const string Rest = "CFCampRest";
    internal const string Talk = "CFCampTalk";
    private const string Cook = "CFCampCook";
    private const CFGOAPFact Danger = CFGOAPFact.TargetVisible | CFGOAPFact.KnowsLkp | CFGOAPFact.OnFire
                                      | CFGOAPFact.Routed | CFGOAPFact.Parleying;
    private const CFGOAPFact Urgent = Danger | CFGOAPFact.Hungry | CFGOAPFact.Thirsty;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;
    [Dependency] private CFGOAPSleepSystem _proximity = default!;
    [Dependency] private CFGOAPSocietySensorSystem _society = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    [SubscribeLocalEvent(after: [typeof(CFGOAPSocietySensorSystem)])]
    private void OnSense(ref CFGOAPSenseEvent args)
    {
        var ent = args.Creature;
        if (!TryComp(ent, out CFGOAPSocialComponent? social))
            return;

        if (!_tribes.TryGetTribe(ent, out var tribe)
            || !TryComp(tribe, out CFGOAPEncounterSpawnerComponent? group)
            || !tribe.Comp.Commoners && group.Encounter != "KoboldTribe"
            || !_proximity.CanRunCampAction(ent)
            || !_proximity.InCampRange(ent))
        {
            if (TryComp(ent, out CFCampComponent? inactive))
                Offer(ent.Comp, inactive, null);
            return;
        }

        var camp = EnsureComp<CFCampComponent>(ent);
        camp.Tribe = tribe.Owner;
        var firstVisit = camp.LastUpdate == TimeSpan.Zero;
        UpdateNeeds(ent.Owner, camp);
        if (firstVisit && tribe.Comp.Commoners)
        {
            // Let everyone finish their first think before inviting anyone. The leader arrives tired.
            social.NextChat = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(3f, 8f));
            if (tribe.Comp.Leader == ent.Owner)
                camp.Rest = 15f;
        }

        string? task = null;
        if ((args.Facts & Urgent) == 0 && Available(ent, camp))
        {
            if (camp.Nap != null || camp.Bed != null)
                task = Rest;
            else if (camp.Partner != null)
                task = Talk;
            else if (args.Has(CFGOAPFact.NestUntended) && HasKitchenWork(ent, social, tribe, args.Here))
                task = Cook;
            else if (camp.Rest <= 20f && _timing.CurTime >= camp.RestAfter)
                task = Rest;
            else if (args.Has(CFGOAPFact.WantsChat) && CanTalk(social, camp))
                task = Talk;
        }

        Offer(ent.Comp, camp, task);
    }

    private bool Available(Entity<CFGOAPComponent> ent, CFCampComponent camp)
    {
        return ent.Comp.Target == null && _timing.CurTime >= ent.Comp.HurtByUntil
            && (ent.Comp.ForcedGoal == null || _timing.CurTime >= ent.Comp.ForcedUntil)
            && (!TryComp(ent, out BuckleComponent? buckle) || buckle.BuckledTo == null)
            && (!TryComp(ent, out SleepingComponent? asleep) || asleep == camp.Nap);
    }

    private static void Offer(CFGOAPComponent brain, CFCampComponent camp, string? task)
    {
        if (camp.Offer == task)
            return;

        if (camp.Offer is { } previous)
        {
            brain.Goals.Remove(previous);
            brain.Actions.Remove(previous);
        }

        camp.Offer = task;
        if (task == null)
            return;

        brain.Goals.Add(task);
        brain.Actions.Add(task);
    }

    // Ordinary CF hits already wake physical sleep. Cancel invitations and suppress immediate retries too.
    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFCampComponent> ent, ref CFDamagedEvent args)
    {
        if (ent.Comp.Partner != null)
            EndConversation(ent.Owner, ent.Comp);

        if (ent.Comp.Nap != null || ent.Comp.Bed != null)
            EndRest(ent.Owner, ent.Comp);

        var retry = _timing.CurTime + TimeSpan.FromSeconds(15);
        if (ent.Comp.RestAfter < retry)
            ent.Comp.RestAfter = retry;
        if (ent.Comp.TalkAfter < retry)
            ent.Comp.TalkAfter = retry;
        if (TryComp(ent, out CFGOAPComponent? brain))
            brain.NextThink = TimeSpan.Zero;
    }

    internal void Finish(EntityUid uid, string task)
    {
        if (!TryComp(uid, out CFCampComponent? camp))
            return;

        if (task == Rest)
            EndRest(uid, camp);
        else
            EndConversation(uid, camp);
    }
}
