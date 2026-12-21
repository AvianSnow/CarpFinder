using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.ZLevels.Flight;

/// <summary>Creature flight across gaps. The same trait governs slipping, movement speed and navigation.</summary>
public sealed partial class CFCreatureFlightSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFChasmEdgeSystem _chasms = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public bool CanFly(EntityUid uid)
    {
        return CompOrNull<CFTraitComponent>(uid)?.HasTrait("Flying") == true && !_mobs.IsIncapacitated(uid);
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

    public bool OverGap(EntityUid uid, TransformComponent transform)
    {
        if (HasComp<CFVoidSlipComponent>(uid) || CompOrNull<CFLedgeGraceComponent>(uid) is { Expired: false })
            return true;

        return HasComp<CFChasmSlipComponent>(uid) && transform.GridUid is { } gridUid
            && TryComp(gridUid, out MapGridComponent? grid)
            && _chasms.ChasmAt(gridUid, grid, _map.TileIndicesFor(gridUid, grid, transform.Coordinates)) != null;
    }
}
