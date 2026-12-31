using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Spells;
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
public sealed partial class CFPreparedDisguiseComponent : Component
{
    // One observer's failed check does not fool a whole tribe or carry over to the next disguise.
    public HashSet<EntityUid> Fooled = new();
    public HashSet<EntityUid> SeenBy = new();

    // A prepared kit can pass for just one role. Remove it and prepare another to switch roles.
    public const string Courier = "Courier";
    public const string Noble = "Noble";
    public string? Role;
}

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
        if (RemComp<CFPreparedDisguiseComponent>(args.User))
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
        if (!CanPrepare(user, kit) || HasComp<CFPreparedDisguiseComponent>(user))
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
        EnsureComp<CFPreparedDisguiseComponent>(user);
        _popup.PopupEntity(Loc.GetString(CompOrNull<CFCombatOptionsComponent>(user)?.WolfInSheepsClothing == true
            ? "cf-disguise-wild-ready" : "cf-disguise-ready"), user, user);
    }

    /// <summary>When the listener cannot see the character, only their imitation of the voice matters.</summary>
    private bool CanImpersonate(EntityUid user, EntityUid target, out EntityUid contact, out bool voice, bool asTraveller = false, bool asNoble = false)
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
        if (asTraveller)
            return !voice && !HasComp<CFPreparedDisguiseComponent>(user) && HasComp<CFHumanoidFormComponent>(user);

        // Noble dress is worn, so it takes a prepared kit and a listener who can see it.
        if (asNoble)
        {
            return !voice && CompOrNull<CFCombatOptionsComponent>(user)?.CourtlyGraces == true
                && TryComp(user, out CFPreparedDisguiseComponent? dress)
                && dress.Role is null or CFPreparedDisguiseComponent.Noble;
        }

        // A visible kit fixes the appearance. Copying a voice requires no kit.
        return voice || (TryComp(user, out CFPreparedDisguiseComponent? kit)
            ? kit.Role is null or CFPreparedDisguiseComponent.Courier
            : CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage == Impersonator);
    }

    private void AddImpersonate(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (TryComp(user, out CFHumanoidFormComponent? form)
            && CanImpersonate(user, target, out _, out _, asTraveller: true))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-disguise-traveller", ("ancestry", Loc.GetString(_prototypes.Index(form.Ancestry).Name))),
                Act = () => Impersonate(user, target, asTraveller: true),
            });
        }
        if (CanImpersonate(user, target, out _, out _, asNoble: true))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-disguise-noble"),
                Act = () => Impersonate(user, target, asNoble: true),
            });
        }
        if (!CanImpersonate(user, target, out _, out var voice))
            return;

        if (CanPassAsHuman(user, voice))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-disguise-human"),
                Act = () => Impersonate(user, target, asSelf: true),
            });
        }
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(voice ? "cf-disguise-mimic" : "cf-disguise-impersonate"),
            Act = () => Impersonate(user, target),
        });
    }

    public bool CanSurprise(EntityUid user)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.ScoundrelsSurprise == true
            && CompOrNull<CFPreparedDisguiseComponent>(user)?.Fooled.Count > 0
            && _mobs.IsAlive(user) && !_conditions.Incapacitated(user)
            && !_conditions.Has(user, CFConditionKind.Restrained) && _hands.CountFreeHands(user) > 0;
    }

    public bool DropDisguise(EntityUid user)
    {
        if (!CanSurprise(user) || !_actions.TrySpendActions(user, 1)
            || _conditions.DisruptsManipulation(user) || !TryComp(user, out CFPreparedDisguiseComponent? kit))
            return false;

        var surprise = EnsureComp<CFDisguiseSurpriseComponent>(user);
        surprise.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        surprise.Observers.Clear();
        foreach (var target in kit.Fooled)
        {
            if (Exists(target) && _mobs.IsAlive(target) && !HasComp<Robust.Shared.Player.ActorComponent>(target)
                && !HasComp<Content.Shared.CF.Party.CFPlayerCharacterComponent>(target))
                surprise.Observers.Add(target);
        }

        RemComp<CFPreparedDisguiseComponent>(user);
        _popup.PopupEntity(Loc.GetString("cf-disguise-surprise-done"), user, user);
        return true;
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

    private bool CanPassAsHuman(EntityUid user, bool voice)
    {
        return !voice && !HasComp<CFPreparedDisguiseComponent>(user) && !HasComp<CFHumanoidFormComponent>(user)
            && CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage == Impersonator;
    }

    public int HumanDisguiseBonus(EntityUid user, bool asSelf)
    {
        if (!asSelf || !CanPassAsHuman(user, voice: false))
            return 0;

        return _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception", circumstanceFloor: 4)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception");
    }

    public int TravellerBonus(EntityUid user)
    {
        if (!HasComp<CFHumanoidFormComponent>(user) || !TryComp(user, out CFCombatantComponent? combat))
            return 0;

        var extra = CFDefense.SkillRank(_prototypes, combat, "Deception") == CFProficiencyRank.Untrained
            ? combat.Level - CFDefense.Improvisation(combat) : 0;
        return extra + _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception", statusFloor: 4)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception");
    }

    public string ImpersonationSkill(EntityUid user)
    {
        if (EntityManager.System<CFCharacterFeatureSystem>().HasFeat(user, "CFSevenChangesPerformance")
            && _conditions.SkillCheckModifier(user, "Performance", CFAbility.Charisma)
            > _conditions.SkillCheckModifier(user, "Deception", CFAbility.Charisma))
            return "Performance";

        return "Deception";
    }

    public bool Impersonate(EntityUid user, EntityUid target, bool asSelf = false, bool asTraveller = false, bool asNoble = false)
    {
        if (!CanImpersonate(user, target, out var contact, out var voice, asTraveller, asNoble)
            || asSelf && !CanPassAsHuman(user, voice))
            return false;
        var skill = ImpersonationSkill(user);
        var ability = CFAbility.Charisma;
        if (asNoble && _conditions.SkillCheckModifier(user, "Society", CFAbility.Intelligence)
            > _conditions.SkillCheckModifier(user, skill, ability))
        {
            skill = "Society";
            ability = CFAbility.Intelligence;
        }
        var bonus = asTraveller ? TravellerBonus(user)
            : voice ? VoiceBonus(user, skill) : HumanDisguiseBonus(user, asSelf);
        var degree = _conditions.RollSkillAgainst(user, skill, ability,
            _conditions.PerceptionDc(target), out _, itemBonus: bonus, secret: true);
        var conversation = Conversation(contact, user) ?? new CFConversation { Attitude = CFNpcAttitude.Indifferent };
        conversation.Impersonated = true;
        conversation.RecognizedCourier = !asSelf && !asTraveller && degree.IsSuccess();
        conversation.RecognizedTraveller = (asSelf || asTraveller) && degree.IsSuccess();
        if (!voice && TryComp(user, out CFPreparedDisguiseComponent? kit))
        {
            kit.Role = asNoble ? CFPreparedDisguiseComponent.Noble : CFPreparedDisguiseComponent.Courier;
            if (conversation.RecognizedCourier)
                kit.Fooled.Add(target);
        }
        if (degree == CFDegree.CriticalFailure)
            conversation.Attitude = CFNpcAttitude.Unfriendly;
        conversation.CanRetry = false;
        conversation.Until = _timing.CurTime + ConversationTime;
        EnsureComp<CFConversationComponent>(contact).Speakers[user] = conversation;
        var message = !conversation.DisguiseBelieved ? "cf-disguise-fail"
            : asTraveller ? "cf-disguise-traveller-pass"
            : asNoble ? "cf-disguise-noble-pass"
            : asSelf ? "cf-disguise-human-pass" : "cf-disguise-pass";
        _popup.PopupEntity(Loc.GetString(message), target, user);
        return true;
    }
}
