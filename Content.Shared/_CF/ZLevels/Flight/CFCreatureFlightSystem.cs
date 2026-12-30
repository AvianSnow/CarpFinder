using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Flight;

/// <summary>Creature flight across gaps. The same trait governs slipping, movement speed and navigation.</summary>
public sealed partial class CFCreatureFlightSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFChasmEdgeSystem _chasms = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public bool CanFly(EntityUid uid)
    {
        var active = CompOrNull<CFTraitComponent>(uid)?.HasTrait("Flying") == true
            || CompOrNull<CFCombatantComponent>(uid)?.TrueFlightUntil > _timing.CurTime
            || HasComp<CFBorrowedFlightComponent>(uid);
        return active && !_mobs.IsIncapacitated(uid) && !(CompOrNull<CFCombatantComponent>(uid)?.GroundedUntil > _timing.CurTime);
    }

    /// <summary>The creature cannot fly for a while, whatever gives it flight (an earthbinding rune).</summary>
    public void Ground(EntityUid uid, float seconds)
    {
        if (!TryComp(uid, out CFCombatantComponent? combat))
            return;

        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (until <= combat.GroundedUntil)
            return;

        combat.GroundedUntil = until;
        Dirty(uid, combat);
    }

    /// <summary>The creature's fly Speed in feet: its own, or a better one it has for a while. 0 when it has none.</summary>
    public int FlyFeet(EntityUid uid, CFCombatantComponent? combat = null)
    {
        var own = Resolve(uid, ref combat, false) ? combat.FlySpeedFeet : 0;
        return TryComp(uid, out CFBorrowedFlightComponent? borrowed)
            ? Math.Max(own, borrowed.Feet)
            : own;
    }

    public void TrueFlight(EntityUid uid)
    {
        if (!TryComp(uid, out CFCombatantComponent? combat))
            return;

        combat.TrueFlightUntil = _timing.CurTime + TimeSpan.FromMinutes(1);
        Dirty(uid, combat);
    }

    public void Grant(EntityUid uid, int feet)
    {
        if (feet <= 0 || !TryComp(uid, out CFCombatantComponent? combat))
            return;

        combat.FlySpeedFeet = Math.Max(combat.FlySpeedFeet, feet);
        Dirty(uid, combat);
        var traits = EnsureComp<CFTraitComponent>(uid);
        if (traits.Traits.Add("Flying"))
            Dirty(uid, traits);
    }

    public void GrantBurst(EntityUid uid, int feet)
    {
        if (!TryComp(uid, out CFCombatantComponent? combat))
            return;

        combat.FlightBurstFeet = Math.Max(combat.FlightBurstFeet, feet);
        Dirty(uid, combat);
    }

    public int BurstDistance(EntityUid uid)
    {
        if (!TryComp(uid, out CFCombatantComponent? combat) || combat.FlightBurstFeet <= 0)
            return 0;
        if (CanFly(uid))
            return FlyFeet(uid, combat) is > 0 and var feet ? feet : combat.SpeedFeet;
        return combat.FlightBurstFeet;
    }

    public bool OverGap(EntityUid uid, TransformComponent transform)
    {
        if (HasComp<CFVoidSlipComponent>(uid) || CompOrNull<CFLedgeGraceComponent>(uid) is { Expired: false })
            return true;

        return HasComp<CFChasmSlipComponent>(uid) && transform.GridUid is { } gridUid
            && TryComp(gridUid, out MapGridComponent? grid)
            && _chasms.ChasmAt(gridUid, grid, _map.TileIndicesFor(gridUid, grid, transform.Coordinates)) != null;
    }
}
