using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Robust.Shared.Map;

namespace Content.Server.CF.Actions;

/// <summary>Apply the Athletics limit to each move-pulled request, including retargeting an ongoing move.</summary>
public sealed partial class CFRepositionSystem : EntitySystem
{
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public bool TryLimit(EntityUid user, EntityUid target, ref EntityCoordinates destination)
    {
        if (CompOrNull<CFConditionComponent>(target)?.Grabbed != true)
            return true;

        var start = Transform(target).Coordinates;
        if (_transform.GetMapCoordinates(target).MapId != _transform.ToMapCoordinates(destination).MapId
            || !_maneuvers.TryReposition(user, target, out var feet))
            return false;

        var end = _transform.WithEntityId(destination, start.EntityId);
        if (end.Position != start.Position)
        {
            feet = EntityManager.System<CFBladeBrakeSystem>().Limit(target, feet);
            if (feet == 0)
                return false;
        }

        destination = new EntityCoordinates(start.EntityId, Limit(start.Position, end.Position, feet));
        return true;
    }

    public static Vector2 Limit(Vector2 start, Vector2 end, int feet)
    {
        var offset = end - start;
        var tiles = feet / CFMelee.FeetPerTile;
        return offset.LengthSquared() <= tiles * tiles ? end : start + Vector2.Normalize(offset) * tiles;
    }
}
