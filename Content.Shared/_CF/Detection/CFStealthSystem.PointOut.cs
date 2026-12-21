using Content.Shared.ActionBlocker;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Party;
using Content.Shared.Interaction;

namespace Content.Shared.CF.Detection;

public sealed partial class CFStealthSystem
{
    private bool SeesGesture(EntityUid observer, EntityUid pointer)
    {
        return !_conditions.Has(observer, CFConditionKind.Blinded)
            && CompOrNull<CFSensesComponent>(observer)?.Sightless != true
            && !_conditions.Petrified(observer)
            && !IsUnseenBy(pointer, observer)
            && !IsInvisible(pointer)
            && _light.Obscured(pointer, observer) != CFObscured.Hidden
            && EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(observer, pointer, AwarenessTiles);
    }

    private List<EntityUid> CanFollowPoint(EntityUid user, EntityUid target)
    {
        var allies = new List<EntityUid>();
        if (user == target || !TryComp(target, out CFStealthComponent? stealth) || !stealth.Active
            || !HasComp<CFCombatantComponent>(user) || !_mobState.IsAlive(user) || _conditions.Incapacitated(user)
            || _conditions.Has(user, CFConditionKind.Restrained) || Detection(target, user) == CFDetection.Undetected
            || _conditions.Has(user, CFConditionKind.Blinded) || CompOrNull<CFSensesComponent>(user)?.Sightless == true
            || _light.Obscured(target, user) == CFObscured.Hidden
            || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, target, AwarenessTiles))
            return allies;

        var party = EntityManager.System<CFPartySystem>();
        foreach (var (observer, detection) in stealth.Detection)
        {
            if (detection != CFDetection.Undetected || observer == user || observer == target || !Exists(observer)
                || !party.SameParty(observer, user) || !_mobState.IsAlive(observer)
                || Detection(target, observer) != CFDetection.Undetected || !SeesGesture(observer, user)
                || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(observer, target, AwarenessTiles))
                continue;
            allies.Add(observer);
        }
        return allies;
    }

    /// <summary>A party member learns the square, but still needs to Seek to see the creature clearly.</summary>
    public bool TryPointOut(EntityUid user, EntityUid target)
    {
        if (!_net.IsServer)
            return false;
        var allies = CanFollowPoint(user, target);
        if (allies.Count == 0 || !_actions.TrySpendActions(user, 1) || _conditions.DisruptsManipulation(user))
            return false;

        var languages = EntityManager.System<CFLanguageSystem>();
        languages.TryGetSpoken(user, out var language);
        var speaking = EntityManager.System<ActionBlockerSystem>().CanSpeak(user);
        var stealth = Comp<CFStealthComponent>(target);
        foreach (var ally in allies)
        {
            var understands = speaking && !_conditions.Deafened(ally)
                && (language == null || languages.Understands(ally, language.ID));
            if (!understands && !CFDefense.Roll(_random, _conditions.PerceptionModifier(ally),
                    _conditions.StealthDc(target)).IsSuccess())
            {
                _popup.PopupEntity(Loc.GetString("cf-stealth-point-missed"), user, ally);
                continue;
            }

            stealth.Detection[ally] = CFDetection.Hidden;
            _popup.PopupEntity(Loc.GetString("cf-stealth-point-noticed", ("user", user)), target, ally);
        }
        Dirty(target, stealth);
        return true;
    }
}
