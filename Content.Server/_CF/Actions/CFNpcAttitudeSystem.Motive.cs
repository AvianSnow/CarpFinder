using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Party;
using Content.Shared.CF.Shop;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.CF.Actions;

/// <summary>Remember what a speaker has already read. A changed situation permits a new check.</summary>
[RegisterComponent]
public sealed partial class CFMotiveComponent : Component
{
    public readonly Dictionary<EntityUid, CFMotive> Observers = new();
}

public readonly record struct CFMotive(CFNpcAttitude Mood, CFTribeStance? Stance, bool Controlled, bool Confused, bool UnderPressure);

public sealed partial class CFNpcAttitudeSystem
{
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFLightSystem _light = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;

    private void AddSenseMotive(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (!CanSense(user, target, out _))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-motive-verb"),
            Act = () => SenseMotive(user, target),
        });
    }

    private bool CanSense(EntityUid user, EntityUid target, out CFMotive motive)
    {
        motive = default;
        if (user == target || !Exists(user) || !Exists(target) || HasComp<ActorComponent>(target)
            || HasComp<CFPlayerCharacterComponent>(target) || !HasComp<CFCombatantComponent>(user)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || !_blocker.CanInteract(user, target)
            || _conditions.Has(user, CFConditionKind.Blinded) || _stealth.IsUnseenBy(target, user)
            || !_interaction.InRangeUnobstructed(user, target, 4f)
            || _light.Obscured(target, user) == CFObscured.Hidden)
            return false;

        var contact = target;
        CFTribeStance? stance = null;
        if (_tribes.TryGetTribe(target, out var tribe))
        {
            contact = tribe.Owner;
            stance = _tribes.Stance(tribe.Comp, user);
        }
        else if (!TryComp(target, out CFShopkeeperComponent? keeper) || keeper.LeaveAt != null)
            return false;

        motive = new CFMotive(Attitude(user, target), stance,
            _conditions.Has(target, CFConditionKind.Controlled), _conditions.IsConfused(target),
            Conversation(contact, user)?.CompliesUntil != null);
        return !TryComp(target, out CFMotiveComponent? seen)
            || !seen.Observers.TryGetValue(user, out var prior)
            || motive != prior;
    }

    public bool SenseMotive(EntityUid user, EntityUid target)
    {
        if (!CanSense(user, target, out var motive) || !_actions.TrySpendActions(user, 1))
            return false;

        EnsureComp<CFMotiveComponent>(target).Observers[user] = motive;
        var dc = 10;
        if (TryComp(target, out CFCombatantComponent? combat) && TryComp(target, out CFAbilityScoreComponent? abilities))
        {
            dc += CFDefense.SkillModifier(_prototypes, combat, abilities, "Deception", CFAbility.Charisma,
                _conditions.SkillBonus(target, "Deception"), _conditions.Frightened(target));
        }

        var modifier = _conditions.PerceptionModifier(user) + _conditions.TakeAid(user);
        var die = _bonuses.RollWithFortune(user, _random, _random.Next(1, 21), false, out var altered);
        if (!altered)
            EntityManager.System<CFHeroPointSystem>().TryReroll(user, ref die, modifier, dc);

        var degree = CFDegrees.DegreeOfSuccess(die, modifier, dc);
        _popup.PopupEntity(Loc.GetString(MotiveMessage(motive, degree)), target, user);
        return true;
    }

    public static string MotiveMessage(CFMotive motive, CFDegree degree)
    {
        var abnormal = motive.Controlled || motive.Confused || motive.UnderPressure;
        if (degree == CFDegree.CriticalFailure)
            return abnormal || motive.Mood <= CFNpcAttitude.Unfriendly ? "cf-motive-safe" : "cf-motive-danger";

        if (degree != CFDegree.CriticalSuccess)
            return degree == CFDegree.Success && abnormal ? "cf-motive-odd" : "cf-motive-normal";

        if (motive.Controlled)
            return "cf-motive-controlled";
        if (motive.Confused)
            return "cf-motive-confused";
        if (motive.UnderPressure)
            return "cf-motive-pressure";
        if (motive.Mood <= CFNpcAttitude.Unfriendly)
            return "cf-motive-danger";
        if (motive.Stance == CFTribeStance.Parley)
            return "cf-motive-parley";
        return motive.Mood >= CFNpcAttitude.Friendly || motive.Stance == CFTribeStance.Peace
            ? "cf-motive-safe" : "cf-motive-neutral";
    }
}
