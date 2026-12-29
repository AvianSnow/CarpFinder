using System.Numerics;
using Content.Shared.CF.Cover;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.CF.Algorithms;

/// <summary>
/// What stands between two spots, for cover and line of effect. Three lines run to the far spot's centre and sides: one
/// or two of them stopped is standard cover, all three greater, and a table on any of them standard.
/// <para>
/// The engine's rays have no end. Each goes through every body in its direction, to the far side of the grid, and what
/// lies past the target is thrown away afterwards. This reads the physics trees once for all three lines, a few tiles at
/// a time from the near end, and stops as soon as the answer cannot change. It makes no garbage.
/// </para>
/// </summary>
public sealed partial class CFSightLineSystem : EntitySystem
{
    /// <summary>How far to each side of the far spot the outer lines end. Mobs have a 0.35 radius.</summary>
    private const float Spread = 0.3f;

    /// <summary>How much of the way is searched at once. A long diagonal in one box would take in a whole room.</summary>
    private const float StepTiles = 4f;

    /// <summary>What stops a line. Mobs are on none of these.</summary>
    private const int WallMask = (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable | CollisionGroup.MidImpassable);

    /// <summary>What a creature's body is on.</summary>
    private const int BodyMask = (int) CollisionGroup.BulletImpassable;

    private const int AllLines = 0b111;
    private const int CentreLine = 0b001;

    [Dependency] private CFSpatialQuerySystem _space = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<BroadphaseComponent> _broadphases = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobs = default!;

    private List<Entity<MapGridComponent>> _grids = new();
    private readonly Search _search = new();

    public override void Initialize()
    {
        base.Initialize();
        _search.Space = _space;
        _search.Mobs = _mobs;
    }

    /// <summary>
    /// The cover walls and tables give a body at <paramref name="to"/> from <paramref name="from"/>: none, standard or
    /// greater. Lesser cover is for the caller, who knows which creatures count.
    /// </summary>
    /// <param name="self">Left out of the lines, as is <paramref name="other"/>.</param>
    /// <param name="between">
    /// Filled with the creatures whose bodies the centre line goes through, each once, when nothing else gives cover.
    /// </param>
    public CFCover Cover(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null, List<EntityUid>? between = null)
    {
        between?.Clear();
        if (from.MapId != to.MapId)
            return CFCover.Greater;

        Run(from, to.Position, self, other, AllLines, between);
        if (_search.Blocked == AllLines)
            return CFCover.Greater;

        return _search.Blocked != 0 || _search.Partial ? CFCover.Standard : CFCover.None;
    }

    /// <summary>At least one of the three lines is clear of walls, so an area starting there reaches the spot.</summary>
    public bool HasLineOfEffect(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null)
    {
        if (from.MapId != to.MapId)
            return false;

        Run(from, to.Position, self, other, AllLines, null);
        return _search.Blocked != AllLines;
    }

    /// <summary>The line between the two centres is clear of walls. Tables do not stop a shot.</summary>
    public bool ClearLine(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null)
    {
        if (from.MapId != to.MapId)
            return false;

        Run(from, to.Position, self, other, CentreLine, null);
        return _search.Blocked == 0;
    }

