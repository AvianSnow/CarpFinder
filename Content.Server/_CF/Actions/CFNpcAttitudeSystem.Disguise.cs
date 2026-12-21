using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Lighting;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

[RegisterComponent]
public sealed partial class CFDisguiseKitComponent : Component;

/// <summary>A role for NPC conversations only. No changes to the player's name, identity or permissions.</summary>
[RegisterComponent]
public sealed partial class CFCourierDisguiseComponent : Component;

public sealed partial class CFNpcAttitudeSystem
{
    private static readonly ProtoId<CFHeritagePrototype> Impersonator = "ImpersonatorAndroid";
    private static readonly ProtoId<CFHeritagePrototype> WitchKholo = "WitchKholo";

    [Dependency] private SharedHandsSystem _hands = default!;

    public (float Seconds, int Actions) DisguiseTime(EntityUid user)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.QuickDisguise != true
            || !TryComp(user, out CFCombatantComponent? combat))
            return (TalkSeconds * 10, 0);

        return CFDefense.SkillRank(_prototypes, combat, "Deception") switch
        {
            CFProficiencyRank.Legendary => (0f, 1),
            CFProficiencyRank.Master => (0f, 3),
            _ => (TalkSeconds, 0),
        };
    }

    private bool CanPrepare(EntityUid user, EntityUid kit)
    {
        return HasComp<CFDisguiseKitComponent>(kit) && _mobs.IsAlive(user)
            && HasComp<CFCombatantComponent>(user) && _blocker.CanInteract(user, kit)
            && _hands.IsHolding(user, kit) && _hands.CountFreeHands(user) > 0;
    }

    [SubscribeLocalEvent]
    private void OnUseKit(Entity<CFDisguiseKitComponent> kit, ref UseInHandEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.User, kit.Owner))
            return;
        args.Handled = true;
        if (RemComp<CFCourierDisguiseComponent>(args.User))
        {
            _popup.PopupEntity(Loc.GetString("cf-disguise-shed"), args.User, args.User);
            return;
        }
        if (!CanPrepare(args.User, kit))
        {
            _popup.PopupEntity(Loc.GetString("cf-disguise-hands"), args.User, args.User);
            return;
        }
        PrepareDisguise(args.User, kit);
    }

    public bool PrepareDisguise(EntityUid user, EntityUid kit)
    {
        if (!CanPrepare(user, kit) || HasComp<CFCourierDisguiseComponent>(user))
            return false;
        var (time, cost) = DisguiseTime(user);
        if (cost > 0)
        {
            if (!_actions.TrySpendActions(user, cost))
                return false;
            FinishDisguise(user);
            return true;
        }

        EnsureComp<CFSkillActionsComponent>(user);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, time,
            new CFDisguiseDoAfterEvent(), eventTarget: user, used: kit)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnPrepared(Entity<CFSkillActionsComponent> ent, ref CFDisguiseDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } kit || !CanPrepare(ent, kit))
            return;
        args.Handled = true;
        FinishDisguise(ent);
    }

    private void FinishDisguise(EntityUid user)
    {
        EnsureComp<CFCourierDisguiseComponent>(user);
        _popup.PopupEntity(Loc.GetString("cf-disguise-ready"), user, user);
    }

    /// <summary>When the listener cannot see the character, only their imitation of the voice matters.</summary>
    private bool CanImpersonate(EntityUid user, EntityUid target, out EntityUid contact, out bool voice)
    {
        voice = false;
        if (!CanTalk(user, target, out contact) || _fight.IsFighting(user) || _fight.IsFighting(target))
            return false;
        var earlier = Conversation(contact, user);
        if (earlier is { Attitude: >= CFNpcAttitude.Friendly } or { Impersonated: true } or { Gathered: true }
            or { Requested: true } or { Lied: true })
            return false;
        voice = _conditions.Has(target, CFConditionKind.Blinded)
            || _light.Obscured(user, target) == CFObscured.Hidden || _stealth.IsUnseenBy(user, target);
        // The courier is another human, so the Android's bonus for appearing human as themselves does not apply.
        return voice || HasComp<CFCourierDisguiseComponent>(user)
            || CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage == Impersonator;
    }

    private void AddImpersonate(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (!CanImpersonate(user, target, out _, out var voice))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(voice ? "cf-disguise-mimic" : "cf-disguise-impersonate"),
            Act = () => Impersonate(user, target),
        });
    }

    public int VoiceBonus(EntityUid user, string skill)
    {
        var heritage = CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage;
        var bonus = 0;
        if (heritage == WitchKholo && skill == "Deception")
            bonus = 1;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Songbird == true
            && TryComp(user, out CFCombatantComponent? combat))
            bonus = CFDefense.SkillRank(_prototypes, combat, skill) >= CFProficiencyRank.Master ? 2 : 1;

        return bonus == 0 ? 0
            : _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill, circumstanceFloor: bonus)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill);
    }

    public bool Impersonate(EntityUid user, EntityUid target)
    {
        if (!CanImpersonate(user, target, out var contact, out var voice))
            return false;
        var bonus = voice ? VoiceBonus(user, "Deception") : 0;
        var degree = _conditions.RollSkillAgainst(user, "Deception", CFAbility.Charisma,
            _conditions.PerceptionDc(target), out _, itemBonus: bonus);
        var conversation = Conversation(contact, user) ?? new CFConversation { Attitude = CFNpcAttitude.Indifferent };
        conversation.Impersonated = true;
        conversation.RecognizedCourier = degree.IsSuccess();
        if (degree == CFDegree.CriticalFailure)
            conversation.Attitude = CFNpcAttitude.Unfriendly;
        conversation.CanRetry = false;
        conversation.Until = _timing.CurTime + ConversationTime;
        EnsureComp<CFConversationComponent>(contact).Speakers[user] = conversation;
        _popup.PopupEntity(Loc.GetString(conversation.RecognizedCourier ? "cf-disguise-pass" : "cf-disguise-fail"), target, user);
        return true;
    }
}
