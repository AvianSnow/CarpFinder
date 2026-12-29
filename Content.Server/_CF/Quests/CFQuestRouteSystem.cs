using Content.Shared.CF.GOAP;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Profiling;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Quests;

/// <summary>One tile of a walk: which level's map, and the tile of that map in world terms.</summary>
public readonly record struct CFRouteStep(EntityUid Map, Vector2i Tile);

/// <summary>
/// The walk quest hints follow: the shortest over floor, through doors, round walls and dangerous floor, and up and
/// down stairs and ladders. It chains a mystery's clues from the entrance of a site, and lays the footprints Seek finds.
/// </summary>
public sealed partial class CFQuestRouteSystem : EntitySystem
{
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ProfManager _prof = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private EntityQuery<MapGridComponent> _grids = default!;

    /// <summary>How many tiles one search looks at before giving up.</summary>
    private const int MaxNodes = 40000;

    private static readonly ProtoId<TagPrototype> CatwalkTag = "Catwalk";

    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>Compass points, anticlockwise from east.</summary>
    private static readonly string[] Points = { "e", "ne", "n", "nw", "w", "sw", "s", "se" };

    /// <summary>
    /// The shortest walk from <paramref name="from"/> to whichever of <paramref name="goals"/> is nearest on foot, of
    /// at most <paramref name="maxSteps"/> steps. A goal is reached on its own tile or beside it, since a crate is
    /// solid. <paramref name="goal"/> is its place in the list, or -1 with a null result. Both the way and its end
    /// keep to tiles <paramref name="allowed"/> says yes to (grid and tile), where it is given.
    /// </summary>
    public List<CFRouteStep>? Find(EntityCoordinates from, IReadOnlyList<EntityCoordinates> goals, int maxSteps,
        out int goal, Func<EntityUid, Vector2i, bool>? allowed = null)
    {
        goal = -1;
        if (goals.Count == 0 || Step(from) is not { } start)
            return null;

        using var zone = _prof.Group("CF.QuestRoute");
        var ends = new Dictionary<CFRouteStep, int>();
        var bases = new List<Vector2i>(goals.Count);
        for (var i = 0; i < goals.Count; i++)
        {
            if (Step(goals[i]) is not { } end)
                continue;

            bases.Add(end.Tile);
            ends.TryAdd(end, i);
            foreach (var side in Sides)
            {
                ends.TryAdd(end with { Tile = end.Tile + side }, i);
            }
        }

        if (bases.Count == 0)
            return null;

        // Aimed at the goals (A*): a step, a stair's too, moves at most one tile, so no walk is shorter than the
        // tiles between here and beside a goal. Open ground far from any goal is then never looked at.
        int Least(Vector2i tile)
        {
            var least = int.MaxValue;
            foreach (var end in bases)
            {
                least = Math.Min(least, Math.Abs(end.X - tile.X) + Math.Abs(end.Y - tile.Y));
            }

            return Math.Max(least - 1, 0);
        }

        var tiles = new Dictionary<CFRouteStep, TileInfo>();
        var came = new Dictionary<CFRouteStep, (CFRouteStep From, int Steps)> { [start] = (start, 0) };
        var open = new PriorityQueue<(CFRouteStep At, int Steps), (int Total, int Left)>();
        open.Enqueue((start, 0), (Least(start.Tile), Least(start.Tile)));
        var links = new List<CFRouteStep>();
        while (open.TryDequeue(out var entry, out _))
        {
            var (at, steps) = entry;
            // A shorter way here was found after this one was queued.
            if (steps > came[at].Steps)
                continue;

            // A tile beside a goal only counts when it can be stood on; the start always can.
            if (ends.TryGetValue(at, out var found))
            {
                goal = found;
                var route = new List<CFRouteStep> { at };
                while (at != start)
                {
                    at = came[at].From;
                    route.Add(at);
                }

                route.Reverse();
                return route;
            }

            links.Clear();
            Links(at, links, allowed, tiles);
            foreach (var next in links)
            {
                var far = steps + 1;
                var left = Least(next.Tile);
                if (far + left > maxSteps || came.TryGetValue(next, out var old) && old.Steps <= far ||
                    came.Count >= MaxNodes)
                {
                    continue;
                }

                came[next] = (at, far);
                open.Enqueue((next, far), (far + left, left));
            }
        }

        return null;
    }

