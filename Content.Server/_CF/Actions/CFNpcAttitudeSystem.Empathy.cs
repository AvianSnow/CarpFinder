using Content.Server.CF.Companions;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Influence;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Party;
using Content.Shared.CF.Traits;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

/// <summary>One audience at a time. The animal still defends itself against other parties.</summary>
[RegisterComponent]
public sealed partial class CFWildListenerComponent : Component
{
    public EntityUid Speaker;
    public TimeSpan PeaceUntil;
    public bool Listening;
}

public sealed partial class CFNpcAttitudeSystem
{
    private static readonly ProtoId<CFTraitPrototype> Animal = "Animal";
    private static readonly ProtoId<CFTraitPrototype> Plant = "Plant";
    private static readonly ProtoId<CFTraitPrototype> Fungus = "Fungus";
    private static readonly ProtoId<CFTraitPrototype> Mindless = "Mindless";

    private static readonly ProtoId<CFTraitPrototype> Beast = "Beast";

    // All three silhouettes can stand upright. The kit changes only the observer's impression of size.
    private string? WildRole(EntityUid user, EntityUid target)
    {
        if (user == target || !TryComp(user, out CFPreparedDisguiseComponent? kit) || kit.SeenBy.Contains(target)
            || CompOrNull<CFCombatOptionsComponent>(user)?.WolfInSheepsClothing != true
            || !TryComp(user, out CFCombatantComponent? combat) || !HasComp<CFAbilityScoreComponent>(user)
            || !TryComp(target, out CFTraitComponent? traits) || traits.HasTrait(Mindless)
            || !HasComp<CFGOAPComponent>(target) || HasComp<CFGOAPSiegeComponent>(target)
            || HasComp<CFGOAPSocialComponent>(target) || HasComp<CFCompanionComponent>(target)
            || HasComp<ActorComponent>(target) || HasComp<CFPlayerCharacterComponent>(target)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || _conditions.Incapacitated(user)
            || _conditions.Incapacitated(target) || _conditions.Has(target, CFConditionKind.Blinded)
            || !_blocker.CanInteract(user, target) || !_interaction.InRangeUnobstructed(user, target, 4f)
            || _light.Obscured(user, target) == CFObscured.Hidden || _stealth.IsUnseenBy(user, target))
            return null;

        var role = traits.HasTrait(Animal)
            ? combat.Size <= CFSize.Small ? "cf-disguise-cub" : "cf-disguise-bear"
            : traits.HasTrait(Beast) && combat.Size >= CFSize.Medium ? "cf-disguise-owlbear"
            : traits.HasTrait(Plant) && combat.Size <= CFSize.Medium ? "cf-disguise-sapling"
            : null;
        return kit.Role == null || kit.Role == role ? role : null;
    }

    public bool ImpersonateWild(EntityUid user, EntityUid target)
    {
        if (WildRole(user, target) is not { } role)
            return false;

        var kit = Comp<CFPreparedDisguiseComponent>(user);
        kit.Role = role;
        kit.SeenBy.Add(target);
        var check = _conditions.RollSkillAgainst(user, "Deception", CFAbility.Charisma,
            _conditions.PerceptionDc(target), out _, secret: true);
        if (check.IsSuccess())
        {
            kit.Fooled.Add(target);
            EnsureComp<CFWildListenerComponent>(target);
            StopPursuit(target);
        }
        _popup.PopupEntity(Loc.GetString(check.IsSuccess() ? "cf-disguise-wild-pass" : "cf-disguise-fail"), target, user);
        return true;
    }

