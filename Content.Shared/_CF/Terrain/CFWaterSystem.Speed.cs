using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Terrain;

/// <summary>The Commander's signal also reaches squadmates on dry land before they enter the water.</summary>
public sealed partial class CFNavalTrainingEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } member)
            entities.System<CFWaterSystem>().Signal(member);
    }
}

public sealed partial class CFWaterSystem
{
    [Dependency] private CFInventorSystem _inventor = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;

    public void Signal(EntityUid member)
    {
        var walker = EnsureComp<CFTerrainWalkerComponent>(member);
        walker.NavalTrainingUntil = _timing.CurTime + CFBonusSystem.Round;
        _terrain.Recheck(member);
    }

    /// <summary>Recalculate borrowed speeds separately. Taking armor off or ending a tactic
    /// must never replace a swim Speed gained from ancestry or another permanent source.</summary>
    public void RefreshSwimSpeed(EntityUid uid, CFTerrainWalkerComponent walker, int landSpeed)
    {
        var suited = walker.DivingArmor && _inventor.IsWearing(uid);
        var speed = walker.NavalTrainingUntil > _timing.CurTime ? 20 : 0;
        var options = CompOrNull<CFCombatOptionsComponent>(uid);
        if (suited || walker.GearSwims || options is { Raging: true, RagingAthlete: true })
            speed = Math.Max(speed, landSpeed);
        else if (options is { Panache: true, FlamboyantAthlete: true })
            speed = Math.Max(speed, landSpeed / 2);

        walker.WearingDivingArmor = suited;
        if (walker.BorrowedSwimFeet == speed)
            return;

        walker.BorrowedSwimFeet = speed;
        Dirty(uid, walker);
    }

    public void GrantCompanionSwim(EntityUid creature, int feet, bool waterBreathing = false)
    {
        var walker = EnsureComp<CFTerrainWalkerComponent>(creature);
        walker.SwimFeet = Math.Max(walker.SwimFeet, feet);
        walker.WaterBreathing |= waterBreathing;
        Dirty(creature, walker);
        _terrain.Recheck(creature);
    }
}
