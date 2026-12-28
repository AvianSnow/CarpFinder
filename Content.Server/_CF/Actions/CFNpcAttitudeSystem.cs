using Content.Server.CF.GOAP.Society;
using Content.Server.CF.Shop;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Party;
using Content.Shared.CF.Shop;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.Actions;

/// <summary>One conversation per speaker and NPC. A tribe shares its opinion among its members.</summary>
[RegisterComponent]
public sealed partial class CFConversationComponent : Component
{
    public readonly Dictionary<EntityUid, CFConversation> Speakers = new();
}

public sealed class CFConversation
{
    public CFNpcAttitude Attitude;
    public TimeSpan Until;
    public bool Requested;
    public bool CanRetry;
    public bool Gathered;
    public bool Impersonated;
    public bool RecognizedCourier;
    public bool RecognizedTraveller;
    public bool DisguiseBelieved => RecognizedCourier || RecognizedTraveller;
    public bool Lied;
    public bool Believed;
    public bool AcceptsRequest => !Requested && (Believed || Attitude >= CFNpcAttitude.Friendly);
    public TimeSpan? CompliesUntil;
}

/// <summary>Right-click a shopkeeper or a tribe member to talk. No player character is an NPC target.</summary>
public sealed partial class CFNpcAttitudeSystem : EntitySystem
{
    // One world minute, short enough for the tribe's thirty-second parley.
    public const float TalkSeconds = 15f;
    private static readonly TimeSpan ConversationTime = TimeSpan.FromMinutes(10);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFLanguageSystem _languages = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;

