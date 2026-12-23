using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Actions;

public sealed partial class CFManeuverSystem
{
    /// <summary>Check the chosen maneuver before setting out. Its opponent may still be beyond reach.</summary>
    public bool CanPrepareDashManeuver(EntityUid user, EntityUid target, bool dirtyTrick, out int reachFeet)
    {
        reachFeet = CFFlanking.DefaultReachFeet;
        if (user == target || TerminatingOrDeleted(user) || TerminatingOrDeleted(target)
            || !HasStats(user) || !HasStats(target) || !HasComp<CFActionPoolComponent>(user)
            || !_mobState.IsAlive(user) || !IsEnemy(user, target) || _conditions.IsProne(user)
            || _conditions.CannotActHostile(user) || _conditions.Incapacitated(user)
            || _conditions.IsConfused(user) || _conditions.IsCharmedAgainst(user, target))
            return false;

        if (!dirtyTrick)
            return CanPrepareTrip(user, target, false, out reachFeet);

        return CFModeRequirements.DirtyTrickAction(EntityManager, user) is { } trick
            && (_hands.CountFreeHands(user) > 0 || DirtyTrickWeapon(user) != null)
            && _effects.CanTarget(trick, user, target);
    }

    public bool CanDashManeuver(EntityUid user, EntityUid target, bool dirtyTrick)
    {
        return CanPrepareDashManeuver(user, target, dirtyTrick, out var reach)
            && InReach(user, target, reach)
            && _interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f);
    }

    /// <summary>
    /// The dash owns the action cost and limits this to one attempt. A failed or disrupted attempt counts.
    /// </summary>
    public bool TryDashManeuver(EntityUid user, EntityUid target, bool dirtyTrick)
    {
        if (!_net.IsServer || !CanDashManeuver(user, target, dirtyTrick))
            return false;

        if (!dirtyTrick)
        {
            Trip(user, target);
            return true;
        }

        // Dirty Trick is a manipulate action. A reaction may invalidate the hand, grant or target.
        _strikes.ReactiveStrike(user);
        if (CanDashManeuver(user, target, true) && !_conditions.DisruptsManipulation(user)
            && CFModeRequirements.DirtyTrickAction(EntityManager, user) is { } trick)
            _effects.ResolveTarget(trick, user, target);
        return true;
    }
}
