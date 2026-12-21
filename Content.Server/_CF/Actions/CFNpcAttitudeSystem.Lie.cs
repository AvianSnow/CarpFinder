using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    private bool CanLie(EntityUid user, EntityUid target, out EntityUid contact)
    {
        return CanTalk(user, target, out contact)
            && !_fight.IsFighting(user) && !_fight.IsFighting(target)
            && Conversation(contact, user) is not { Requested: true } and not { Lied: true };
    }

    private void AddLie(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (!CanLie(user, target, out _))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-attitude-lie"),
            Act = () => StartLie(user, target),
        });
    }

    public bool StartLie(EntityUid user, EntityUid target)
    {
        if (!CanLie(user, target, out _))
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        return BeginTalk(new DoAfterArgs(EntityManager, user, (float) CFBonusSystem.Round.TotalSeconds,
            new CFLieDoAfterEvent(), eventTarget: user, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }, target);
    }

    [SubscribeLocalEvent]
    private void OnLie(Entity<CFSkillActionsComponent> ent, ref CFLieDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !CanLie(ent, target, out var contact))
            return;

        args.Handled = true;
        var check = _conditions.RollSkillAgainst(ent, "Deception", CFAbility.Charisma,
            _conditions.PerceptionDc(target), out _);

        var conversation = Conversation(contact, ent) ?? new CFConversation { Attitude = CFNpcAttitude.Indifferent };
        conversation.Lied = true;
        conversation.Believed = check.IsSuccess();
        conversation.CanRetry = false;
        conversation.Until = _timing.CurTime + ConversationTime;
        if (check == CFDegree.CriticalSuccess && CompOrNull<CFCombatOptionsComponent>(ent)?.CharmingLiar == true)
            conversation.Attitude = CFNpcAttitudes.Impress(conversation.Attitude, CFDegree.Success);

        EnsureComp<CFConversationComponent>(contact).Speakers[ent] = conversation;
        _popup.PopupEntity(Loc.GetString(conversation.Believed ? "cf-attitude-believed" : "cf-attitude-doubted"), target, ent);
    }
}