    /// <summary>The phrase for where <paramref name="to"/> lies from <paramref name="from"/>, as a paper says it.</summary>
    public string Where(CFRouteStep from, CFRouteStep to)
    {
        var levels = TryComp(from.Map, out CFZMapComponent? here) && TryComp(to.Map, out CFZMapComponent? there)
            ? there.Depth - here.Depth
            : 0;
        var (key, dir) = WhereKey(to.Tile - from.Tile, levels);
        return dir == null
            ? Loc.GetString(key)
            : Loc.GetString(key, ("dir", Loc.GetString($"cf-quest-dir-{dir}")));
    }

    /// <summary>
    /// The locale key and compass point (north is +Y) for something <paramref name="delta"/> tiles and
    /// <paramref name="levels"/> levels away.
    /// </summary>
    public static (string Key, string? Dir) WhereKey(Vector2i delta, int levels)
    {
        var far = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
        var close = far <= 2f;
        string? dir = close ? null : Points[((int) MathF.Round(MathF.Atan2(delta.Y, delta.X) / (MathF.PI / 4)) + 8) % 8];
        if (levels != 0)
        {
            var way = levels < 0 ? "below" : "above";
            return (close ? $"cf-quest-where-{way}" : $"cf-quest-where-{way}-dir", dir);
        }

        var key = close ? "near" : far <= 12f ? "short" : far <= 30f ? "middle" : "far";
        return ($"cf-quest-where-{key}", dir);
    }

    /// <summary>Whether two maps are one, or levels of one stack.</summary>
    public bool SameStack(EntityUid map, EntityUid other)
    {
        if (map == other)
            return true;

        for (var at = map; _levels.TryMapUp(at, out var above); at = above.Owner)
        {
            if (above.Owner == other)
                return true;
        }

        for (var at = map; _levels.TryMapDown(at, out var below); at = below.Owner)
        {
            if (below.Owner == other)
                return true;
        }

        return false;
    }

    /// <summary>The middle of a step's tile, on the grid under it.</summary>
    public EntityCoordinates ToCoordinates(CFRouteStep step)
    {
        var position = new MapCoordinates(step.Tile.X + 0.5f, step.Tile.Y + 0.5f, Comp<MapComponent>(step.Map).MapId);
        return TryGrid(step, out var grid, out _)
            ? _transform.ToCoordinates(grid.Owner, position)
            : _transform.ToCoordinates(position);
    }

    /// <summary>Which step of a walk a place is.</summary>
    public CFRouteStep? Step(EntityCoordinates coordinates)
    {
        if (!coordinates.IsValid(EntityManager))
            return null;

        var position = _transform.ToMapCoordinates(coordinates);
        if (!_maps.TryGetMap(position.MapId, out var map))
            return null;

        return new CFRouteStep(map.Value,
            new Vector2i((int) MathF.Floor(position.Position.X), (int) MathF.Floor(position.Position.Y)));
    }

    /// <summary>
    /// Floor a creature can cross: not empty, with nothing dangerous on it, and nothing impassable but a door or
    /// stairs.
    /// </summary>
    public bool Walkable(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return Read(gridUid, grid, tile).Walkable;
    }

    /// <summary>What a search needs of one tile, read in one pass over what stands on it.</summary>
    /// <param name="Back">Which side is a straight stair's top edge, or null where there is none.</param>
    private readonly record struct TileInfo(bool Walkable, Vector2i? Back, bool WayUp);