    private void Run(MapCoordinates from, Vector2 to, EntityUid self, EntityUid? other, int lines, List<EntityUid>? between)
    {
        var search = _search;
        search.Begin(self, other, lines, between);
        var way = to - from.Position;
        var length = way.Length();
        if (length <= 0f || !_maps.TryGetMap(from.MapId, out var map))
            return;

        var side = new Vector2(-way.Y, way.X) / length * Spread;
        var margin = new Vector2(Spread, Spread);
        var whole = new Box2(Vector2.Min(from.Position, to) - margin, Vector2.Max(from.Position, to) + margin);
        _grids.Clear();
        _maps.FindGridsIntersecting(from.MapId, whole, ref _grids, approx: true, includeMap: false);

        SearchTree(map.Value);
        foreach (var grid in _grids)
        {
            if (search.Done)
                return;

            SearchTree(grid);
        }

        return;

        void SearchTree(EntityUid holder)
        {
            if (!_broadphases.TryGetComponent(holder, out var broadphase))
                return;

            var matrix = _transform.GetInvWorldMatrix(holder);
            var start = Vector2.Transform(from.Position, matrix);
            var end = Vector2.Transform(to, matrix);
            var across = Vector2.TransformNormal(side, matrix);
            search.Aim(start, end, across);

            var steps = Math.Max(1, (int) MathF.Ceiling(length / StepTiles));
            for (var step = 0; step < steps && !search.Done; step++)
            {
                // The three lines fan out from one point, so the box is as wide as the fan is at its far end.
                var near = Vector2.Lerp(start, end, step / (float) steps);
                var far = Vector2.Lerp(start, end, (step + 1) / (float) steps);
                var fan = Vector2.Abs(across) * ((step + 1) / (float) steps);
                var box = new Box2(Vector2.Min(near, far) - fan, Vector2.Max(near, far) + fan);
                broadphase.StaticTree.QueryAabb(ref search, Visit, box, true);
                if (!search.Done)
                    broadphase.DynamicTree.QueryAabb(ref search, Visit, box, true);
            }
        }
    }

    private static readonly DynamicTree<FixtureProxy>.QueryCallbackDelegate<Search> Visit =
        static (ref Search search, in FixtureProxy proxy) => search.Look(proxy);

    /// <summary>One question being answered. Kept and used again, as it is passed to the trees by reference.</summary>
    private sealed class Search
    {
        public CFSpatialQuerySystem Space = default!;
        public EntityQuery<MobStateComponent> Mobs;

        /// <summary>A bit for each line a wall stops.</summary>
        public int Blocked;

        /// <summary>A table is on one of the lines.</summary>
        public bool Partial;

        private EntityUid _self;
        private EntityUid? _other;
        private int _lines;
        private List<EntityUid>? _between;
        private Ray _centre, _left, _right;
        private float _centreLength, _sideLength;

        public bool Done => Blocked == _lines;

        public void Begin(EntityUid self, EntityUid? other, int lines, List<EntityUid>? between)
        {
            _self = self;
            _other = other;
            _lines = lines;
            _between = between;
            Blocked = 0;
            Partial = false;
        }

        public void Aim(Vector2 start, Vector2 end, Vector2 across)
        {
            var way = end - start;
            _centreLength = way.Length();
            _centre = new Ray(start, way / _centreLength);
            _sideLength = (way + across).Length();
            _left = new Ray(start, (way + across) / _sideLength);
            _right = new Ray(start, (way - across) / _sideLength);
        }

        /// <summary>False ends the walk through this tree.</summary>
        public bool Look(in FixtureProxy proxy)
        {
            var fixture = proxy.Fixture;
            var wall = (fixture.CollisionLayer & WallMask) != 0;
            var body = _between != null && (fixture.CollisionLayer & BodyMask) != 0;
            if (!wall && !body || !fixture.Hard || proxy.Entity == _self || proxy.Entity == _other)
                return true;

            if (wall)
            {
                var hit = 0;
                if (Crosses(_centre, _centreLength, proxy.AABB))
                    hit |= CentreLine;
                if (_lines == AllLines)
                {
                    if (Crosses(_left, _sideLength, proxy.AABB))
                        hit |= 0b010;
                    if (Crosses(_right, _sideLength, proxy.AABB))
                        hit |= 0b100;
                }

                if ((hit & ~Blocked) != 0)
                {
                    if (Space.IsTable(proxy.Entity))
                        Partial = true;
                    else
                        Blocked |= hit;
                }
            }

            if (body && Mobs.HasComponent(proxy.Entity) && Crosses(_centre, _centreLength, proxy.AABB)
                && !_between!.Contains(proxy.Entity))
                _between.Add(proxy.Entity);

            return !Done;
        }

        private static bool Crosses(Ray line, float length, Box2 box)
        {
            return line.Intersects(box, out var distance, out _) && distance <= length;
        }
    }
}
