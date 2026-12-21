using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    private static readonly Vector2[] BedSides =
        [Vector2.Zero, Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY];

    // A solid bed can still be approached from an open side. The travel system handles the route.
    private bool TryRestPoint(EntityUid uid, MapCoordinates here, MapCoordinates bed, out Vector2 goal)
    {
        goal = default;
        var best = float.MaxValue;
        foreach (var side in BedSides)
        {
            var point = bed.Offset(side);
            var distance = Vector2.DistanceSquared(point.Position, here.Position);
            if (distance >= best || !_steering.IsWalkable(uid, point))
                continue;

            goal = point.Position;
            best = distance;
        }

        return best < float.MaxValue;
    }
}
