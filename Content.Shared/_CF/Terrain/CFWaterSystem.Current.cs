using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Popups;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.CF.Terrain;

public sealed partial class CFWaterSystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public int SwimBonus(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        return CircumstanceSwimBonus(uid, walker) + ItemSwimBonus(uid, walker);
    }

    /// <summary>What gear adds to a Swim check beyond any better item bonus to Athletics the check already has.</summary>
    private int ItemSwimBonus(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        if (walker.GearSwimBonus <= 0 || !TryComp(uid, out CFBonusesComponent? bonuses))
            return walker.GearSwimBonus;

        var existing = 0;
        foreach (var active in bonuses.Bonuses)
        {
            if (active.Stat == CFBonusStat.SkillChecks && active.Type == CFBonusType.Item
                && active.Trait == null && active.Skill is null or "Athletics")
                existing = Math.Max(existing, active.Value);
        }

        return Math.Max(0, walker.GearSwimBonus - existing);
    }

    private int CircumstanceSwimBonus(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        var bonus = Math.Max(walker.SwimBonus, walker.ActiveSwimFeet > 0 ? 4 : 0);
        if (bonus == 0 || !TryComp(uid, out CFBonusesComponent? bonuses))
            return bonus;

        // RollSkillAgainst already includes the best general or Athletics circumstance bonus.
        var existing = 0;
        foreach (var active in bonuses.Bonuses)
        {
            if (active.Stat == CFBonusStat.SkillChecks && active.Type == CFBonusType.Circumstance
                && active.Trait == null && active.Skill is null or "Athletics")
                existing = Math.Max(existing, active.Value);
        }

        return Math.Max(0, bonus - existing);
    }

    /// <summary>One attempt per six seconds while in rough water, even when crossing several river tiles.</summary>
    public void CheckCurrent(EntityUid uid, CFTerrainWalkerComponent walker, Entity<CFWaterTileComponent> tile, PhysicsComponent body)
    {
        if (walker.Water is not (CFWaterState.Swimming or CFWaterState.Submerged) || tile.Comp.SwimDc <= 0)
        {
            walker.NextSwimCheck = default;
            walker.SwimResult = null;
            return;
        }

        if (walker.NextSwimCheck > _timing.CurTime)
            return;

        walker.NextSwimCheck = _timing.CurTime + CFBonusSystem.Round;
        var result = _conditions.RollSkillAgainst(uid, "Athletics", CFAbility.Strength, tile.Comp.SwimDc,
            out var total, itemBonus: SwimBonus(uid, walker));
        var diving = walker.DiveSwimUntil > _timing.CurTime;
        result = SwimDegree(walker, result, diving);
        walker.SwimResult = result;
        if (diving && result.IsSuccess())
            _conditions.GainPanache(uid);
        _popup.PopupEntity(Loc.GetString(result.IsSuccess() ? "cf-water-swim-success" : "cf-water-swim-failed",
            ("roll", total), ("dc", tile.Comp.SwimDc)), uid, uid);
        if (result.IsSuccess())
            return;

        if (result == CFDegree.CriticalFailure)
            SpendBreath(uid);

        if (tile.Comp.CurrentFeet <= 0)
        {
            // With nowhere to drift, sink below the surface if the water is deep enough.
            if (walker.Water != CFWaterState.Submerged)
                _conditions.KnockProne(uid);
            return;
        }

        if (body.BodyType != BodyType.Static)
        {
            var direction = _transform.GetWorldRotation(tile.Owner).RotateVec(tile.Comp.Current.ToVec());
            var speed = tile.Comp.CurrentFeet / CFMelee.FeetPerTile * 6f;
            _physics.SetLinearVelocity(uid, direction * speed, body: body);
        }
    }

    public static CFDegree SwimDegree(CFTerrainWalkerComponent walker, CFDegree result, bool diving = false)
    {
        if (diving && result == CFDegree.CriticalFailure)
            return CFDegree.Failure;
        return result == CFDegree.Success && (walker.RiverSwimmer || diving) ? CFDegree.CriticalSuccess : result;
    }
}
