using Content.Shared.CF.Actions;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Combat;

public sealed partial class CFConditionSystem
{
    public bool Deafened(EntityUid uid) => Value(uid, CFConditionKind.Deafened) > 0 || Petrified(uid);

    private bool CanHearThreat(EntityUid user, EntityUid target)
    {
        return !Deafened(target) || CompOrNull<CFCombatOptionsComponent>(user)?.IntimidatingGlare == true;
    }

    /// <summary>Extra penalty when the only way to locate the creature is by ear.</summary>
    public int HearingPenalty(EntityUid uid)
    {
        if (Value(uid, CFConditionKind.RingingEars) == 0)
            return 0;

        var existing = Math.Max(Stupefied(uid), Value(uid, CFConditionKind.Fascinated) > 0 ? 2 : 0);
        return Math.Max(0, 4 - existing);
    }

    /// <summary>Apply a single flat check after the action is valid. Ordinary costs are paid on completion.</summary>
    public bool DisruptsAction(EntityUid user, EntityUid action)
    {
        // Escape uses the movement input directly. Prevent other attacks and manipulate
        // actions on both sides before spending resources or triggering any of their effects.
        if (Has(user, CFConditionKind.Restrained))
        {
            var traits = EntityManager.System<CFEffectSystem>().SourceTraits(action);
            if (traits.Contains("Attack") || traits.Contains("Manipulate"))
                return true;
        }

        if (!_net.IsServer || !NeedsDisruptionCheck(user, action) || !FailsDisruptionCheck(user))
            return false;

        _actions.TrySpendActions(user, _actions.ActionCount(action, user));
        return true;
    }

    public bool NeedsDisruptionCheck(EntityUid user, EntityUid action)
    {
        if (!HasComp<CFRadialSlotComponent>(action))
            return false;

        var deaf = Deafened(user);
        var distracted = Value(user, CFConditionKind.DistractedHands) > 0;
        if (!deaf && !distracted)
            return false;

        var traits = EntityManager.System<CFEffectSystem>().SourceTraits(action);
        // Verbal threats also have a non-radial entry point. TryDemoralize checks both paths.
        return distracted && traits.Contains("Manipulate")
            || deaf && traits.Contains("Auditory")
                && CompOrNull<CFActivityComponent>(action)?.Kind != CFActivityKind.Demoralize;
    }

    public bool DisruptsManipulation(EntityUid user)
    {
        return (Value(user, CFConditionKind.DistractedHands) > 0
            || CompOrNull<CFConditionComponent>(user)?.Grabbed == true) && FailsDisruptionCheck(user);
    }

    internal bool FailsDisruptionCheck(EntityUid user)
    {
        if (_random.Next(1, 21) >= 5)
            return false;

        _popup.PopupEntity(Loc.GetString("cf-cond-action-disrupted"), user, user);
        return true;
    }
}
