using Content.Server.CF.GOAP.Society;
using Content.Shared.Bed.Components;
using Content.Shared.Buckle.Components;
using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;

    private bool FreeBed(EntityUid uid, CFGOAPTribeComponent tribe, EntityUid bed)
    {
        return !TerminatingOrDeleted(bed) && HasComp<HealOnBuckleComponent>(bed)
            && TryComp(bed, out StrapComponent? strap) && strap.BuckledEntities.Count == 0
            && Transform(bed).MapID == Transform(uid).MapID && _tribes.IsFree(tribe, bed, uid);
    }

    private EntityUid? FindBed(EntityUid uid, CFGOAPTribeComponent tribe)
    {
        var here = _transform.GetMapCoordinates(uid);
        var best = CFGOAPSocietySensorSystem.SightTiles;
        EntityUid? result = null;
        foreach (var bed in _lookup.GetEntitiesInRange<HealOnBuckleComponent>(here, best))
        {
            var distance = (_transform.GetWorldPosition(bed) - here.Position).Length();
            if (distance > best || !FreeBed(uid, tribe, bed)
                || !_examine.InRangeUnOccluded(uid, bed, best)
                || !TryRestPoint(uid, here, _transform.GetMapCoordinates(bed), out _))
                continue;

            best = distance;
            result = bed;
        }

        return result;
    }
}
