using Content.Server.CF.Actions;
using Content.Server.CF.GOAP.Sensors;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Party;
using Content.Shared.CF.GOAP;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>
/// Jobs. The leader gives each member one, aloud, and a member only takes it up once it has heard. Each brain carries
/// the tribe goals and actions of its job and no others; the leader also does every job nobody holds but the patrol, so
/// a small tribe is never without a cook. See <see cref="CFTribeJobs"/>.
/// </summary>
public sealed partial class CFGOAPTribeSystem
{
    [Dependency] private CFPartySystem _parties = default!;

    // Include each member's companions so that a pet cannot start a fight during a truce.
    private bool AllowsPassage(EntityUid wild, EntityUid other)
    {
        return TryComp(wild, out CFWildListenerComponent? listener) && listener.PeaceUntil > _timing.CurTime
            && !HasComp<ActorComponent>(wild) && !HasComp<CFCompanionComponent>(wild)
            && !HasComp<CFPlayerCharacterComponent>(wild) && Exists(listener.Speaker)
            && _parties.SameParty(listener.Speaker, other);
    }

    /// <summary>How long the leader takes between telling one member its job and the next.</summary>
    private static readonly TimeSpan TellInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long after deciding a member's new job the leader says it.</summary>
    private static readonly TimeSpan TellDelay = TimeSpan.FromSeconds(2);

    /// <summary>Whether this member does this job's work: it holds the job, or it leads and nobody holds it. Never the leader's patrol.</summary>
    public bool Does(Entity<CFGOAPTribeComponent> tribe, EntityUid member, CFTribeJob job)
    {
        if (TryComp(member, out CFGOAPSocialComponent? social) && social.Job == job)
            return true;

        if (job == CFTribeJob.Guard || tribe.Comp.Leader != member)
            return false;

        return Count(Held(tribe, promised: false), job) == 0;
    }

    /// <summary>Whether this member does this job's work. False outside a tribe.</summary>
    public bool Does(EntityUid member, CFTribeJob job)
    {
        return TryGetTribe(member, out var tribe) && Does(tribe, member, job);
    }

    /// <summary>
    /// Whether this creature is not this member's to fight: the tribe is at peace with it, it is game and the member
    /// does not gather, or it is a hostile far from the member and the community chest and the member neither leads nor
    /// guards. Whoever hurt the member is always its to fight.
    /// </summary>
    public bool Ignores(EntityUid member, EntityUid other)
    {
        if (TryComp(other, out CFPreparedDisguiseComponent? disguise)
            && disguise.Role != null && disguise.Role != CFPreparedDisguiseComponent.Courier
            && disguise.Fooled.Contains(member) && !HasComp<ActorComponent>(member)
            && !HasComp<CFPlayerCharacterComponent>(member) && !HasComp<CFCompanionComponent>(member)
            && !HasComp<CFGOAPSiegeComponent>(member))
            return true;

        if (AtPeaceWith(member, other) || AllowsPassage(member, other)
            || HasComp<CFCompanionComponent>(member) && AllowsPassage(other, member))
            return true;

        // Something gone (a body deleted on respawn) is nobody's to fight, and has no place to measure from.
        if (TerminatingOrDeleted(other))
            return true;

        if (!TryGetTribe(member, out var tribe)
            || !tribe.Comp.Strangers.TryGetValue(other, out var record)
            || record.Stance != CFTribeStance.Hostile
            || TryComp(member, out CFGOAPSocialComponent? social) && social.Attackers.Contains(other))
            return false;

        if (record.Game && !record.Settled)
            return !Does(tribe, member, CFTribeJob.Gatherer);

        if (tribe.Comp.Leader == member || Does(tribe, member, CFTribeJob.Guard))
            return false;

        var there = _transform.GetMapCoordinates(other);
        if (Near(_transform.GetMapCoordinates(member), there, tribe.Comp.AlarmTiles))
            return false;

        var chest = tribe.Comp.Chest is { } store && !TerminatingOrDeleted(store)
            ? _transform.GetMapCoordinates(store)
            : tribe.Comp.Nest is { } nest ? _transform.ToMapCoordinates(nest) : (Robust.Shared.Map.MapCoordinates?) null;
        return chest is not { } home || !Near(home, there, tribe.Comp.AlarmTiles);
    }

    private static bool Near(Robust.Shared.Map.MapCoordinates a, Robust.Shared.Map.MapCoordinates b, float tiles)
    {
        return a.MapId == b.MapId && (a.Position - b.Position).Length() <= tiles;
    }

