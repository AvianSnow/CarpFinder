using System.Numerics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Ledge;

namespace Content.Shared.CF.Terrain;

public sealed partial class CFWaterSystem
{
    public void BeginDive(EntityUid uid)
    {
        var walker = EnsureComp<CFTerrainWalkerComponent>(uid);
        walker.DiveUntil = _timing.CurTime + CFBonusSystem.Round;
        walker.DiveSwimUntil = default;
        walker.DiveTiles = 0;
    }

    /// <summary>The horizontal Leap can end over an opening before the vertical impact.</summary>
    public bool LandDive(EntityUid uid, bool impact)
    {
        if (!TryComp(uid, out CFTerrainWalkerComponent? walker) || walker.DiveUntil <= _timing.CurTime)
            return false;

        if (!impact && TryComp(uid, out CFZPhysicsComponent? z) && CFLedgeGraceSystem.OverOpening(z))
            return false;

        walker.DiveUntil = default;
        // The terrain check runs periodically. Use the actual landing tile, including any bridge.
        if (State(uid, Transform(uid), walker, out _) is not (CFWaterState.Swimming or CFWaterState.Submerged)
            || !TryComp(uid, out CFCombatantComponent? combat))
            return false;

        walker.DiveSwimUntil = _timing.CurTime + CFBonusSystem.Round;
        walker.DiveTiles = combat.SpeedFeet / (float) CFMelee.FeetPerTile;
        walker.NextSwimCheck = default;
        _terrain.Recheck(uid);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnDiverMoved(Entity<CFTerrainWalkerComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.DiveTiles <= 0 || args.OnlyRotation)
            return;

        if (args.ParentChanged || ent.Comp.DiveSwimUntil <= _timing.CurTime)
            ent.Comp.DiveTiles = 0;
        else
            ent.Comp.DiveTiles -= Vector2.Distance(args.NewPosition.Position, args.OldPosition.Position);
    }
}
