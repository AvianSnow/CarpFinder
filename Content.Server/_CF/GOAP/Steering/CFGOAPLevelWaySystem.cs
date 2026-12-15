using System.Numerics;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Steering;

/// <summary>
/// Finds the ways off a creature's level: stairs up from it and down from it, and for a companion, which is smarter than
/// a monster, ladders and holes too. Stairs and ladders are kept on the level's map for a few seconds
/// (<see cref="CFGOAPLevelWaysCacheComponent"/>); holes depend on where the creature stands and are looked for each time.
/// </summary>
public sealed partial class CFGOAPLevelWaySystem : EntitySystem
{
    private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(5);

    /// <summary>How far round itself a companion looks for a hole to drop through, in tiles.</summary>
    private const int HoleReach = 12;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    /// <summary>Every way off the creature's level. Ladders and holes only when <paramref name="companionWays"/>.</summary>
    public void CollectWays(EntityUid creature, bool companionWays, List<CFGOAPLevelWay> ways)
    {
        if (Transform(creature).MapUid is not { } map || !HasComp<CFZMapComponent>(map))
            return;

        foreach (var way in Cached(map).Ways)
        {
            if (companionWays || way.Kind == CFGOAPLevelWayKind.Stair)
                ways.Add(way);
        }

        if (companionWays && SurvivesDrop(creature))
            AddHoles(creature, map, ways);
    }

    /// <summary>Whether a level is in the creature's network and there is a way off its own level toward it.</summary>
    public bool CanReach(EntityUid creature, MapId target)
    {
        var xform = Transform(creature);
        if (xform.MapID == target)
            return true;

        if (!TryGetOffset(xform.MapID, target, out var offset) || offset == 0)
            return false;

        var ways = new List<CFGOAPLevelWay>();
        CollectWays(creature, HasComp<Content.Shared.CF.Companions.CFCompanionComponent>(creature), ways);
        foreach (var way in ways)
        {
            if (Math.Sign(way.Offset) == Math.Sign(offset))
                return true;
        }

        return false;
    }

    /// <summary>How many levels up <paramref name="to"/> is from <paramref name="from"/>, when both are in one stack.</summary>
    public bool TryGetOffset(MapId from, MapId to, out int offset)
    {
        offset = 0;
        return _maps.TryGetMap(from, out var fromUid)
               && _maps.TryGetMap(to, out var toUid)
               && _zLevels.TryGetZLevelOffset((fromUid.Value, null), (toUid.Value, null), out offset);
    }

    private CFGOAPLevelWaysCacheComponent Cached(EntityUid map)
    {
        var cache = EnsureComp<CFGOAPLevelWaysCacheComponent>(map);
        var now = _timing.CurTime;
        if (now < cache.Until)
            return cache;

        cache.Until = now + CacheTime;
        cache.Ways.Clear();
        var mapId = Comp<MapComponent>(map).MapId;

        if (_zLevels.TryMapUp((map, null), out var above))
        {
            var aboveId = Comp<MapComponent>(above).MapId;
            AddStairs(map, mapId, aboveId, up: true, cache.Ways);
            AddLadders(map, mapId, aboveId, up: true, cache.Ways);
        }

        if (_zLevels.TryMapDown((map, null), out var below))
        {
            var belowId = Comp<MapComponent>(below).MapId;
            AddStairs(below, mapId, belowId, up: false, cache.Ways);
            AddLadders(below, mapId, belowId, up: false, cache.Ways);
        }

        return cache;
    }