    /// <summary>
    /// How many living members hold each job. With <paramref name="promised"/>, a job the leader has decided on but not
    /// yet said counts instead of the one held: that is what the leader plans with. Without, only what members really do.
    /// </summary>
    public Dictionary<CFTribeJob, int> Held(Entity<CFGOAPTribeComponent> tribe, bool promised = true)
    {
        var held = new Dictionary<CFTribeJob, int>();
        foreach (var member in Members(tribe))
        {
            if (!TryComp(member, out CFGOAPSocialComponent? social))
                continue;

            var job = promised ? social.Promised ?? social.Job : social.Job;
            if (job == CFTribeJob.None)
                continue;

            held[job] = Count(held, job) + 1;
        }

        return held;
    }

    /// <summary>The leader decides this member's next job. It takes it up when the leader says so within earshot.</summary>
    public void Promise(Entity<CFGOAPTribeComponent> tribe, EntityUid member, CFTribeJob job)
    {
        if (!TryComp(member, out CFGOAPSocialComponent? social))
            return;

        social.Promised = job == social.Job ? null : job;
        tribe.Comp.NextTell = TimeSpan.FromTicks(Math.Max(tribe.Comp.NextTell.Ticks, (_timing.CurTime + TellDelay).Ticks));
    }

    /// <summary>The member takes up the job now, and its brain gets that job's lists.</summary>
    public void ApplyJob(Entity<CFGOAPTribeComponent> tribe, EntityUid member, CFTribeJob job)
    {
        if (!TryComp(member, out CFGOAPSocialComponent? social))
            return;

        if (social.Job != job)
            LeaveJobWork(tribe, member, social);

        social.Job = job;
        social.Promised = null;
        if (tribe.Comp.Leader != member)
            social.Role = job.ToString();

        RefreshLists(tribe);
    }

    /// <summary>
    /// A member leaving its job hands back what belonged to it: orders go back to the leader, a dish it was loading is
    /// left for the next cook, and the planks and dirt a builder had taken for a seedbed are put down where it stands.
    /// </summary>
    private void LeaveJobWork(Entity<CFGOAPTribeComponent> tribe, EntityUid member, CFGOAPSocialComponent social)
    {
        foreach (var order in tribe.Comp.Orders)
        {
            if (order.Worker != member || order.State != CFWorkOrderState.Told)
                continue;

            order.State = CFWorkOrderState.Posted;
            order.Worker = null;
        }

        social.Cooker = null;
        social.Dish = null;
        if (!social.HasBedMaterials)
            return;

        social.HasBedMaterials = false;
        var here = Transform(member).Coordinates;
        SpawnAtPosition("CFWoodenPlanks1", here);
        SpawnAtPosition("CFWoodenPlanks1", here);
        SpawnAtPosition("CFDirtBlock1", here);
    }

    /// <summary>Gives every living member's brain the tribe goals and actions of what it does now, and takes away the rest.</summary>
    public void RefreshLists(Entity<CFGOAPTribeComponent> tribe)
    {
        var held = Held(tribe, promised: false);
        foreach (var member in Members(tribe))
        {
            if (!TryComp(member, out CFGOAPComponent? goap) || !TryComp(member, out CFGOAPSocialComponent? social))
                continue;

            var goals = new HashSet<string>(CFTribeJobs.CommonGoals);
            var actions = new HashSet<string>(CFTribeJobs.CommonActions);
            Add(goals, actions, social.Job);
            if (tribe.Comp.Leader == member)
            {
                foreach (var job in CFTribeJobs.Order)
                {
                    if (job != CFTribeJob.Guard && Count(held, job) == 0)
                        Add(goals, actions, job);
                }
            }

            // Whoever works food before storing it never stores it raw, or a kobold alone would never bake.
            if (actions.Contains("StoreFood"))
                actions.Remove("DeliverFood");

            var changed = Sync(goap.Goals, goals, CFTribeJobs.AllGoals);
            changed |= Sync(goap.Actions, actions, CFTribeJobs.AllActions);
            if (!changed)
                continue;

            // A think with the same goal and facts keeps the plan it has, so a farmer made a guard mid-wander would wander
            // on: forgetting the goal makes it plan again. A plan that still starts the same way keeps running.
            goap.NextThink = TimeSpan.Zero;
            goap.Goal = null;
        }

        tribe.Comp.Listed.Clear();
        foreach (var member in Members(tribe))
        {
            tribe.Comp.Listed.Add(member);
        }

        tribe.Comp.ListedLeader = tribe.Comp.Leader;
    }

