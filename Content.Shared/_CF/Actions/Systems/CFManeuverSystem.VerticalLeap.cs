using Content.Shared.ActionBlocker;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;

namespace Content.Shared.CF.Actions;

public sealed partial class CFManeuverSystem
{
    public int VerticalLeapFeet(EntityUid user)
    {
        var options = CompOrNull<CFCombatOptionsComponent>(user);
        return options?.AthleticMovement == true || options?.PowerfulLeap == true ? 5 : 3;
    }

    private bool CanLeapVertically(EntityUid user)
    {
        return HasStats(user) && _mobState.IsAlive(user) && !_conditions.IsProne(user)
               && !_conditions.Has(user, CFConditionKind.Immobilized)
               && !_conditions.Has(user, CFConditionKind.Restrained)
               && EntityManager.System<ActionBlockerSystem>().CanMove(user)
               && HasComp<CFZMapComponent>(Transform(user).MapUid)
               && TryComp(user, out CFZPhysicsComponent? z)
               && z is { VelocityGravity: true, GravityMultiplier: > 0, CachedStickyGround: false }
               && MathF.Abs(z.Velocity) < 0.01f
               && MathF.Abs(z.LocalPosition - z.CachedGroundHeight) < 0.01f;
    }

    public bool TryVerticalLeap(EntityUid user)
    {
        if (!_net.IsServer || !CanLeapVertically(user) || !_actions.TrySpendActions(user, 1))
            return false;

        var feet = VerticalLeapFeet(user);
        var z = Comp<CFZPhysicsComponent>(user);
        var gravity = CFSharedZLevelsSystem.ZGravityForce * z.GravityMultiplier;
        var velocity = MathF.Sqrt(2 * gravity * feet / CFFallRules.LevelFeet);
        EntityManager.System<CFSharedZLevelsSystem>().SetZVelocity((user, z), velocity);
        _popup.PopupEntity(Loc.GetString("cf-act-high-jump", ("feet", feet)), user, user);
        return true;
    }
}
