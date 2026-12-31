using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    /// <summary>Lie to Me requires back-and-forth conversation. A speech or a disguise uses normal Perception.</summary>
    public int LieDc(EntityUid listener)
    {
        var dc = _conditions.PerceptionDc(listener);
        if (CompOrNull<CFCombatOptionsComponent>(listener)?.LieToMe != true
            || !TryComp(listener, out CFCombatantComponent? combat) || !TryComp(listener, out CFAbilityScoreComponent? abilities))
            return dc;

        var deception = CFDefense.SkillModifier(_prototypes, combat, abilities, "Deception", CFAbility.Charisma,
            _conditions.SkillBonus(listener, "Deception"), _conditions.Frightened(listener));
        return Math.Max(dc, 10 + deception);
    }

    private bool CanLie(EntityUid user, EntityUid target, out EntityUid contact)
    {
        return CanTalk(user, target, out contact)
            && !_fight.IsFighting(user) && !_fight.IsFighting(target)
            && Conversation(contact, user) is not { Requested: true } and not { Lied: true };
    }

    private static readonly ProtoId<CFHeritagePrototype> AntKholo = "AntKholo";

    public int InnocenceBonus(EntityUid user)
    {
        if (CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage != AntKholo)
            return 0;

        return _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception", circumstanceFloor: 1)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception");
    }

    private bool Accused(EntityUid contact, EntityUid user)
    {
        return Conversation(contact, user) is { Impersonated: true, DisguiseBelieved: false, Lied: false };
    }

    private void AddLie(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (!CanLie(user, target, out var contact))
            return;

        if (Accused(contact, user))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-innocence-claim"),
                Act = () => StartLie(user, target, claimInnocence: true),
            });
        }

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-attitude-lie"),
            Act = () => StartLie(user, target),
        });
    }

    public bool StartLie(EntityUid user, EntityUid target, bool claimInnocence = false)
    {
        if (!CanLie(user, target, out var contact) || claimInnocence && !Accused(contact, user))
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        return BeginTalk(new DoAfterArgs(EntityManager, user, (float) CFBonusSystem.Round.TotalSeconds,
            new CFLieDoAfterEvent { ClaimInnocence = claimInnocence }, eventTarget: user, target: target)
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
        if (args.ClaimInnocence && !Accused(contact, ent))
            return;

        var check = _conditions.RollSkillAgainst(ent, "Deception", CFAbility.Charisma,
            LieDc(target), out _, itemBonus: args.ClaimInnocence ? InnocenceBonus(ent) : 0, secret: true);

        var conversation = Conversation(contact, ent) ?? new CFConversation { Attitude = CFNpcAttitude.Indifferent };
        conversation.Lied = true;
        if (args.ClaimInnocence)
        {
            // Clearing up the disguise gives another introduction, never a free Request.
            conversation.Believed = false;
            conversation.Attitude = check.IsSuccess() ? CFNpcAttitude.Indifferent : CFNpcAttitude.Unfriendly;
            conversation.CanRetry = check.IsSuccess();
            conversation.Until = _timing.CurTime + ConversationTime;
            _popup.PopupEntity(Loc.GetString(check.IsSuccess() ? "cf-innocence-accepted" : "cf-innocence-denied"), target, ent);
            return;
        }

        conversation.Believed = check.IsSuccess();
        conversation.CanRetry = false;
        conversation.Until = _timing.CurTime + ConversationTime;
        if (check == CFDegree.CriticalSuccess && CompOrNull<CFCombatOptionsComponent>(ent)?.CharmingLiar == true)
            conversation.Attitude = CFNpcAttitudes.Impress(conversation.Attitude, CFDegree.Success);

        EnsureComp<CFConversationComponent>(contact).Speakers[ent] = conversation;
        _popup.PopupEntity(Loc.GetString(conversation.Believed ? "cf-attitude-believed" : "cf-attitude-doubted"), target, ent);
    }
}
