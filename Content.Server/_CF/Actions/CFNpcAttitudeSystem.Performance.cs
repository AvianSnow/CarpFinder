using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    // Player Core, Impressive Performance. One world minute is the ordinary introduction.
    public static int PerformanceLimit(int minutes) => minutes switch
    {
        10 => 10,
        60 => 20,
        120 => 50,
        _ => 0,
    };

    private void AddPerformance(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args, bool retry)
    {
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-attitude-perform"),
            Act = () => StartPerformance(user, target),
        });
        if (retry)
            return;

        var count = Listeners(user, target, audienceLimit: 50).Count;
        if (count < 2)
            return;

        var (limit, modifier) = GroupSize(user);
        void Offer(int minutes, int seats)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-attitude-concert", ("count", Math.Min(count, seats)), ("minutes", minutes)),
                Act = () => StartPerformance(user, target, minutes, group: true),
            });
        }

        Offer(1, limit);
        var covered = modifier < 0 ? 1 : limit;
        foreach (var duration in new[] { 10, 60, 120 })
        {
            if (count <= covered)
                break;
            var seats = PerformanceLimit(duration);
            if (seats > covered)
            {
                Offer(duration, seats);
                covered = seats;
            }
        }
    }

    public bool StartPerformance(EntityUid user, EntityUid target, int minutes = 1, bool group = false)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.ImpressivePerformance != true
            || !CanTalk(user, target, out var contact)
            || Conversation(contact, user) is { CanRetry: false })
            return false;

        var seats = minutes == 1 ? GroupSize(user).Limit : PerformanceLimit(minutes);
        if (seats == 0 || !group && minutes != 1)
            return false;

        var audience = group ? Listeners(user, target, audienceLimit: seats) : new List<EntityUid> { target };
        if (group && audience.Count < 2)
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        var ev = new CFConversationDoAfterEvent { PerformanceMinutes = minutes };
        foreach (var listener in audience)
            ev.Listeners.Add(GetNetEntity(listener));
        return BeginTalk(new DoAfterArgs(EntityManager, user, minutes * TalkSeconds, ev, user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
            AttemptFrequency = AttemptFrequency.EveryTick,
        }, target, audience);
    }

    private bool CanHearPresentation(EntityUid user, EntityUid target, CFConversationDoAfterEvent ev, out EntityUid contact)
    {
        if (ev.PerformanceMinutes == 0)
            return CanListen(user, target, ev.Coerce, out contact);
        return CanTalk(user, target, out contact) && Conversation(contact, user) is not { CanRetry: false };
    }

    [SubscribeLocalEvent]
    private void CheckAudience(Entity<CFSkillActionsComponent> ent, ref DoAfterAttemptEvent<CFConversationDoAfterEvent> args)
    {
        var ev = args.Event;
        if (ev.PerformanceMinutes == 0)
            return;

        // Missing part of the show disqualifies just that listener. Returning does not restore their seat.
        for (var i = ev.Listeners.Count - 1; i >= 0; i--)
        {
            if (TryGetEntity(ev.Listeners[i], out var uid) && CanHearPresentation(ent, uid.Value, ev, out _))
                continue;
            if (i == 0)
            {
                args.Cancel();
                return;
            }
            ev.Listeners.RemoveAt(i);
        }
    }
}
