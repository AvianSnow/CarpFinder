using System.Numerics;
using Content.Server.CF.GOAP.Encounters;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Steering;

/// <summary>Getting somewhere, and getting away, on flow fields.</summary>
public sealed partial class CFGOAPSteeringSystem
{
    [Dependency] private CFCreatureFlightSystem _flight = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;

    private static readonly ProtoId<CFGOAPProfilePrototype> DefaultProfile = "Default";

    private static readonly TimeSpan NavigateInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Half the width of a creature's body, in tiles.</summary>
    private const float BodyHalfWidth = 0.35f;

    /// <summary>How far apart the floor is checked along a straight line, in tiles. Under a tile, so none is skipped.</summary>
    private const float FloorStep = 0.45f;

    /// <summary>
    /// How far from a creature's centre it stops to fight, in tiles. Two bodies touch at 0.7, and a Strike reaches
    /// 1.25, so this leaves a little room either way.
    /// </summary>
    public const float MeleeStandoff = 0.85f;

    /// <summary>How far past the standoff they get before it follows. It sets off while they are still in reach.</summary>
    private const float MeleeResume = 0.25f;

    private static readonly TimeSpan FieldBuildInterval = TimeSpan.FromSeconds(1);

    /// <summary>How many tiles a field spreads from its goal, which caps what a build can cost.</summary>
    private const int FieldReach = 20;

    /// <summary>How many tiles a flee field spreads from the threat. It only has to outlast the next rebuild.</summary>
    private const int FleeReach = 16;

    /// <summary>A moving goal is only worth new arrows once it has gone this many tiles.</summary>
    private const float FieldGoalSlack = 1.5f;

    /// <summary>A follower going somewhere further from the field's goal than this does not use it.</summary>
    private const float FieldShareRange = 6f;

    /// <summary>
    /// How many checks in a row, half a second apart, the straight line has to be clear before a creature on arrows
    /// leaves them for it. A line that clears for one check at a corner and closes at the next would otherwise have it
    /// change its mind every half second.
    /// </summary>
    private const int StraightAfterClearChecks = 2;

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFGOAPEncounterSystem _encounters = default!;

    /// <summary>
    /// Heads straight there while a ray says the way is clear, which costs almost nothing. When something is in the
    /// way it follows the arrows instead. Only the navigator builds them. Arrows can lead through a door or window,
    /// which it then opens or breaks.
    /// </summary>
    public void Navigate(EntityUid uid, Vector2 goal, EntityUid? target, bool alone = false)
    {
        if (!TryComp(uid, out CFGOAPSteeringComponent? steering))
            return;

        var ent = new Entity<CFGOAPSteeringComponent>(uid, steering);
        CheckFlight(ent);
        var now = _timing.CurTime;
        if (now < steering.NextNavigate)
            return;

        steering.NextNavigate = now + NavigateInterval;
        if (steering.Obstacle != null && WorkOnObstacle(ent, goal))
            return;

        var rerouted = steering.Rerouted;
        steering.Rerouted = false;
        if (PreferDirectPath(uid, goal))
        {
            if (!steering.UsingField && !rerouted && !HeadingElsewhere(steering, goal, target))
                return;

            // On arrows it waits for the line to stay clear, so it does not flicker between the two at a corner.
            if (steering.UsingField && !rerouted && ++steering.ClearChecks < StraightAfterClearChecks)
                return;

            steering.ClearChecks = 0;
            HeadStraightThere(uid, goal, target);
            return;
        }

        steering.ClearChecks = 0;
        if (!TryGetField(ent, goal, alone, out var field))
        {
            if (rerouted)
                HeadStraightThere(uid, goal, target);

            return;
        }

        if (!steering.UsingField || rerouted || steering.Field != field)
        {
            steering.UsingField = true;
            var flow = new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.FlowField };
            Steer(uid, WithHabits(ProfileOf(uid), flow), target, goal, CFGOAPFeltMobs.Chase, field);
        }