    private bool CanConverse(EntityUid user, EntityUid target, bool performing = false)
    {
        if (user == target || !Exists(user) || !Exists(target)
            || !TryComp(user, out CFCombatOptionsComponent? options)
            || !TryComp(target, out CFTraitComponent? traits) || traits.HasTrait(Mindless)
            || !HasComp<CFGOAPComponent>(target) || HasComp<CFGOAPSiegeComponent>(target)
            || HasComp<CFGOAPSocialComponent>(target) || HasComp<CFCompanionComponent>(target)
            || HasComp<ActorComponent>(target) || HasComp<CFPlayerCharacterComponent>(target)
            || !HasComp<CFCombatantComponent>(user) || !HasComp<CFAbilityScoreComponent>(user)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || _conditions.Incapacitated(target)
            || _conditions.Incapacitated(user) || !performing && _conditions.Deafened(user) || _conditions.Deafened(target)
            || !_blocker.CanSpeak(user) || !_blocker.CanInteract(user, target)
            || !_interaction.InRangeUnobstructed(user, target, 4f))
            return false;

        if (performing)
            return options.ZoophonicCommunication && traits.HasTrait(Animal);

        return options.AnimalEmpathy && traits.HasTrait(Animal)
            || options.PlantEmpathy && (traits.HasTrait(Plant) || traits.HasTrait(Fungus));
    }

    private bool CanApproach(EntityUid user, EntityUid target, bool performing = false)
    {
        return CanConverse(user, target, performing)
            && !(CompOrNull<CFWildListenerComponent>(target)?.PeaceUntil > _timing.CurTime)
            && Conversation(target, user) == null;
    }