    /// <summary>
    /// The straight stairs standing on <paramref name="stairMap"/>, as ways up from it or as ways down onto it from the
    /// level above. A stair whose ends have no floor, or whose tile above is not open, leads nowhere.
    /// </summary>
    private void AddStairs(EntityUid stairMap, MapId from, MapId to, bool up, List<CFGOAPLevelWay> ways)
    {
        var lowMap = up ? from : to;
        var highMap = up ? to : from;
        var query = AllEntityQuery<CFZLevelHighGroundComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ground, out var xform))
        {
            if (xform.MapUid != stairMap || !xform.Anchored || ground.Corner)
                continue;

            if (CFGOAPLevelWays.StairLowSide(_transform.GetWorldRotation(uid).GetCardinalDir(), ground.HeightCurve) is not { } lowSide)
                continue;

            var center = _transform.GetWorldPosition(uid);
            var (low, high) = CFGOAPLevelWays.StairEnds(center, lowSide);
            if (!IsFloor(lowMap, low) || !IsFloor(highMap, high) || IsFloor(highMap, center))
                continue;

            ways.Add(up
                ? new CFGOAPLevelWay(CFGOAPLevelWayKind.Stair, uid, from, to, 1, low, high)
                : new CFGOAPLevelWay(CFGOAPLevelWayKind.Stair, uid, from, to, -1, high, low));
        }
    }

    /// <summary>
    /// The wall ladders on <paramref name="ladderMap"/>. Up: from the ladder's tile, climbing into the wall, out onto the
    /// floor above the wall. Down: from the floor above the wall, into the opening above the ladder and down it.
    /// </summary>
    private void AddLadders(EntityUid ladderMap, MapId from, MapId to, bool up, List<CFGOAPLevelWay> ways)
    {
        var lowMap = up ? from : to;
        var highMap = up ? to : from;
        var query = AllEntityQuery<CFLadderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != ladderMap || !xform.Anchored)
                continue;

            var foot = _transform.GetWorldPosition(uid);
            var intoWall = -_transform.GetWorldRotation(uid).ToWorldVec();
            var top = foot + intoWall;
            if (!IsFloor(lowMap, foot) || !IsFloor(highMap, top) || IsFloor(highMap, foot))
                continue;

            ways.Add(up
                ? new CFGOAPLevelWay(CFGOAPLevelWayKind.Ladder, uid, from, to, 1, foot, top)
                : new CFGOAPLevelWay(CFGOAPLevelWayKind.Ladder, uid, from, to, -1, top, foot));
        }
    }

    /// <summary>
    /// Openings near the creature with floor right under them on the level below, each entered from a floor tile beside
    /// it. A companion drops through one on purpose and takes the fall.
    /// </summary>
    private void AddHoles(EntityUid creature, EntityUid map, List<CFGOAPLevelWay> ways)
    {
        if (!_zLevels.TryMapDown((map, null), out var below)
            || Transform(creature).GridUid is not { } gridUid
            || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var from = Comp<MapComponent>(map).MapId;
        var to = Comp<MapComponent>(below).MapId;
        var center = _maps.WorldToTile(gridUid, grid, _transform.GetWorldPosition(creature));
        for (var dx = -HoleReach; dx <= HoleReach; dx++)
        {
            for (var dy = -HoleReach; dy <= HoleReach; dy++)
            {
                var tile = center + new Vector2i(dx, dy);
                if (HasFloor(gridUid, grid, tile))
                    continue;

                var hole = _maps.GridTileToWorldPos(gridUid, grid, tile);
                if (!IsFloor(to, hole) || StairUnder(to, hole) || SomeoneAt(to, hole))
                    continue;

                foreach (var dir in Cardinals)
                {
                    var beside = tile + dir;
                    if (!Open(gridUid, grid, beside))
                        continue;

                    ways.Add(new CFGOAPLevelWay(CFGOAPLevelWayKind.Hole, gridUid, from, to, -1,
                        _maps.GridTileToWorldPos(gridUid, grid, beside), hole));
                    break;
                }
            }
        }
    }

    /// <summary>A drop of one level would not leave it at 0 Hit Points, as it would a familiar.</summary>
    private bool SurvivesDrop(EntityUid creature)
    {
        return !TryComp(creature, out CFCombatantComponent? combatant)
               || combatant.CurrentHp > CFFallRules.Damage(CFFallRules.LevelFeet);
    }

    /// <summary>A floor tile a creature can stand on: no wall or other hard thing stands on it.</summary>
    private bool Open(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return HasFloor(gridUid, grid, tile) && !_turf.IsTileBlocked(gridUid, tile, CollisionGroup.Impassable, grid);
    }

    private static readonly Vector2i[] Cardinals = { new(0, 1), new(0, -1), new(1, 0), new(-1, 0) };

    private bool HasFloor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return _maps.TryGetTileRef(gridUid, grid, tile, out var tileRef) && !tileRef.Tile.IsEmpty;
    }

    /// <summary>The opening over a stair is the stair's way down, and it is railed round: not a hole to drop through.</summary>
    private bool StairUnder(MapId map, Vector2 world)
    {
        foreach (var uid in _lookup.GetEntitiesInRange<CFZLevelHighGroundComponent>(new MapCoordinates(world, map), 0.4f, LookupFlags.Static))
        {
            if (Transform(uid).Anchored)
                return true;
        }

        return false;
    }

    /// <summary>Someone stands where it would land, likely the master it follows: it does not drop onto them.</summary>
    private bool SomeoneAt(MapId map, Vector2 world)
    {
        return _lookup.GetEntitiesInRange<MobStateComponent>(new MapCoordinates(world, map), 0.6f).Count > 0;
    }

    /// <summary>Whether a grid on that map has floor at the point.</summary>
    private bool IsFloor(MapId map, Vector2 world)
    {
        if (!_maps.TryGetMap(map, out var mapUid)
            || !_maps.TryFindGridAt(mapUid.Value, world, out var gridUid, out var grid))
            return false;

        return HasFloor(gridUid, grid, _maps.WorldToTile(gridUid, grid, world));
    }
}

/// <summary>The stairs and ladders off a level, found a few seconds ago. Server-only scratch on the level's map.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class CFGOAPLevelWaysCacheComponent : Component
{
    [ViewVariables]
    public List<CFGOAPLevelWay> Ways = new();

    [ViewVariables]
    public TimeSpan Until;
}
