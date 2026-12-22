using Content.Server.CF.GOAP.Society;
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    private bool CanTalk(CFGOAPSocialComponent social, CFCampComponent camp)
    {
        return _timing.CurTime >= camp.TalkAfter && social.Preferred == null
            && (social.Line == null || social.LineUntil <= _timing.CurTime);
    }

    private bool CanAccept(EntityUid uid, EntityUid target, Entity<CFGOAPTribeComponent> tribe)
    {
        return TryComp(target, out CFCampComponent? other) && other.Tribe == tribe.Owner
            && other.Partner == null && other.Offer is not (Rest or Cook) && other.Nap == null
            && TryComp(target, out CFGOAPSocialComponent? listener) && CanTalk(listener, other)
            && TryComp(target, out CFGOAPComponent? brain) && (brain.Facts & (ulong) Urgent) == 0
            && _proximity.CanRunCampAction((target, brain)) && _proximity.InCampRange((target, brain))
            && Available((target, brain), other) && _tribes.IsFree(tribe.Comp, uid, target);
    }

    private bool Invite(EntityUid uid, CFCampComponent camp)
    {
        // The closest neighbor may be sleeping or carrying ingredients. Keep looking for a free listener.
        if (!_tribes.TryGetTribe(uid, out var tribe) || !TryComp(uid, out CFGOAPSocialComponent? social)
            || !_society.TryFindChatMate(uid, social, tribe, _transform.GetMapCoordinates(uid), out var target,
                candidate => CanAccept(uid, candidate, tribe)))
            return false;

        // Reserve both ends before either one walks. A second invitation cannot split the pair.
        var other = Comp<CFCampComponent>(target);
        _tribes.Claim(tribe.Comp, target, uid);
        _tribes.Claim(tribe.Comp, uid, target);
        camp.Partner = target;
        other.Partner = uid;
        camp.Speaker = true;
        other.Speaker = false;
        camp.Accepted = other.Accepted = false;
        camp.Turn = 0;
        camp.NextLine = TimeSpan.Zero;
        camp.Deadline = other.Deadline = _timing.CurTime + TimeSpan.FromSeconds(12);
        Comp<CFGOAPComponent>(target).NextThink = TimeSpan.Zero;
        return true;
    }

    private void EndConversation(EntityUid uid, CFCampComponent camp)
    {
        // A failed invite leaves ordinary news and small talk available on the next think.
        var retry = _timing.CurTime + TimeSpan.FromSeconds(20);
        if (camp.TalkAfter < retry)
            camp.TalkAfter = retry;
        if (camp.Partner is not { } target)
            return;

        if (TryComp(camp.Tribe, out CFGOAPTribeComponent? tribe))
        {
            _tribes.Release(tribe, target, uid);
            _tribes.Release(tribe, uid, target);
        }

        camp.Partner = null;
        camp.Accepted = false;
        if (TryComp(target, out CFCampComponent? other) && other.Partner == uid)
        {
            other.Partner = null;
            other.Accepted = false;
            if (other.TalkAfter < retry)
                other.TalkAfter = retry;
            if (TryComp(target, out CFGOAPComponent? brain))
                brain.NextThink = TimeSpan.Zero;
        }
    }

    private void SatisfySocialNeed(EntityUid uid, CFGOAPTribeComponent tribe)
    {
        if (!TryComp(uid, out CFGOAPSocialComponent? social))
            return;

        social.NextChat = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(tribe.ChatMin, tribe.ChatMax));
        // Give the normal news-sharing errand the next chance to speak.
        if (TryComp(uid, out CFCampComponent? camp))
            camp.TalkAfter = social.NextChat + TimeSpan.FromSeconds(15);
    }
}
