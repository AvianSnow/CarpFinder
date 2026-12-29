using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Robust.Shared.Physics.Components;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.Terrain;

public sealed partial class CFTerrainSystem
{
    public static bool Steady(CFTerrainWalkerComponent walker, CFTerrainCause cause)
    {
        return walker.SteadyBalance || walker.SteadyOn.Contains(cause)
            || walker.MarshRunner && cause is CFTerrainCause.Water or CFTerrainCause.Tight;
    }

    public static CFDegree BalanceResult(CFTerrainWalkerComponent walker, CFTerrainCause cause, CFDegree roll)
    {
        return roll == CFDegree.Success && Steady(walker, cause) ? CFDegree.CriticalSuccess : roll;
    }

    /// <summary>A check buys a single crossing at the same DC and on the same kind of ground.</summary>
    private CFDifficultTerrainComponent? Footing(TransformComponent xform)
    {
        if (xform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return null;

        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var anchored = _map.GetAnchoredEntities(grid, gridComp, tile);
        CFDifficultTerrainComponent? hardest = null;
        while (anchored.MoveNext(out var entry))
        {
            if (TryComp(entry.Value, out CFDifficultTerrainComponent? terrain) && terrain.BalanceDc > (hardest?.BalanceDc ?? 0))
                hardest = terrain;
        }

        return hardest;
    }

    public bool CanBalance(EntityUid uid)
    {
        if (!_net.IsServer || !HasComp<CFCombatantComponent>(uid) || !TryComp(uid, out PhysicsComponent? body)
            || Airborne(uid, body) || _flight.CanFly(uid) || Footing(Transform(uid)) is not { } floor)
            return false;

        return !TryComp(uid, out CFTerrainWalkerComponent? walker) || !Crossing(walker, floor);
    }

    private bool Crossing(CFTerrainWalkerComponent walker, CFDifficultTerrainComponent floor)
    {
        return walker.BalanceUntil > _timing.CurTime && walker.BalanceCause == floor.Cause
            && walker.BalanceDc == floor.BalanceDc && walker.BalanceTiles > 0;
    }

    public bool TryBalance(EntityUid uid)
    {
        if (!CanBalance(uid))
            return false;

        var floor = Footing(Transform(uid))!;
        var walker = Walker(uid);
        if (!RollBalance(uid, walker, floor))
            return false;
        Recheck(uid);
        return true;
    }

    private bool RollBalance(EntityUid uid, CFTerrainWalkerComponent walker, CFDifficultTerrainComponent floor)
    {
        var pool = EntityManager.System<CFActionPoolSystem>();
        if (!pool.TrySpendActions(uid, 1))
            return false;

        var conditions = EntityManager.System<CFConditionSystem>();
        var degree = conditions.RollSkillAgainst(uid, "Acrobatics", CFAbility.Dexterity, floor.BalanceDc, out var total, also: CFBonusStat.Balance);
        degree = BalanceResult(walker, floor.Cause, degree);
        walker.BalanceCause = floor.Cause;
        walker.BalanceDc = floor.BalanceDc;
        walker.BalanceLast = Transform(uid).Coordinates;
        walker.BalanceDegree = degree;
        walker.BalanceTiles = Comp<CFCombatantComponent>(uid).SpeedFeet / CFMelee.FeetPerTile;
        if (degree == CFDegree.Success)
            walker.BalanceTiles *= 0.5f;
        walker.BalanceUntil = _timing.CurTime + (degree >= CFDegree.Success ? CFBonusSystem.Round : TimeSpan.FromSeconds(2));
        if (degree == CFDegree.CriticalFailure)
            conditions.KnockProne(uid);

        var message = degree switch
        {
            CFDegree.CriticalSuccess => "cf-balance-critical",
            CFDegree.Success => "cf-balance-success",
            CFDegree.Failure => "cf-balance-failure",
            _ => "cf-balance-fall",
        };
        EntityManager.System<SharedPopupSystem>().PopupEntity(Loc.GetString(message, ("total", total), ("dc", floor.BalanceDc)), uid, uid);
        return true;
    }

    /// <summary>Holding a direction attempts Balance automatically, including for creatures steered by GOAP.</summary>
    private float BalanceSpeed(EntityUid uid, CFTerrainWalkerComponent walker, CFDifficultTerrainComponent? floor)
    {
        if (floor == null)
        {
            walker.BalanceUntil = default;
            return 1f;
        }

        if (Crossing(walker, floor))
        {
            var here = Transform(uid).Coordinates;
            if (walker.BalanceLast.TryDistance(EntityManager, here, out var distance))
                walker.BalanceTiles -= distance;
            else
                walker.BalanceTiles = 0;
            walker.BalanceLast = here;
        }

        if (!Crossing(walker, floor))
        {
            if (!TryComp(uid, out InputMoverComponent? mover) || !mover.HasDirectionalMovement && mover.CurTickSprintMovement == Vector2.Zero
                || !EntityManager.System<CFActionPoolSystem>().CanAffordActions(uid, 1)
                || !RollBalance(uid, walker, floor))
                return 0f;
        }

        return walker.BalanceDegree switch
        {
            CFDegree.CriticalSuccess => 1f,
            CFDegree.Success => Difficult,
            _ => 0f,
        };
    }
}
