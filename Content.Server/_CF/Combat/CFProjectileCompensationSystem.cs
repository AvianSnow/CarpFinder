using System.Numerics;
using Content.Server.Movement.Systems;
using Content.Server.Projectiles;
using Content.Shared.CF;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using PhysicsTransform = Robust.Shared.Physics.Transform;

namespace Content.Server.CF.Combat;

/// <summary>
/// Supplemental contacts for player-fired CF ammunition. All positions, fixtures and shot identities
/// come from the server. Ordinary physics continues to handle cover, penetration and unsupported shapes.
/// </summary>
public sealed partial class CFProjectileCompensationSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LagCompensationSystem _lag = default!;
    [Dependency] private ProjectileSystem _projectiles = default!;

    // Bound the broadphase query and reject large discontinuities (teleports, grid transitions).
    private const float MaxRewind = 1.5f;
    private const float MaxStep = 3f;
    private bool _enabled;
    private readonly Dictionary<EntityUid, Flight> _flights = new();
    private readonly List<EntityUid> _pending = new();
    private readonly HashSet<EntityUid> _nearby = new();
    private readonly List<Box2> _cover = new();

    private readonly record struct Flight(EntityUid Shooter, EntityUid Weapon, MapCoordinates Position);
    private enum SweepResult { Clear, Hit, StopTracking }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CFCVars.ProjectileCompensation, enabled =>
        {
            _enabled = enabled;
            _flights.Clear();
        }, true);
        SubscribeLocalEvent<FixturesComponent, ProjectileShotEvent>(OnShot);
        SubscribeLocalEvent<PhysicsUpdateAfterSolveEvent>(AfterSolve);
    }

    private void OnShot(Entity<FixturesComponent> shot, ref ProjectileShotEvent args)
    {
        if (!_enabled)
            return;

        _flights.Remove(shot.Owner);
        if (!TryComp(shot.Owner, out ProjectileComponent? component) ||
            component.Shooter is not { } shooter || !HasComp<ActorComponent>(shooter) ||
            component.Weapon is not { } weapon || !HasComp<CFRangedWeaponComponent>(weapon) ||
            component.PenetrationThreshold != 0 || HasComp<CFHomingProjectileComponent>(shot.Owner))
            return;

        _flights[shot.Owner] = new Flight(shooter, weapon, _transform.GetMapCoordinates(shot.Owner));
    }

    private void AfterSolve(ref PhysicsUpdateAfterSolveEvent args)
    {
        if (_flights.Count == 0)
            return;

        // An impact can launch another shot. Process new shots on the next step.
        _pending.Clear();
        _pending.AddRange(_flights.Keys);
        foreach (var uid in _pending)
        {
            if (_flights.TryGetValue(uid, out var flight) && TryComp(flight.Shooter, out ActorComponent? actor))
                Advance(uid, actor.PlayerSession.Ping);
            else
                _flights.Remove(uid);
        }
    }

    internal void Advance(EntityUid uid, short ping)
    {
        if (!_flights.Remove(uid, out var flight) || TerminatingOrDeleted(uid) ||
            !TryComp(uid, out ProjectileComponent? shot) || shot.ProjectileSpent ||
            shot.Shooter != flight.Shooter || shot.Weapon != flight.Weapon ||
            !HasComp<CFRangedWeaponComponent>(flight.Weapon) ||
            !TryComp(uid, out PhysicsComponent? body) || !body.CanCollide ||
            !TryComp(uid, out FixturesComponent? fixtures) ||
            !fixtures.Fixtures.TryGetValue(SharedProjectileSystem.ProjectileFixture, out var fixture))
            return;

        var end = _transform.GetMapCoordinates(uid);
        var delta = end.Position - flight.Position.Position;
        if (end.MapId != flight.Position.MapId || end.MapId == MapId.Nullspace ||
            delta.LengthSquared() is < 0.000001f or > MaxStep * MaxStep)
            return;

        var result = Sweep(uid, flight, ping, body, fixture, delta, out var target, out var impact);
        if (result != SweepResult.Hit)
        {
            if (result == SweepResult.Clear)
                _flights[uid] = flight with { Position = end };
            return;
        }

        // Embeddable ammunition preserves its world position when reparented to the target.
        _transform.SetMapCoordinates(uid, new MapCoordinates(impact, end.MapId));
        _projectiles.ResolveImpact(uid, shot, target, body);
    }

    private SweepResult Sweep(EntityUid uid, Flight flight, short ping, PhysicsComponent body,
        Fixture projectile, Vector2 delta, out EntityUid target, out Vector2 impact)
    {
        target = default;
        impact = default;
        // Arrows have an offset, rectangular projectile fixture. Sweep its inscribed circle,
        // not the unrelated item fixture. Use its outer radius for conservative cover tests.
        var pose = new PhysicsTransform(flight.Position.Position, _transform.GetWorldRotation(uid));
        var bounds = projectile.Shape.ComputeAABB(pose, 0);
        var start = bounds.Center;
        float radius;
        switch (projectile.Shape)
        {
            case PhysShapeCircle round:
                radius = round.Radius;
                break;
            // Robust converts YAML PhysShapeAabb fixtures to polygons during deserialization.
            case PolygonShape polygon when polygon.VertexCount >= 3:
                start = PhysicsTransform.Mul(pose, polygon.Centroid);
                radius = float.PositiveInfinity;
                for (var i = 0; i < polygon.VertexCount; i++)
                {
                    var face = polygon.Vertices[i] - polygon.Centroid;
                    radius = MathF.Min(radius, MathF.Abs(Vector2.Dot(face, polygon.Normals[i])));
                }
                break;
            default:
                return SweepResult.StopTracking;
        }
        if (radius <= 0f)
            return SweepResult.StopTracking;

        var end = start + delta;
        var path = new Box2(Vector2.Min(start, end), Vector2.Max(start, end));
        var outer = bounds.Size.Length() / 2 + Vector2.Distance(start, bounds.Center);
        _nearby.Clear();
        _lookup.GetEntitiesIntersecting(flight.Position.MapId, path.Enlarged(MaxRewind + outer), _nearby,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);

        var first = float.PositiveInfinity;
        var obstruction = float.PositiveInfinity;
        _cover.Clear();
        var correction = Vector2.Zero;
        Fixture? hitFixture = null;
        PhysicsComponent? hitBody = null;
        foreach (var other in _nearby)
        {
            if (other == uid || other == flight.Shooter || other == flight.Weapon ||
                !TryComp(other, out PhysicsComponent? otherBody) || !otherBody.CanCollide ||
                !TryComp(other, out FixturesComponent? fixtures))
                continue;

            var current = _transform.GetMapCoordinates(other);
            if (current.MapId != flight.Position.MapId)
                continue;
            var transform = new PhysicsTransform(current.Position, _transform.GetWorldRotation(other));
            var mob = HasComp<MobStateComponent>(other);
            var offset = Vector2.Zero;
            if (mob && ping > 0)
            {
                var previous = _lag.GetCoordinatesForPing(other, ping).Coordinates;
                if (previous.EntityId == Transform(other).ParentUid)
                {
                    var past = _transform.ToMapCoordinates(previous);
                    if (past.MapId == current.MapId && Vector2.DistanceSquared(past.Position, current.Position) <= MaxRewind * MaxRewind)
                        offset = past.Position - current.Position;
                }
            }

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard || ((fixture.CollisionLayer & projectile.CollisionMask) == 0 &&
                                      (fixture.CollisionMask & projectile.CollisionLayer) == 0))
                    continue;

                if (mob && fixture.Shape is PhysShapeCircle circle)
                {
                    var center = circle.ComputeAABB(transform, 0).Center;
                    var direct = Entry(start, delta, center, radius + circle.Radius);
                    var historical = offset == Vector2.Zero ? direct :
                        Entry(start, delta, center + offset, radius + circle.Radius);
                    var distance = MathF.Min(direct, historical);
                    if (distance < first)
                    {
                        target = other;
                        first = distance;
                        hitFixture = fixture;
                        hitBody = otherBody;
                        correction = historical < direct ? -offset : Vector2.Zero;
                    }
                    continue;
                }

                for (var i = 0; i < fixture.Shape.ChildCount; i++)
                {
                    var cover = fixture.Shape.ComputeAABB(transform, i).Enlarged(outer);
                    _cover.Add(cover);
                    obstruction = MathF.Min(obstruction, CoverEntry(start, delta, cover));
                }
            }
        }

        // Never resume supplemental hits on the far side of a blocking fixture.
        if (obstruction <= 1 && first >= obstruction)
            return SweepResult.StopTracking;
        if (hitFixture == null || hitBody == null)
            return SweepResult.Clear;

        var contact = start + delta * first;
        foreach (var cover in _cover)
        {
            if (CoverEntry(contact, correction, cover) <= 1 ||
                CoverEntry(start, contact + correction - start, cover) <= 1)
                return SweepResult.StopTracking;
        }
        impact = flight.Position.Position + delta * first + correction;

        var outgoing = new PreventCollideEvent(uid, target, body, hitBody, projectile, hitFixture);
        RaiseLocalEvent(uid, ref outgoing);
        if (outgoing.Cancelled)
            return SweepResult.StopTracking;
        var incoming = new PreventCollideEvent(target, uid, hitBody, body, hitFixture, projectile);
        RaiseLocalEvent(target, ref incoming);
        return incoming.Cancelled ? SweepResult.StopTracking : SweepResult.Hit;
    }

    private static float CoverEntry(Vector2 start, Vector2 delta, Box2 cover)
    {
        var length = delta.Length();
        if (length < 0.00001f)
            return cover.Contains(start) ? 0f : float.PositiveInfinity;
        var ray = new Ray(start, delta / length);
        return ray.Intersects(cover, out var distance, out _) ? distance / length : float.PositiveInfinity;
    }

    // Segment parameter at first contact, in [0, 1]. No enlargement for latency.
    internal static float Entry(Vector2 start, Vector2 delta, Vector2 center, float radius)
    {
        var relative = start - center;
        var c = relative.LengthSquared() - radius * radius;
        if (c <= 0)
            return 0;
        var a = delta.LengthSquared();
        var b = Vector2.Dot(relative, delta);
        var discriminant = b * b - a * c;
        if (a == 0 || b >= 0 || discriminant < 0)
            return float.PositiveInfinity;
        var t = (-b - MathF.Sqrt(discriminant)) / a;
        return t <= 1 ? t : float.PositiveInfinity;
    }
}