    [SubscribeLocalEvent]
    private void OnShopkeeper(Entity<CFShopkeeperComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddVerbs(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnMember(Entity<CFGOAPSocialComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddVerbs(ent, args);
    }

    private void AddVerbs(EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract)
            return;

        AddSenseMotive(user, target, args);
        if (!CanTalk(user, target, out var contact))
            return;

        AddCoercion(user, target, contact, args);
        AddLie(user, target, args);
        AddGather(user, target, args);
        AddImpersonate(user, target, args);
        var conversation = Conversation(contact, user);
        if (conversation == null || conversation.CanRetry)
        {
            var immediate = conversation == null && CompOrNull<CFCombatOptionsComponent>(user)?.GladHand == true;
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(immediate ? "cf-attitude-quick" : "cf-attitude-impress"),
                Act = () => StartImpression(user, target),
            });
            if (CompOrNull<CFCombatOptionsComponent>(user)?.ImpressivePerformance == true)
                AddPerformance(user, target, args, conversation != null);

            if (conversation == null && CanGreetQuickly(user, target))
            {
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("cf-attitude-ancestry"),
                    Act = () => Impress(user, target, immediate: true),
                });
            }

            if (conversation == null && Listeners(user, target).Count is var count && count > 1)
            {
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("cf-attitude-group", ("count", count)),
                    Act = () => StartGroup(user, target),
                });
            }
        }
        else if (conversation.AcceptsRequest
                 && TryComp(contact, out CFGOAPTribeComponent? tribe)
                 && _tribes.Stance(tribe, user) == CFTribeStance.Parley)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-attitude-passage"),
                Act = () => RequestPassage(user, target),
            });
        }
        else if (conversation.AcceptsRequest
                 && TryComp(contact, out CFShopkeeperComponent? shopkeeper) && shopkeeper.Markup > 100)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-attitude-bargain"),
                Act = () => RequestDiscount(user, target),
            });
        }
    }

    public bool RequestDiscount(EntityUid user, EntityUid target)
    {
        if (!CanTalk(user, target, out var contact)
            || !TryComp(target, out CFShopkeeperComponent? keeper) || keeper.Markup <= 100
            || Conversation(contact, user) is not { AcceptsRequest: true } talk
            || !_actions.TrySpendActions(user, 1))
            return false;

        var result = Request(user, talk);
        if (!result.IsSuccess())
        {
            _popup.PopupEntity(Loc.GetString("cf-attitude-refused"), target, user);
            return true;
        }

        GrantDiscount(user, target, result == CFDegree.CriticalSuccess ? 20 : 10, ConversationTime);
        return true;
    }

    private void GrantDiscount(EntityUid user, EntityUid target, int discount, TimeSpan duration)
    {
        var deal = EnsureComp<CFShopkeeperDealComponent>(user);
        deal.Offers[GetNetEntity(target)] = new CFShopkeeperOffer(discount, _timing.CurTime + duration);
        Dirty(user, deal);
        _popup.PopupEntity(Loc.GetString("cf-attitude-discount", ("discount", discount),
            ("minutes", duration.TotalMinutes)), target, user);
    }

    /// <summary>A reasonable favor uses the level-one trained DC, reduced for a helpful listener.</summary>
    private CFDegree Request(EntityUid user, CFConversation conversation)
    {
        conversation.Requested = true;
        var dc = conversation.Attitude == CFNpcAttitude.Helpful ? 13 : 15;
        var degree = _conditions.RollSkillAgainst(user, "Diplomacy", CFAbility.Charisma, dc, out _);
        if (degree == CFDegree.CriticalFailure)
            conversation.Attitude--;
        return degree;
    }

    public bool RequestPassage(EntityUid user, EntityUid target)
    {
        if (!CanTalk(user, target, out var contact)
            || !TryComp(contact, out CFGOAPTribeComponent? tribe)
            || _tribes.Stance(tribe, user) != CFTribeStance.Parley
            || Conversation(contact, user) is not { AcceptsRequest: true } talk
            || !_actions.TrySpendActions(user, 1))
            return false;

        var result = Request(user, talk);
        if (result.IsSuccess())
        {
            var duration = result == CFDegree.CriticalSuccess ? tribe.PeaceTime * 2 : tribe.PeaceTime;
            _tribes.MakePeace((contact, tribe), user, duration);
            _popup.PopupEntity(Loc.GetString("cf-attitude-truce", ("minutes", duration.TotalMinutes)), target, user);
        }
        else
            _popup.PopupEntity(Loc.GetString("cf-attitude-refused"), target, user);

        return true;
    }

    public bool CanTalk(EntityUid user, EntityUid target, out EntityUid contact)
    {
        contact = target;
        if (user == target || !Exists(user) || !Exists(target)
            || HasComp<ActorComponent>(target) || HasComp<CFPlayerCharacterComponent>(target)
            || !HasComp<CFCombatantComponent>(user) || !HasComp<CFAbilityScoreComponent>(user)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || _conditions.Deafened(target)
            || !_blocker.CanSpeak(user) || !_blocker.CanInteract(user, target)
            || !_interaction.InRangeUnobstructed(user, target, 4f)
            || !_languages.TryGetSpoken(user, out var spoken) || !_languages.Understands(target, spoken.ID))
            return false;

        if (TryComp(target, out CFShopkeeperComponent? keeper))
            return keeper.LeaveAt == null;

        if (!_tribes.TryGetTribe(target, out var tribe))
            return false;

        contact = tribe.Owner;
        return _tribes.Stance(tribe.Comp, user) is CFTribeStance.Parley or CFTribeStance.Peace;
    }

    private CFConversation? Conversation(EntityUid contact, EntityUid user)
    {
        if (!TryComp(contact, out CFConversationComponent? component)
            || !component.Speakers.TryGetValue(user, out var conversation))
            return null;

        if (conversation.CompliesUntil is { } end && _timing.CurTime >= end)
        {
            conversation.Attitude = CFNpcAttitude.Unfriendly;
            conversation.CompliesUntil = null;
        }
        if (conversation.Until > _timing.CurTime)
            return conversation;

        component.Speakers.Remove(user);
        return null;
    }

    public CFNpcAttitude Attitude(EntityUid user, EntityUid target)
    {
        var contact = target;
        if (_tribes.TryGetTribe(target, out var tribe))
        {
            if (_tribes.Stance(tribe.Comp, user) == CFTribeStance.Hostile)
                return CFNpcAttitude.Hostile;
            contact = tribe.Owner;
        }

        return Conversation(contact, user)?.Attitude ?? CFNpcAttitude.Indifferent;
    }

    private bool BeginTalk(DoAfterArgs args, EntityUid target, List<EntityUid>? audience = null)
    {
        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        var shops = EntityManager.System<CFShopkeeperServerSystem>();
        if (audience == null)
            shops.Listen(target, id.Value);
        else
        {
            foreach (var listener in audience)
                shops.Listen(listener, id.Value);
        }
        return true;
    }

    public bool StartImpression(EntityUid user, EntityUid target)
    {
        if (!CanTalk(user, target, out var contact))
            return false;

        var prior = Conversation(contact, user);
        if (prior is { CanRetry: false })
            return false;
        if (prior == null && CompOrNull<CFCombatOptionsComponent>(user)?.GladHand == true)
            return Impress(user, target, immediate: true);

        EnsureComp<CFSkillActionsComponent>(user);
        return BeginTalk(new DoAfterArgs(EntityManager, user, TalkSeconds,
            new CFImpressDoAfterEvent(), eventTarget: user, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }, target);
    }

    [SubscribeLocalEvent]
    private void OnImpression(Entity<CFSkillActionsComponent> ent, ref CFImpressDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        Impress(ent, target);
    }

    public bool Impress(EntityUid user, EntityUid target, bool immediate = false)
    {
        if (!CanTalk(user, target, out var contact))
            return false;

        var prior = Conversation(contact, user);
        if (prior != null && (immediate || !prior.CanRetry))
            return false;

        var skill = ImpressionSkill(user, target, out var ability);
        var bonus = ImpressionBonus(user, target, skill);
        if (immediate && CompOrNull<CFCombatOptionsComponent>(user)?.GladHand != true)
        {
            if (!CanGreetQuickly(user, target))
                return false;
            bonus -= 5;
        }

        var degree = _conditions.RollSkill(user, target, skill, ability, CFDefenseType.Will, itemBonus: bonus);
        RecordImpression(user, target, contact, degree, immediate);
        return true;
    }

    private void RecordImpression(EntityUid user, EntityUid target, EntityUid contact, CFDegree degree, bool immediate)
    {
        // A full conversation after a failed introduction replaces the first result.
        var result = CFNpcAttitudes.Impress(CFNpcAttitude.Indifferent, degree);
        var component = EnsureComp<CFConversationComponent>(contact);
        foreach (var (speaker, previous) in component.Speakers)
        {
            if (!Exists(speaker) || previous.Until <= _timing.CurTime)
                component.Speakers.Remove(speaker);
        }

        var prior = component.Speakers.GetValueOrDefault(user);
        component.Speakers[user] = new CFConversation
        {
            // A fresh impression does not restore a spent Lie or another courier attempt.
            Lied = prior?.Lied == true,
            Impersonated = prior?.Impersonated == true,
            Attitude = result,
            CanRetry = immediate && !degree.IsSuccess(),
            Until = _timing.CurTime + ConversationTime,
        };
        var mood = Loc.GetString($"cf-attitude-{result.ToString().ToLowerInvariant()}");
        _popup.PopupEntity(Loc.GetString("cf-attitude-result", ("name", Name(target)), ("mood", mood)), target, user);
    }
}