    /// <summary>Jobs for a group that has just become a tribe: each member but the leader is given one, in order, at once.</summary>
    private void GiveFirstJobs(Entity<CFGOAPTribeComponent> tribe)
    {
        foreach (var member in Members(tribe))
        {
            if (member != tribe.Comp.Leader)
                Promise(tribe, member, CFTribeJobs.Pick(Held(tribe), IngredientsLow(tribe)));
        }

        // They stand together as they arrive, so the leader tells them all there and then.
        foreach (var member in Members(tribe))
        {
            if (TryComp(member, out CFGOAPSocialComponent? social) && social.Promised != null)
                Tell(tribe, member, social);
        }

        RefreshLists(tribe);
    }

    /// <summary>Once a second: brain lists follow who lives and who leads, empty food jobs are filled, and the leader tells one member its job.</summary>
    private void UpkeepJobs(Entity<CFGOAPTribeComponent> tribe, List<EntityUid> members)
    {
        if (tribe.Comp.ListedLeader != tribe.Comp.Leader || !tribe.Comp.Listed.SetEquals(members))
            RefreshLists(tribe);

        PromiseEmptyJobs(tribe, members);

        if (tribe.Comp.Leader is not { } leader || _timing.CurTime < tribe.Comp.NextTell)
            return;

        var there = _transform.GetMapCoordinates(leader);
        foreach (var member in members)
        {
            if (!TryComp(member, out CFGOAPSocialComponent? social) || social.Promised == null)
                continue;

            var at = _transform.GetMapCoordinates(member);
            if (at.MapId != there.MapId || (at.Position - there.Position).Length() > EarshotTiles)
                continue;

            Tell(tribe, member, social);
            tribe.Comp.NextTell = _timing.CurTime + TellInterval;
            return;
        }
    }

    /// <summary>
    /// A member with no job gets one, and when nobody farms, cooks or gathers, a guard, else a builder, is given that
    /// job. The leader does what nobody does meanwhile.
    /// </summary>
    private void PromiseEmptyJobs(Entity<CFGOAPTribeComponent> tribe, List<EntityUid> members)
    {
        foreach (var member in members)
        {
            if (member != tribe.Comp.Leader
                && TryComp(member, out CFGOAPSocialComponent? social)
                && social.Job == CFTribeJob.None
                && social.Promised == null)
                Promise(tribe, member, CFTribeJobs.Pick(Held(tribe), IngredientsLow(tribe)));
        }

        foreach (var empty in new[] { CFTribeJob.Farmer, CFTribeJob.Cook, CFTribeJob.Gatherer })
        {
            var held = Held(tribe);
            if (Count(held, empty) > 0 || CFTribeJobs.Spare(held) is not { } spare)
                continue;

            foreach (var member in members)
            {
                if (member == tribe.Comp.Leader
                    || !TryComp(member, out CFGOAPSocialComponent? social)
                    || (social.Promised ?? social.Job) != spare)
                    continue;

                Promise(tribe, member, empty);
                break;
            }
        }
    }

    private void Tell(Entity<CFGOAPTribeComponent> tribe, EntityUid member, CFGOAPSocialComponent social)
    {
        if (social.Promised is not { } job)
            return;

        if (tribe.Comp.Leader is { } leader && job != CFTribeJob.None)
            Say(leader, Loc.GetString($"cf-tribe-line-job-{job.ToString().ToLowerInvariant()}", ("name", social.Name)));

        ApplyJob(tribe, member, job);
    }

    /// <summary>The stores hold little to work on, so a new member is better put to bringing food in.</summary>
    private bool IngredientsLow(Entity<CFGOAPTribeComponent> tribe)
    {
        var workable = 0;
        foreach (var store in tribe.Comp.Stores)
        {
            if (tribe.Comp.Stock.TryGetValue(store, out var record))
                workable += record.Workable;
        }

        return workable < tribe.Comp.LowStock;
    }

    private static void Add(HashSet<string> goals, HashSet<string> actions, CFTribeJob job)
    {
        goals.UnionWith(CFTribeJobs.Goals(job));
        actions.UnionWith(CFTribeJobs.Actions(job));
    }

    /// <summary>Makes the tribe's part of a brain's list what is wanted, leaving everything else on it alone.</summary>
    private static bool Sync<T>(List<ProtoId<T>> list, HashSet<string> wanted, IReadOnlySet<string> tribes)
        where T : class, IPrototype
    {
        var before = list.Count;
        list.RemoveAll(id => tribes.Contains(id.Id) && !wanted.Contains(id.Id));
        var changed = list.Count != before;
        foreach (var id in wanted)
        {
            var proto = new ProtoId<T>(id);
            if (list.Contains(proto))
                continue;

            list.Add(proto);
            changed = true;
        }

        return changed;
    }

    private static int Count(IReadOnlyDictionary<CFTribeJob, int> held, CFTribeJob job)
    {
        return held.TryGetValue(job, out var count) ? count : 0;
    }
}
