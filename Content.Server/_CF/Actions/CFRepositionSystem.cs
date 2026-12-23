using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Actions;

/// <summary>Apply the Athletics limit to each move-pulled request, including retargeting an ongoing move.</summary>
public sealed partial class CFRepositionSystem : EntitySystem
{
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFSizeSystem _sizes = default!;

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

    /// <summary>A partner moving the same vector vacates its old space along with the mover.</summary>
    public bool ClearTravel(EntityUid target, MapCoordinates start, MapCoordinates end, EntityUid? partner = null)
    {
        var distance = Vector2.Distance(start.Position, end.Position);
        if (distance < 0.05f || Transform(target).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map)
            || !_interaction.InRangeUnobstructed(target, end, distance + 0.1f))
            return false;

        var edge = EntityManager.System<CFChasmEdgeSystem>();
        var steps = (int) MathF.Ceiling(distance * 5);
        for (var i = 1; i <= steps; i++)
        {
            var point = Vector2.Lerp(start.Position, end.Position, i / (float) steps);
            var tile = _maps.WorldToTile(grid, map, point);
            if (!_maps.TryGetTileRef(grid, map, tile, out var floor) || floor.Tile.IsEmpty
                || !edge.Solid(grid, map, tile) || _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, map))
                return false;

            foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(new MapCoordinates(point, end.MapId), 3f))
            {
                if (other != target && other != partner && Vector2.Distance(_transform.GetWorldPosition(other), point)
                    < _sizes.SpaceRadius(other) + _sizes.SpaceRadius(target))
                    return false;
            }
        }

        return true;
    }
}
