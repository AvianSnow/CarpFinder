using System.Numerics;
using Content.Shared.CF.Companions;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.CF.ZLevels.Ledge;
using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Steering;

/// <summary>
/// Trips to a place on another level. It walks to a way off its level (a stair, or for a companion a ladder or a hole),
/// crosses it, and carries on from the other side. Like the rest of travel it takes a place and never a creature.
/// </summary>
public sealed partial class CFGOAPSteeringSystem
{
    [Dependency] private CFGOAPLevelWaySystem _levelWays = default!;

    /// <summary>This close to a way's entry, in tiles, it starts across.</summary>
    private const float CrossFrom = 0.35f;

    /// <summary>This close to a way's exit on the far level, in tiles, the crossing is done.</summary>
    private const float CrossedAt = 0.5f;

    /// <summary>It slows over this last stretch of a crossing, in tiles, so it stops over the way and not past it.</summary>
    private const float CrossSlowRadius = 1.2f;

    /// <summary>
    /// From this far off, in tiles, it walks straight at a way's entry and slows the whole way in. A body at full run
    /// slides a tile or more once it stops pushing.
    /// </summary>
    private const float ApproachTiles = 3f;

    /// <summary>It sets off across a way only once slower than this, in tiles a second.</summary>
    private const float CrossStartSpeed = 0.6f;

    /// <summary>How long it may take to reach a way's entry: this, and <see cref="ApproachSecondsPerTile"/> a tile.</summary>
    private static readonly TimeSpan ApproachBase = TimeSpan.FromSeconds(5);

    private const float ApproachSecondsPerTile = 1f;

    private static readonly TimeSpan CrossTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan SkipWayFor = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LevelPickInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Keeps it going to a place, on its own level or another of the same stack. Call it every tick.
    /// <paramref name="alone"/> is as for the other overload.
    /// </summary>
    public void Travel(EntityUid uid, MapCoordinates place, bool alone = false)
    {
        if (!TryComp(uid, out CFGOAPSteeringComponent? steering))
            return;

        var ent = (uid, steering);
        var here = _transform.GetMapCoordinates(uid);
        if (steering.LevelWay is { } way && !KeepCrossing(ent, way, here))
            return;

        if (place.MapId == here.MapId && !steering.Crossing)
        {
            if (steering.LevelWay != null)
                ForgetLevelWay(ent);

            steering.NoLevelWay = false;
            Travel(uid, place.Position, alone);
            return;
        }

        if (steering.LevelWay == null && !PickLevelWay(ent, place, here))
            return;

        var next = steering.LevelWay!.Value;
        var toEntry = Vector2.Distance(here.Position, next.Entry);
        if (toEntry <= CrossFrom && SpeedOf(uid) <= CrossStartSpeed)
        {
            StartCrossing(ent, next);
            return;
        }

        // The last stretch is walked straight and slowing, so it steps onto the way from a near stop: over an opening
        // it has no footing and would coast on past.
        if (toEntry <= ApproachTiles && CanWalkStraight(uid, next.Entry))
        {
            if (steering.Through != next.Entity || steering.Point != next.Entry)
                SteerAcross(ent, next, next.Entry, ApproachTiles);

            return;
        }

        Travel(uid, next.Entry, alone: true);
    }

    /// <summary>The last trip to another level found no way there.</summary>
    public bool HasNoLevelWay(EntityUid uid)
    {
        return CompOrNull<CFGOAPSteeringComponent>(uid)?.NoLevelWay ?? false;
    }

    /// <summary>
    /// Deals with the way it is using. False while it is still crossing; true once it is across, or has given the way
    /// up, and the trip can go on.
    /// </summary>
    private bool KeepCrossing(Entity<CFGOAPSteeringComponent> ent, CFGOAPLevelWay way, MapCoordinates here)
    {
        if (!ent.Comp.Crossing)
        {
            // Heading for it, but it could not get there in time: something stands on the entry or walls it off.
            if (_timing.CurTime >= ent.Comp.ApproachUntil)
            {
                ent.Comp.SkipWays[way.Entry] = _timing.CurTime + SkipWayFor;
                Stop((ent.Owner, ent.Comp));
                return true;
            }

            // Heading for it, but it went away or turned out not to lead anywhere.
            if (Exists(way.Entity) && here.MapId == way.From)
                return true;

            ForgetLevelWay(ent);
            return true;
        }

        // Off the level it set out from, it is going down on purpose no longer.
        if (here.MapId != way.From)
            RemComp<CFDropOnPurposeComponent>(ent);

        if (here.MapId == way.To && Vector2.Distance(here.Position, way.Exit) <= CrossedAt)
        {
            ForgetLevelWay(ent);
            return true;
        }

        if (here.MapId == way.From && _timing.CurTime >= ent.Comp.CrossUntil)
        {
            ent.Comp.SkipWays[way.Entry] = _timing.CurTime + SkipWayFor;
            Stop((ent.Owner, ent.Comp));
            return true;
        }

        // Across but stuck short of the exit: the way did its job, so the trip carries on from here.
        if (here.MapId == way.To && _timing.CurTime >= ent.Comp.CrossUntil)
        {
            ForgetLevelWay(ent);
            return true;
        }

        // Up a ladder it pushes straight into the wall until it is over the top, as a player holds the key.
        if (here.MapId == way.From && way is { Kind: CFGOAPLevelWayKind.Ladder, Offset: > 0 })
        {
            PushToward(ent, way.Exit - way.Entry);
            return false;
        }

        // Across, but still short of the exit, as below a stair it went down: on to the exit.
        if (here.MapId == way.To && ent.Comp.Point != way.Exit)
        {
            SteerAcross(ent, way, way.Exit);
            return false;
        }

        // Landed somewhere other than either end, such as a level further down a hole: start from there.
        if (here.MapId != way.From && here.MapId != way.To)
        {
            ForgetLevelWay(ent);
            return true;
        }

        return false;
    }