    private TileInfo Read(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var walkable = !_maps.GetTileRef(gridUid, grid, tile).Tile.IsEmpty;
        Vector2i? back = null;
        var wayUp = false;
        var danger = false;
        var catwalk = false;
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            // A chasm or lava is not solid, but no trail leads over one, unless a bridge lies across it. A passing
            // danger, such as a live puddle, may be crossed.
            if (TryComp(uid, out CFDangerousTileComponent? hazard) && !hazard.Temporary)
                danger = true;

            if (_tags.HasTag(uid.Value, CatwalkTag))
                catwalk = true;

            var high = TryComp(uid, out CFZLevelHighGroundComponent? stair);
            if (high || HasComp<CFLadderComponent>(uid))
            {
                wayUp = true;
                // Unturned, a stair climbs north. A corner's thin post stops nobody.
                if (high && !stair!.Corner && IsStair(uid.Value))
                {
                    var climb = _transform.GetWorldRotation(uid.Value).RotateVec(System.Numerics.Vector2.UnitY);
                    back ??= new Vector2i((int) MathF.Round(climb.X), (int) MathF.Round(climb.Y));
                }

                continue;
            }

            if (!HasComp<DoorComponent>(uid) && TryComp(uid, out PhysicsComponent? body) && body.CanCollide &&
                body.Hard && (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
            {
                walkable = false;
            }
        }

        return new TileInfo(walkable && (!danger || catwalk), back, wayUp);
    }

    /// <summary>The grid under a step (a level above the ground is many small ones) and its tile there.</summary>
    private bool TryGrid(CFRouteStep step, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        var centre = new System.Numerics.Vector2(step.Tile.X + 0.5f, step.Tile.Y + 0.5f);
        var mapId = Comp<MapComponent>(step.Map).MapId;
        if (!_maps.TryFindGridAt(mapId, centre, out var uid, out var found) || !_grids.HasComponent(uid))
            return false;

        grid = (uid, found);
        tile = _maps.WorldToTile(uid, found, centre);
        return true;
    }

    /// <summary>A step's tile, read once a search. Walkable there also means allowed.</summary>
    private TileInfo Info(CFRouteStep step, Func<EntityUid, Vector2i, bool>? allowed,
        Dictionary<CFRouteStep, TileInfo> tiles)
    {
        if (tiles.TryGetValue(step, out var info))
            return info;

        if (TryGrid(step, out var grid, out var tile))
        {
            info = Read(grid.Owner, grid.Comp, tile);
            if (info.Walkable && allowed != null && !allowed(grid.Owner, tile))
                info = info with { Walkable = false };
        }

        tiles[step] = info;
        return info;
    }

    private bool IsStair(EntityUid uid)
    {
        return TryComp(uid, out PhysicsComponent? body) && body.Hard && body.CanCollide;
    }

    /// <summary>
    /// Where one step leads: its four neighbours, and from stairs or a ladder the tiles round it on the level above,
    /// with the same way back down.
    /// </summary>
    private void Links(CFRouteStep at, List<CFRouteStep> into, Func<EntityUid, Vector2i, bool>? allowed,
        Dictionary<CFRouteStep, TileInfo> tiles)
    {
        var here = Info(at, allowed, tiles);
        foreach (var side in Sides)
        {
            var next = at with { Tile = at.Tile + side };
            var there = Info(next, allowed, tiles);
            // A stair's top edge is a thin wall on its own level, from either side.
            if (there.Walkable && here.Back != side && there.Back != -side)
                into.Add(next);
        }

        if (here.WayUp && _levels.TryMapUp(at.Map, out var above))
            Around(above.Owner, at.Tile, into, allowed, tiles, false);

        if (_levels.TryMapDown(at.Map, out var below))
            Around(below.Owner, at.Tile, into, allowed, tiles, true);
    }

    /// <summary>
    /// The tiles at and round <paramref name="tile"/> on another level: all that can be stood on, or going down only
    /// those with a way up.
    /// </summary>
    private void Around(EntityUid map, Vector2i tile, List<CFRouteStep> into, Func<EntityUid, Vector2i, bool>? allowed,
        Dictionary<CFRouteStep, TileInfo> tiles, bool waysOnly)
    {
        for (var i = -1; i < Sides.Length; i++)
        {
            var next = new CFRouteStep(map, i < 0 ? tile : tile + Sides[i]);
            var info = Info(next, allowed, tiles);
            if (info.Walkable && (!waysOnly || info.WayUp))
                into.Add(next);
        }
    }
}
