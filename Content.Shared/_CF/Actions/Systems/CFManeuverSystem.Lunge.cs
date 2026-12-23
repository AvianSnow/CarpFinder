using Content.Shared.Actions.Events;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Wieldable.Components;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFLungeComponent : Component;

public sealed partial class CFManeuverSystem
{
    // CFActLunge menu values. The chosen maneuver replaces the Strike.
    private enum LungeMode : byte
    {
        Strike = 1,
        Shove,
        Disarm,
        Trip,
    }

    private bool CanLunge(EntityUid action, EntityUid user, EntityUid target, out LungeMode mode,
        out CFStrikeWeaponStats stats, out EntityUid weapon)
    {
        mode = (LungeMode) Comp<CFModeChoiceComponent>(action).Chosen;
        if (!_strikes.TryMeleeWeapon(user, out stats, out weapon) || weapon == user || stats.Ranged
            || CompOrNull<CFWeaponComponent>(weapon)?.Hands == CFWeaponHands.Two
            && CompOrNull<WieldableComponent>(weapon)?.Wielded != true
            || user == target || !HasStats(user) || !HasStats(target) || !IsEnemy(user, target)
            || !_mobState.IsAlive(user) || _conditions.CannotActHostile(user)
            || _conditions.IsCharmedAgainst(user, target) || _conditions.Has(user, CFConditionKind.Restrained))
            return false;

        // Add the extra five feet after comparing natural and weapon reach. Never change the weapon itself.
        var weaponReach = _weapons.ReachFeet(weapon);
        var reach = Math.Max(weaponReach, Comp<CFCombatantComponent>(user).NaturalReachFeet) + 5;
        if (!InReach(user, target, reach)
            || !_interaction.InRangeUnobstructed(user, target, _sizes.ReachTo(user, target, reach) + 0.1f))
            return false;

        return mode switch
        {
            LungeMode.Strike => true,
            LungeMode.Shove => stats.Traits.Shove && _sizes.CanManeuver(user, target),
            LungeMode.Disarm => stats.Traits.Disarm && CanDisarm(user, target, reach - weaponReach),
            LungeMode.Trip => stats.Traits.Trip && CanTrip(user, target, false, reach - weaponReach),
            _ => false,
        };
    }

    [SubscribeLocalEvent]
    private void OnLungeAttempt(Entity<CFLungeComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && args.Target is { } target && !CanLunge(ent, args.User, target, out _, out _, out _))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-lunge-invalid");
        }
    }

    [SubscribeLocalEvent]
    private void OnLunge(Entity<CFLungeComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (!_actions.CanAffordActions(user, 1)
            || !CanLunge(ent, user, target, out var mode, out var stats, out var weapon))
            return;

        // CFActivityTarget pays once. Each resolver handles its own attack penalty.
        args.Handled = true;
        switch (mode)
        {
            case LungeMode.Strike:
                _strikes.PerformStrike(user, target, stats, weapon, melee: true);
                break;
            case LungeMode.Shove:
                Shove(user, target);
                break;
            case LungeMode.Disarm:
                ResolveDisarm(user, target);
                break;
            case LungeMode.Trip:
                Trip(user, target);
                break;
        }
    }
}
