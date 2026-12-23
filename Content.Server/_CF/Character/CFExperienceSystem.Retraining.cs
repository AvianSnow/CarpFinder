using Content.Server.Chat.Managers;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Robust.Shared.Timing;

namespace Content.Server.CF.Character;

public sealed partial class CFExperienceSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;

    private int _nextRequest;

    [SubscribeNetworkEvent]
    private void OnRetrain(CFRequestRetrainingEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } mob && !RequestChange(mob, msg.Level, msg.Slot, msg.Replacement))
            _popup.PopupEntity(Loc.GetString("cf-retrain-invalid"), mob, mob);
    }

    [SubscribeNetworkEvent]
    private void OnCancelRetrain(CFCancelRetrainingEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } mob)
            CancelRequest(mob, msg.Number);
    }

    public void CancelRequest(EntityUid mob, int number)
    {
        if (TryComp(mob, out CFExperienceComponent? xp) && xp.Retraining?.Number == number)
        {
            xp.Retraining = null;
            Dirty(mob, xp);
        }
    }

    public bool RequestChange(EntityUid mob, int level, CFLevelSlot slot, string replacement)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp) || xp.Build == null || xp.Retraining != null
            || xp.RetrainReadyAt > _timing.CurTime || !(CFRetraining.IsIncrease(slot) || CFRetraining.IsFeat(slot))
            || !TryComp(mob, out CFCombatantComponent? combat) || level < 2 || level > combat.Level
            || CFLevelUp.Pick(xp.Build, slot, level) is not { } old
            || (CFRetraining.IsIncrease(slot) ? !combat.SkillIncreases.Contains(old) : !_features.HasFeat(mob, old)))
            return false;

        var request = new CFRetraining(_nextRequest + 1, level, slot, old, replacement);
        if (request.Preview(_prototypes, xp.Build, xp.AncestryId) == null)
            return false;

        _nextRequest = request.Number;
        xp.Retraining = request;
        xp.RetrainReadyAt = _timing.CurTime + TimeSpan.FromSeconds(15);
        Dirty(mob, xp);
        _chat.SendAdminAlert(RequestText(mob, request));
        return true;
    }

    private string RequestText(EntityUid mob, CFRetraining request)
        => Loc.GetString("cf-retrain-ticket", ("name", Name(mob)), ("id", request.Number),
            ("level", request.Level), ("old", request.From), ("new", request.To));

    public IEnumerable<string> PendingRetraining()
    {
        var query = EntityQueryEnumerator<CFExperienceComponent>();
        var requests = new List<string>();
        while (query.MoveNext(out var mob, out var xp))
        {
            if (xp.Retraining is { } request)
                requests.Add(RequestText(mob, request));
        }

        return requests;
    }

    /// <summary>Called by the GM command only. A stale approval cannot accept a newer change.</summary>
    public string ResolveRetraining(int number, bool approve)
    {
        var query = EntityQueryEnumerator<CFExperienceComponent, CFCombatantComponent>();
        while (query.MoveNext(out var mob, out var xp, out var combat))
        {
            if (xp.Retraining is not { } request || request.Number != number)
                continue;

            CancelRequest(mob, number);
            if (!approve)
                return Finish(mob, "cf-retrain-declined");

            if (xp.Build == null || request.Level > combat.Level
                || request.Preview(_prototypes, xp.Build, xp.AncestryId) is not { } candidate)
                return Finish(mob, "cf-retrain-stale");

            if (CFRetraining.IsFeat(request.Slot))
            {
                if (!_prototypes.TryIndex<CFFeatPrototype>(request.From, out var before)
                    || !_prototypes.TryIndex<CFFeatPrototype>(request.To, out var after)
                    || !_features.ReplaceFeat(mob, before, after))
                    return Finish(mob, "cf-retrain-stale");

                xp.Build = candidate;
                if (request.Slot == CFLevelSlot.BonusSkillFeat)
                    xp.BonusSkillFeats[request.Level] = request.To;
                else if (request.Level == 2)
                    xp.SkillFeatLevel2 = request.To;
                else if (request.Level == 3)
                    xp.GeneralFeatLevel3 = request.To;
                else if (request.Level == 4)
                    xp.SkillFeatLevel4 = request.To;
                Dirty(mob, xp);
                return Finish(mob, "cf-retrain-approved");
            }

            var index = combat.SkillIncreases.IndexOf(request.From);
            if (index < 0)
                return Finish(mob, "cf-retrain-stale");
            xp.Build = candidate;
            if (request.Slot == CFLevelSlot.BonusSkillIncrease)
                xp.BonusSkillIncreases[request.Level] = request.To;
            else if (request.Level == 3)
                xp.SkillIncreaseLevel3 = request.To;
            else if (request.Level == 5)
                xp.SkillIncreaseLevel5 = request.To;

            combat.SkillIncreases[index] = request.To;
            // Trading an early increase into or out of the heritage skill must keep its level-five promotion.
            if (combat.Level >= 5 && CFSkills.SkilledHumanSkill(candidate, xp.AncestryId) is { } skilled
                && (request.From == skilled || request.To == skilled))
            {
                var rank = CFSkills.BuildRank(_prototypes, candidate, xp.AncestryId, skilled, combat.Level);
                combat.SkillIncreases.RemoveAll(skill => skill == skilled);
                if (rank >= CFProficiencyRank.Expert)
                    combat.SkillIncreases.Add(skilled);
                if (rank >= CFProficiencyRank.Master)
                    combat.SkillIncreases.Add(skilled);
            }
            Dirty(mob, combat);
            Dirty(mob, xp);
            return Finish(mob, "cf-retrain-approved");
        }

        return Loc.GetString("cf-retrain-unknown");
    }

    private string Finish(EntityUid mob, LocId key)
    {
        var text = Loc.GetString(key);
        _popup.PopupEntity(text, mob, mob);
        return text;
    }
}