    [SubscribeLocalEvent]
    private void OnEmpathyVerbs(Entity<CFGOAPComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract)
            return;
        if (WildRole(user, ent) is { } role)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(role),
                Act = () => ImpersonateWild(user, ent),
            });
        }
        if (CanApproach(user, ent, performing: true))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-zoophonia-request"),
                Act = () => RequestByPerformance(user, ent),
            });
        }

        if (!CanApproach(user, ent))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-empathy-talk"),
            Act = () => StartEmpathy(user, ent),
        });
    }

    public bool RequestByPerformance(EntityUid user, EntityUid target)
    {
        if (!CanApproach(user, target, performing: true) || !_actions.TrySpendActions(user, 1))
            return false;

        // A Request can get a visible concession. It does not teach the bard to understand the answer.
        var result = _conditions.RollSkill(user, target, "Performance", CFAbility.Charisma, CFDefenseType.Will);
        EnsureComp<CFConversationComponent>(target).Speakers[user] = new CFConversation
        {
            Attitude = result == CFDegree.CriticalFailure ? CFNpcAttitude.Unfriendly : CFNpcAttitude.Indifferent,
            Requested = true,
            Until = _timing.CurTime + ConversationTime,
        };
        if (!result.IsSuccess())
        {
            _popup.PopupEntity(Loc.GetString("cf-zoophonia-refused"), target, user);
            return true;
        }

        var listener = EnsureComp<CFWildListenerComponent>(target);
        listener.Speaker = user;
        listener.Listening = false;
        GrantSafePassage(user, target, listener, result);
        StopPursuit(target);
        return true;
    }

    public bool StartEmpathy(EntityUid user, EntityUid target)
    {
        if (!CanApproach(user, target))
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TalkSeconds,
            new CFEmpathyDoAfterEvent(), eventTarget: user, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }))
            return false;

        // Give the speaker a chance to finish. Cancelling cannot keep the animal in a permanent truce.
        var listener = EnsureComp<CFWildListenerComponent>(target);
        listener.Speaker = user;
        listener.Listening = true;
        listener.PeaceUntil = _timing.CurTime + TimeSpan.FromSeconds(TalkSeconds + 1);
        EnsureComp<CFConversationComponent>(target).Speakers[user] = new CFConversation
        {
            Attitude = CFNpcAttitude.Indifferent,
            Until = _timing.CurTime + TimeSpan.FromMinutes(1),
        };
        StopPursuit(target);
        return true;
    }

    private void StopPursuit(EntityUid target)
    {
        var brain = Comp<CFGOAPComponent>(target);
        if (brain.Target is { } enemy && _tribes.Ignores(target, enemy))
        {
            brain.Target = null;
            brain.Lkp = null;
        }
        if (brain.Target == null)
        {
            EntityManager.System<CFGOAPSystem>().Shutdown((target, brain));
            brain.NextThink = TimeSpan.Zero;
        }
    }

    [SubscribeLocalEvent]
    private void OnEmpathy(Entity<CFSkillActionsComponent> ent, ref CFEmpathyDoAfterEvent args)
    {
        if (args.Handled || args.Target is not { } target || !TryComp(target, out CFWildListenerComponent? listener)
            || !listener.Listening || listener.Speaker != ent.Owner)
            return;

        args.Handled = true;
        listener.Listening = false;
        listener.PeaceUntil = TimeSpan.Zero;
        if (args.Cancelled || !CanConverse(ent, target) || Conversation(target, ent) == null)
            return;

        var degree = _conditions.RollSkill(ent, target, "Diplomacy", CFAbility.Charisma, CFDefenseType.Will);
        RecordImpression(ent, target, target, degree, immediate: false);
        if (!degree.IsSuccess())
            return;

        GrantSafePassage(ent, target, listener, degree);
        _popup.PopupEntity(Loc.GetString(DangerHint(ent, target)), target, ent);
    }

    private void GrantSafePassage(EntityUid user, EntityUid target, CFWildListenerComponent listener, CFDegree degree)
    {
        var seconds = degree == CFDegree.CriticalSuccess ? 120 : 60;
        listener.PeaceUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Comp<CFConversationComponent>(target).Speakers[user].Until = listener.PeaceUntil;
        _popup.PopupEntity(Loc.GetString("cf-empathy-peace", ("name", Name(target)), ("seconds", seconds)), target, user);
    }

    [SubscribeLocalEvent]
    private void OnWildOrders(Entity<CFWildListenerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanAskToSeek(user, ent))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-mount-command-seek"),
            Act = () => AskToSeek(user, ent),
        });
    }

    private bool CanAskToSeek(EntityUid user, EntityUid animal)
    {
        return TryComp(animal, out CFWildListenerComponent? listener)
            && !listener.Listening && listener.Speaker == user && listener.PeaceUntil > _timing.CurTime
            && CanConverse(user, animal) && Comp<CFTraitComponent>(animal).HasTrait(Animal)
            && Attitude(user, animal) >= CFNpcAttitude.Friendly
            && _actions.CanAffordActions(animal, 1);
    }

    public bool AskToSeek(EntityUid user, EntityUid animal)
    {
        if (!CanAskToSeek(user, animal) || !_actions.TrySpendCommand(user))
            return false;

        // A truce is not ownership. The speaker may ask for a search, never direct a wild animal to fight.
        return EntityManager.System<CFTrainedMountSystem>().ObeysOrder(user, animal, Attitude(user, animal))
            && EntityManager.System<CFStealthSystem>().TrySeek(animal, _transform.GetMapCoordinates(animal), user);
    }

    [SubscribeLocalEvent]
    private void OnListenerHurt(Entity<CFWildListenerComponent> ent, ref CFDamagedEvent args)
    {
        if (args.Amount <= 0 || !Exists(args.Source))
            return;

        if (TryComp(args.Source, out CFPreparedDisguiseComponent? kit))
            kit.Fooled.Remove(ent.Owner);

        if (ent.Comp.PeaceUntil <= _timing.CurTime || !_tribes.Ignores(ent, args.Source))
            return;

        ent.Comp.Listening = false;
        ent.Comp.PeaceUntil = TimeSpan.Zero;
        if (Conversation(ent, ent.Comp.Speaker) is { } talk)
            talk.Attitude = CFNpcAttitude.Hostile;
    }

    /// <summary>A warning does not reveal a trap's position or grant detection.</summary>
    public string DangerHint(EntityUid user, EntityUid animal)
    {
        const float range = 8f;
        var here = _transform.GetMapCoordinates(animal);
        foreach (var trap in _lookup.GetEntitiesInRange<CFHazardComponent>(here, range))
        {
            if (trap.Comp.Armed && _interaction.InRangeUnobstructed(animal, trap.Owner, range))
                return "cf-empathy-hazard";
        }

        var factions = EntityManager.System<CFFactionSystem>();
        var senses = EntityManager.System<CFGOAPInfluenceMapSystem>();
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(here, range))
        {
            if (other.Owner == animal || other.Owner == user || !_mobs.IsAlive(other)
                || factions.GetAlliance(user, other) != CFAlliance.Opposition || _tribes.Ignores(other, user))
                continue;
            if (senses.CanLocate(animal, other) && _interaction.InRangeUnobstructed(animal, other.Owner, range))
                return "cf-empathy-enemy";
        }

        return "cf-empathy-quiet";
    }
}
