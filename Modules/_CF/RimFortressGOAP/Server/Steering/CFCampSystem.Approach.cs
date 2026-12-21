namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    private bool InReach(EntityUid uid, EntityUid target, float distance)
    {
        return _examine.InRangeUnOccluded(uid, target, distance);
    }

    private void Face(EntityUid uid, EntityUid target)
    {
        _steering.Stop(uid);
        var offset = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(uid);
        if (offset.LengthSquared() > 0.01f)
            _transform.SetWorldRotation(uid, Angle.FromWorldVec(offset));
    }

    private bool WalkToBed(EntityUid uid, EntityUid bed)
    {
        if (InReach(uid, bed, 1.2f))
            return false;

        if (!TryRestPoint(uid, _transform.GetMapCoordinates(uid), _transform.GetMapCoordinates(bed), out var goal))
            return false;

        _steering.Travel(uid, goal, alone: true);
        return true;
    }
}
