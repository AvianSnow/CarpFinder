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
            || CompOrNull<CFCombatantComponent>(uid)?.TrueFlightUntil > _timing.CurTime;
        return active && !_mobs.IsIncapacitated(uid);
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
            return combat.FlySpeedFeet > 0 ? combat.FlySpeedFeet : combat.SpeedFeet;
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