    private bool PickLevelWay(Entity<CFGOAPSteeringComponent> ent, MapCoordinates place, MapCoordinates here)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextLevelPick)
            return false;

        ent.Comp.NextLevelPick = now + LevelPickInterval;

        if (!_levelWays.TryGetOffset(here.MapId, place.MapId, out var offset) || offset == 0)
        {
            ent.Comp.NoLevelWay = true;
            return false;
        }

        var skip = new HashSet<Vector2>();
        foreach (var (skipped, until) in ent.Comp.SkipWays)
        {
            if (now < until)
                skip.Add(skipped);
        }

        var ways = new List<CFGOAPLevelWay>();
        _levelWays.CollectWays(ent, HasComp<CFCompanionComponent>(ent), ways);
        if (!CFGOAPLevelWays.TryPick(ways, here.Position, offset, skip, out var way))
        {
            ent.Comp.NoLevelWay = true;
            return false;
        }

        ent.Comp.NoLevelWay = false;
        ent.Comp.LevelWay = way;
        ent.Comp.Crossing = false;
        ent.Comp.ApproachUntil = now + ApproachBase
                                 + TimeSpan.FromSeconds(Vector2.Distance(here.Position, way.Entry) * ApproachSecondsPerTile);
        return true;
    }

    /// <summary>Steps onto the way and heads for its far end, past whatever the way itself would put in its path.</summary>
    private void StartCrossing(Entity<CFGOAPSteeringComponent> ent, CFGOAPLevelWay way)
    {
        ent.Comp.Crossing = true;
        ent.Comp.CrossUntil = _timing.CurTime + CrossTimeout;
        ent.Comp.Route.Clear();

        // Down a hole or a ladder it goes over the opening on purpose: no teetering at the edge, no Grab an Edge.
        if (way.Offset < 0 && way.Kind != CFGOAPLevelWayKind.Stair)
            EnsureComp<CFDropOnPurposeComponent>(ent);

        if (way.Kind == CFGOAPLevelWayKind.Ladder)
            EnsureComp<CFLadderOnPurposeComponent>(ent);

        if (way is { Kind: CFGOAPLevelWayKind.Ladder, Offset: > 0 })
        {
            PushToward(ent, way.Exit - way.Entry);
            return;
        }

        SteerAcross(ent, way, Via(way));
    }

    /// <summary>
    /// Holds this tick's input on one world direction with no steering in between, which would turn it aside from the
    /// wall a ladder hangs on.
    /// </summary>
    private void PushToward(Entity<CFGOAPSteeringComponent> ent, Vector2 world)
    {
        if (!TryComp(ent, out Content.Shared.Movement.Components.InputMoverComponent? mover) || world == Vector2.Zero)
            return;

        ent.Comp.Moving = false;
        ent.Comp.Point = null;
        var local = (-_mover.GetParentGridAngle(mover)).RotateVec(Vector2.Normalize(world));
        SetInput(ent, mover, local);
    }

    /// <summary>
    /// Where it heads while still on the level it is leaving. Down a stair that is the stair's low half, from the opening
    /// above: walking on to the exit would carry it over the opening and onto the floor past it before it sank.
    /// </summary>
    private static Vector2 Via(CFGOAPLevelWay way)
    {
        if (way is not { Kind: CFGOAPLevelWayKind.Stair, Offset: < 0 })
            return way.Exit;

        var center = (way.Entry + way.Exit) / 2f;
        return center + (way.Exit - way.Entry) * DownStairLean;
    }

    /// <summary>How far past the middle of a stair, toward its low end, it waits to sink, as a share of the stair's length.</summary>
    private const float DownStairLean = 0.2f;

    private void SteerAcross(Entity<CFGOAPSteeringComponent> ent, CFGOAPLevelWay way, Vector2 point, float slowRadius = CrossSlowRadius)
    {
        var arrive = new CFGOAPSteeringBehavior { Kind = CFGOAPSteeringKind.Arrive, Radius = slowRadius };
        Steer(ent, new List<CFGOAPSteeringBehavior> { arrive }, point: point, through: way.Entity);
    }

    private float SpeedOf(EntityUid uid)
    {
        return CompOrNull<Robust.Shared.Physics.Components.PhysicsComponent>(uid)?.LinearVelocity.Length() ?? 0f;
    }

    /// <summary>
    /// For a step that goes on walking on its own level once across, as following does. True while it is still getting
    /// off the way it came by, such as off the top of a ladder, and the step should leave it be. Otherwise it ends the
    /// trip, or the way it used would still steer it.
    /// </summary>
    public bool FinishLevelTrip(EntityUid uid)
    {
        if (!TryComp(uid, out CFGOAPSteeringComponent? steering) || steering.LevelWay is not { } way)
            return false;

        var ent = (uid, steering);
        var here = _transform.GetMapCoordinates(uid);
        if (!steering.Crossing || here.MapId != way.To)
        {
            ForgetLevelWay(ent);
            return false;
        }

        return !KeepCrossing(ent, way, here);
    }

    private void ForgetLevelWay(Entity<CFGOAPSteeringComponent> ent)
    {
        ent.Comp.LevelWay = null;
        ent.Comp.Crossing = false;
        RemComp<CFDropOnPurposeComponent>(ent);
        RemComp<CFLadderOnPurposeComponent>(ent);
    }
}