        LookForObstacle(ent, field);
    }

    /// <summary>
    /// Keeps running from <paramref name="threat"/>. Call it every tick. Returns false when there is no better place
    /// than where it stands.
    /// </summary>
    public bool Flee(EntityUid uid, Vector2 threat)
    {
        if (!TryComp(uid, out CFGOAPSteeringComponent? steering))
            return true;

        var ent = new Entity<CFGOAPSteeringComponent>(uid, steering);
        CheckFlight(ent);
        var field = FleeField(ent, out var navigator);
        var now = _timing.CurTime;
        if (now >= steering.NextNavigate)
        {
            steering.NextNavigate = now + NavigateInterval;
            if (steering.Obstacle == null || !WorkOnObstacle(ent, null))
                SteerAway(ent, field, navigator, threat);
        }

        return !field.Away || !TryGetArrow(uid, field, out var arrow) || arrow != Vector2.Zero;
    }

    /// <summary>
    /// A routed group runs on one field, built once. Anyone else runs on its own, because its pack may still be
    /// chasing on theirs.
    /// </summary>
    private CFGOAPFlowField FleeField(Entity<CFGOAPSteeringComponent> ent, out bool navigator)
    {
        if (!ent.Comp.Flying && _encounters.TryGetGroup(ent, out var group) && group.Routed)
        {
            navigator = GroundNavigator(ent, group.Members);
            return group.Field;
        }

        navigator = true;
        return ent.Comp.OwnField;
    }

    private void SteerAway(Entity<CFGOAPSteeringComponent> ent, CFGOAPFlowField field, bool navigator, Vector2 threat)
    {
        var moved = (field.Goal - threat).Length();
        var stale = field.Rebuild || !field.Away || field.Arrows.Count == 0 || moved >= FieldGoalSlack && _timing.CurTime >= field.NextBuild;
        if (navigator && stale)
            BuildFleeField(ent, field, threat);

        var rerouted = ent.Comp.Rerouted;
        ent.Comp.Rerouted = false;

        // A follower can get here before its navigator has built anything, and off a grid nothing gets built.
        if (!field.Away || field.Arrows.Count == 0)
        {
            if (ent.Comp.UsingField || rerouted || ent.Comp.Behaviors.Count == 0)
            {
                ent.Comp.UsingField = false;
                var evade = new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.Evade };
                Steer(ent, WithHabits(ProfileOf(ent), evade), point: threat, felt: CFGOAPFeltMobs.Avoid);
            }

            ent.Comp.Point = threat;
            return;
        }

        if (!ent.Comp.UsingField || rerouted)
        {
            ent.Comp.UsingField = true;
            var flow = new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.FlowField };
            Steer(ent, WithHabits(ProfileOf(ent), flow), point: threat, felt: CFGOAPFeltMobs.Avoid, field: field);
        }

        ent.Comp.Point = threat;
        LookForObstacle(ent, field);
    }

    /// <summary>
    /// With a clear line it keeps the steering it has, so this catches a walk to a place that was never started, or
    /// that is still aimed at the last stop of a route. A chase needs no check: its steering follows the target.
    /// </summary>
    private static bool HeadingElsewhere(CFGOAPSteeringComponent steering, Vector2 goal, EntityUid? target)
    {
        return target == null && (steering.Point is not { } point || (point - goal).Length() >= FieldGoalSlack);
    }

    private void HeadStraightThere(EntityUid uid, Vector2 goal, EntityUid? target)
    {
        if (TryComp(uid, out CFGOAPSteeringComponent? steering))
            steering.UsingField = false;

        if (target is { } creature)
            Chase(uid, creature);
        else
            MoveTo(uid, goal);
    }

    /// <summary>
    /// Steers straight at a point and lets the feelers turn it aside, with no pathfinding at all. It slows down as it
    /// gets there and stops on the spot. An enemy a ray touches on the way pulls it in.
    /// </summary>
    public void MoveTo(EntityUid uid, Vector2 point, CFGOAPFeltMobs felt = CFGOAPFeltMobs.Chase)
    {
        var profile = ProfileOf(uid);

        // Already walking to a spot this way, it only moves the spot. Starting over would drop what the feelers know
        // and set a creature that had stopped walking again, which shows as a stutter each time a step aims anew.
        if (TryComp(uid, out CFGOAPSteeringComponent? steering)
            && steering is { Target: null, Point: { } old, UsingField: false, Through: null }
            && steering.FeltMobs == felt
            && steering.Behaviors.Count > 0
            && steering.Behaviors[0] is { Kind: CFGOAPSteeringKind.Arrive, Standoff: 0f } current
            && MathF.Abs(current.Radius - profile.ArriveRadius) < 0.001f
            && (old - point).Length() < FieldGoalSlack
            && steering.Moving)
        {
            steering.Point = point;
            return;
        }

        var arrive = new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.Arrive, Radius = profile.ArriveRadius };
        Steer(uid, WithHabits(profile, arrive), point: point, felt: felt);
    }

    /// <summary>
    /// The same for a creature, aiming for where it is heading. It slows down as it closes and stops just out of
    /// their body, inside reach, so it does not run past them.
    /// </summary>
    public void Chase(EntityUid uid, EntityUid target)
    {
        Steer(uid, WithHabits(ProfileOf(uid), CloseIn(uid)), target, felt: CFGOAPFeltMobs.Chase);
    }

    /// <summary>
    /// Stays in reach of a creature while fighting it: it stands while they stand, and walks with them when they move,
    /// so it can keep swinging. Other enemies do not pull it away.
    /// </summary>
    public void Engage(EntityUid uid, EntityUid target)
    {
        Steer(uid, new List<CFGOAPSteeringBehavior> { CloseIn(uid) }, target);
    }

    private CFGOAPSteeringBehavior CloseIn(EntityUid uid)
    {
        return new CFGOAPSteeringBehavior
        {
            Kind = CFGOAPSteeringKind.Arrive,
            Radius = ProfileOf(uid).ArriveRadius,
            Standoff = MeleeStandoff,
            Resume = MeleeResume,
        };
    }

    /// <summary>The behaviours it was asked for, plus the habits its personality adds to all its movement.</summary>
    public List<CFGOAPSteeringBehavior> WithHabits(CFGOAPProfilePrototype profile, params CFGOAPSteeringBehavior[] behaviors)
    {
        var list = new List<CFGOAPSteeringBehavior>(behaviors);
        if (profile.WallFollow > 0f)
            list.Add(new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.WallFollow, Weight = profile.WallFollow });

        if (profile.Separation > 0f)
            list.Add(new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.Separation, Weight = profile.Separation });

        return list;
    }

    private CFGOAPProfilePrototype ProfileOf(EntityUid uid)
    {
        return _prototypes.Index(CompOrNull<CFGOAPComponent>(uid)?.Profile ?? DefaultProfile);
    }

    /// <summary>A ray to the goal. Reaching a creature means nothing stood in the way.</summary>
    public bool IsLineClear(EntityUid uid, Vector2 goal)
    {
        var from = _transform.GetWorldPosition(uid);
        var line = goal - from;
        var length = line.Length();
        if (length <= 0f || !TryFeel(uid, from, line / length, length, out var hit))
            return true;

        return HasComp<MobStateComponent>(hit.Entity);
    }

    /// <summary>
    /// Whether its body fits along that line. A thin ray goes through a gap whose corner the body catches on, and a
    /// creature sent straight at it never gets through, so a ray runs down each side as well.
    /// </summary>
    public bool CanWalkStraight(EntityUid uid, Vector2 goal)
    {
        if (!IsLineClear(uid, goal))
            return false;

        var from = _transform.GetWorldPosition(uid);
        var line = goal - from;
        var length = line.Length();
        if (length <= 0f)
            return true;

        var direction = line / length;
        var side = new Vector2(direction.Y, -direction.X) * BodyHalfWidth;
        return IsSideClear(uid, from + side, direction, length)
               && IsSideClear(uid, from - side, direction, length)
               && (_flight.CanFly(uid) || HasFloorAlong(uid, from, direction, length)
                   && HasFloorAlong(uid, from + side, direction, length)
                   && HasFloorAlong(uid, from - side, direction, length));
    }

    /// <summary>
    /// Whether there is floor under the whole line. A ray only touches things, and a hole is nothing: a chasm made of
    /// empty tiles, or the edge of an island, stops no ray, so a creature that could see its target across one walked
    /// straight in. With a hole on the line it follows arrows instead, which never cross an empty tile.
    /// </summary>
    private bool HasFloorAlong(EntityUid uid, Vector2 from, Vector2 direction, float length)
    {
        if (Transform(uid).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return true;

        for (var along = 0f; along < length; along += FloorStep)
        {
            if (!IsFloor(grid, gridComp, from + direction * along))
                return false;
        }

        return IsFloor(grid, gridComp, from + direction * length);
    }

    private bool IsFloor(EntityUid grid, MapGridComponent gridComp, Vector2 point)
    {
        return _maps.TryGetTileRef(grid, gridComp, _maps.WorldToTile(grid, gridComp, point), out var tile) && !tile.Tile.IsEmpty;
    }

    /// <summary>Use the route costs if the straight line crosses slowing terrain. The starting and
    /// destination tiles have to be crossed regardless, so neither should trigger a detour.</summary>
    private bool PreferDirectPath(EntityUid uid, Vector2 goal)
    {
        if (!CanWalkStraight(uid, goal))
            return false;

        if (_flight.CanFly(uid) || Transform(uid).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return true;

        var from = _transform.GetWorldPosition(uid);
        var length = (goal - from).Length();
        if (length <= FloorStep)
            return true;

        var last = _maps.WorldToTile(grid, gridComp, from);
        var end = _maps.WorldToTile(grid, gridComp, goal);
        var direction = (goal - from) / length;
        for (var along = FloorStep; along < length; along += FloorStep)
        {
            var tile = _maps.WorldToTile(grid, gridComp, from + along * direction);
            if (tile == last || tile == end)
                continue;
            if (_terrain.PathLevel(uid, grid, gridComp, tile, individual: true) > 0)
                return false;
            last = tile;
        }

        return true;
    }

    private bool IsSideClear(EntityUid uid, Vector2 from, Vector2 direction, float length)
    {
        return !TryFeel(uid, from, direction, length, out var hit) || HasComp<MobStateComponent>(hit.Entity);
    }

    /// <summary>
    /// The field this creature should read. The first living member of a group is its navigator and keeps the field
    /// up to date. A creature alone is its own navigator. Followers only ever read, so a group costs one build.
    /// <paramref name="alone"/> uses its own field, even in a group.
    /// </summary>
    private bool TryGetField(Entity<CFGOAPSteeringComponent> ent, Vector2 goal, bool alone, out CFGOAPFlowField field)
    {
        field = alone ? ent.Comp.OwnField : FieldOf(ent);
        var navigator = alone || ent.Comp.Flying || !_encounters.TryGetGroup(ent, out var group)
            || GroundNavigator(ent, group.Members);

        var moved = (field.Goal - goal).Length();
        if (navigator && (field.Rebuild || field.Away || field.Arrows.Count == 0 || moved >= FieldGoalSlack && _timing.CurTime >= field.NextBuild))
            BuildField(ent, field, goal);

        return !field.Away && field.Arrows.Count > 0 && (field.Goal - goal).Length() < FieldShareRange;
    }

    private CFGOAPFlowField FieldOf(Entity<CFGOAPSteeringComponent> ent)
    {
        return !_flight.CanFly(ent) && _encounters.TryGetGroup(ent, out var group) ? group.Field : ent.Comp.OwnField;
    }

    // A flyer must never lead its grounded companions across empty tiles.
    private bool GroundNavigator(EntityUid uid, List<EntityUid> members)
    {
        foreach (var member in members)
        {
            if (!_flight.CanFly(member))
                return member == uid;
        }

        return false;
    }

    private void CheckFlight(Entity<CFGOAPSteeringComponent> ent)
    {
        var flying = _flight.CanFly(ent);
        if (flying == ent.Comp.Flying)
            return;

        ent.Comp.Flying = flying;
        ent.Comp.OwnField.Clear();
        ent.Comp.Route.Clear();
        ent.Comp.NextRoute = ent.Comp.NextNavigate = ent.Comp.NoWayUntil = TimeSpan.Zero;
        ent.Comp.Rerouted = true;
    }

    /// <summary>Fills in the arrows. Walls and dangerous tiles are blocked, and doors and glass are slow going.</summary>
    public void BuildField(EntityUid uid, CFGOAPFlowField field, Vector2 goal)
    {
        field.Goal = goal;
        field.Away = false;
        field.Rebuild = false;
        field.NextBuild = _timing.CurTime + FieldBuildInterval;
        if (Transform(uid).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return;

        field.Arrows = CFGOAPFlowFieldBuilder.Build(
            _maps.WorldToTile(grid, gridComp, goal),
            tile => TileCost(uid, field, grid, gridComp, tile),
            FieldReach);
    }

    /// <summary>
    /// Fills in arrows away from a threat. A door it can open is fine, but something running for its life does not
    /// stop to break anything, so glass and locks count as walls.
    /// </summary>
    public void BuildFleeField(EntityUid uid, CFGOAPFlowField field, Vector2 threat)
    {
        field.Goal = threat;
        field.Away = true;
        field.Rebuild = false;
        field.NextBuild = _timing.CurTime + FieldBuildInterval;
        if (Transform(uid).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return;

        field.Arrows = CFGOAPFlowFieldBuilder.BuildFlee(
            _maps.WorldToTile(grid, gridComp, threat),
            tile => TileCost(uid, field, grid, gridComp, tile, fleeing: true),
            FleeReach);
    }

    /// <summary>One safe step toward a lure, including for players without a GOAP steering component.
    /// No opening doors, breaking glass or walking through hazards under compulsion.</summary>
    public bool TryLureStep(EntityUid uid, EntityUid lure, out MapCoordinates next)
    {
        next = default;
        if (Transform(uid).GridUid is not { } grid || Transform(lure).GridUid != grid
            || !TryComp(grid, out MapGridComponent? gridComp))
            return false;

        var field = new CFGOAPFlowField();
        var start = _maps.WorldToTile(grid, gridComp, _transform.GetWorldPosition(uid));
        var end = _maps.WorldToTile(grid, gridComp, _transform.GetWorldPosition(lure));
        int Cost(Vector2i tile) => TileCost(uid, field, grid, gridComp, tile, terrain: false) == 0
            ? 0
            : CFGOAPFlowFieldBuilder.Blocked;

        if (!CFGOAPFlowFieldBuilder.TryFindRoute(start, end, Cost, 128, out var route) || route.Count < 2)
            return false;

        next = _maps.GridTileToWorld(grid, gridComp, route[0]);
        return CanWalkStraight(uid, next.Position);
    }

    /// <summary>Whether it could stand there, by the same rules its flow fields use.</summary>
    public bool IsWalkable(EntityUid uid, MapCoordinates point)
    {
        if (Transform(uid).GridUid is not { } grid
            || !TryComp(grid, out MapGridComponent? gridComp)
            || !TryComp(uid, out CFGOAPSteeringComponent? steering))
            return !IsDangerous(point, uid);

        var tile = _maps.WorldToTile(grid, gridComp, point.Position);
        return TileCost(uid, FieldOf((uid, steering)), grid, gridComp, tile, terrain: false) == 0;
    }
}
