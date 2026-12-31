// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Pulling;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Analyzers;
using Robust.Shared.Physics.Components;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem
{
    /// <summary>The awake bodies of one step. Holds nothing between steps.</summary>
    private readonly List<EntityUid> _stepScratch = new();

    /// <summary>
    /// CarpFinder: one step of vertical physics, run by <see cref="CFZPhysicsController"/> after each physics solve.
    /// With <paramref name="prediction"/> (the client) only predicted bodies are stepped, and events with side effects
    /// are raised only the first time a tick is predicted.
    /// </summary>
    public void StepBodies(bool prediction, float frameTime)
    {
        UpdateDirtyMovement();

        // CarpFinder: an entity query over the awake marker skips paused maps. It is gathered first, because stepping
        // a body can wake or put to sleep others (a level change re-parents it), which adds or removes the marker.
        _stepScratch.Clear();
        var query = EntityQueryEnumerator<CFZActiveComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _stepScratch.Add(uid);
        }

        foreach (var uid in _stepScratch)
        {
            if (!ZPhysicsQuery.TryComp(uid, out var zPhysicsComponent) ||
                !_transformQuery.TryComp(uid, out var xform) ||
                !_physicsQuery.TryComp(uid, out var physics) ||
                !_activeQuery.HasComp(uid))
                continue;

            // CarpFinder: the server steps every body and a client only those it predicts. One the client does not
            // predict is the server's to move, so a stray marker on it is dropped.
            if (!Simulated(uid))
            {
                SleepBody(uid);
                continue;
            }

            if (!_zMapQuery.HasComp(xform.MapUid) || !IsLoose(xform))
            {
                // Off the ramp by some other way than walking: it does not take the slope's slowdown along.
                zPhysicsComponent.CachedSlopeSpeed = 1f;
                RefreshSlopeSpeed((uid, zPhysicsComponent));
                SleepBody(uid);
                continue;
            }

            ProcessZPhysics((uid, zPhysicsComponent, physics), frameTime, prediction);
            RefreshSlopeSpeed((uid, zPhysicsComponent));
            OnHeightStepped((uid, zPhysicsComponent));
        }

        _stepScratch.Clear();
    }

    private void ProcessZPhysics(Entity<CFZPhysicsComponent, PhysicsComponent> entity, float frameTime, bool prediction)
    {
        var zPhysicsComponent = entity.Comp1;
        var raise = !prediction || _timing.IsFirstTimePredicted;

        if (zPhysicsComponent.Disabled)
            return;

        var oldVelocity = zPhysicsComponent.Velocity;
        var oldHeight = zPhysicsComponent.LocalPosition;

        if (zPhysicsComponent.VelocityGravity)
            zPhysicsComponent.Velocity -= ZGravityForce * zPhysicsComponent.GravityMultiplier * frameTime;

        var supported = false;
        if (zPhysicsComponent.VelocityRaiseEvent)
        {
            var velocityEvent = new CFGetZVelocityEvent((entity, zPhysicsComponent), frameTime);
            RaiseLocalEvent(entity, ref velocityEvent);

            zPhysicsComponent.Velocity += velocityEvent.VelocityDelta * frameTime;
            supported = velocityEvent.Supported;
        }

        zPhysicsComponent.LocalPosition += zPhysicsComponent.Velocity * frameTime;
        var distanceToGround = zPhysicsComponent.LocalPosition - zPhysicsComponent.CachedGroundHeight;

        if (zPhysicsComponent.AutoStep && distanceToGround < 0)
            zPhysicsComponent.LocalPosition -= distanceToGround;

        if (zPhysicsComponent.CachedStickyGround)
        {
            zPhysicsComponent.LocalPosition -= distanceToGround;

            // CarpFinder: held to the ramp it is not falling. The speed used to build up all the way down, and then
            // bounced the body off the ramp for a tick.
            zPhysicsComponent.Velocity = MathF.Max(zPhysicsComponent.Velocity, -zPhysicsComponent.SleepThreshold * 0.9f);
        }

        if (zPhysicsComponent is { Velocity: < 0, Fallable: true })
        {
            if (distanceToGround <= 0.05f)
            {
                if (raise && float.Abs(zPhysicsComponent.Velocity) >= ImpactVelocityLimit)
                {
                    var hitEv = new CFZLevelHitEvent(-zPhysicsComponent.Velocity);
                    RaiseLocalEvent(entity, ref hitEv);

                    var land = new LandEvent(null, true);
                    RaiseLocalEvent(entity, ref land);
                }

                if (float.Abs(zPhysicsComponent.Velocity) < zPhysicsComponent.SleepThreshold)
                {
                    zPhysicsComponent.Velocity = 0;
                    zPhysicsComponent.LocalPosition = zPhysicsComponent.CachedGroundHeight;
                }
                else
                {
                    zPhysicsComponent.Velocity = -zPhysicsComponent.Velocity * zPhysicsComponent.Bounciness;
                }
            }
        }

        // The client predicts its own level changes. Left to the server, the client walked on where it was for as long
        // as its ping, past the ramp's slowdown and off its foot, and was then pulled back.
        var changesLevel = _net.IsServer || prediction && PredictsLevelChange(entity);

        if (changesLevel && zPhysicsComponent.LocalPosition < 0)
        {
            if (TryMoveDown(entity))
            {
                zPhysicsComponent.LocalPosition += 1;
                if (_net.IsServer && zPhysicsComponent is { CachedStickyGround: false, Fallable: true })
                {
                    var fallEv = new CFZLevelFallMapEvent();
                    RaiseLocalEvent(entity, ref fallEv);
                }
            }
        }

        if (zPhysicsComponent.LocalPosition >= 1)
        {
            if (HasTileAbove(entity))
            {
                // CarpFinder: meeting a ceiling is not a landing, so it raises its own event and deals no fall damage.
                if (raise && float.Abs(zPhysicsComponent.Velocity) >= ImpactVelocityLimit)
                {
                    var ceilingEv = new CFZLevelCeilingHitEvent(zPhysicsComponent.Velocity);
                    RaiseLocalEvent(entity, ref ceilingEv);
                }
                zPhysicsComponent.LocalPosition = 1;
                zPhysicsComponent.Velocity = -zPhysicsComponent.Velocity * zPhysicsComponent.Bounciness;
            }
            else if (changesLevel && TryMoveUp(entity))
            {
                zPhysicsComponent.LocalPosition -= 1;
            }
        }

        if (float.Abs(zPhysicsComponent.Velocity) > ZVelocityLimit)
            zPhysicsComponent.Velocity = float.Sign(zPhysicsComponent.Velocity) * ZVelocityLimit;

        if (float.Abs(oldVelocity - zPhysicsComponent.Velocity) > 0.001f)
            DirtyField(entity, zPhysicsComponent, nameof(CFZPhysicsComponent.Velocity));

        if (float.Abs(oldHeight - zPhysicsComponent.LocalPosition) > 0.001f)
            DirtyField(entity, zPhysicsComponent, nameof(CFZPhysicsComponent.LocalPosition));

        if (zPhysicsComponent.VelocityGravity)
        {
            var targetStatus = distanceToGround > AirborneHeightThreshold && !supported ? BodyStatus.InAir : BodyStatus.OnGround;
            if (entity.Comp2.BodyStatus != targetStatus)
            {
                _physicsSystem.SetBodyStatus(entity, entity.Comp2, targetStatus);
                if (raise)
                {
                    var statusEv = new CFZBodyStatusChangedEvent(targetStatus);
                    RaiseLocalEvent(entity, ref statusEv);
                }
            }
        }

        SleepUpdate((entity, entity.Comp1), frameTime, raise);
    }

    /// <summary>
    /// CarpFinder: slows a creature by the slope under its centre. Stock's contact slowdown, which the ramps had, took
    /// hold as soon as the edge of a body came near a ramp, all at once.
    /// </summary>
    private void RefreshSlopeSpeed(Entity<CFZPhysicsComponent> entity)
    {
        var comp = entity.Comp;
        var walking = comp is { AutoStep: true, VelocityGravity: true, Disabled: false } &&
                      comp.LocalPosition - comp.CachedGroundHeight <= AirborneHeightThreshold;

        // In steps of a twentieth: each change is sent, and works the creature's whole Speed out again.
        var speed = walking ? MathF.Round(comp.CachedSlopeSpeed * 20f) / 20f : 1f;
        if (MathHelper.CloseTo(speed, comp.SlopeSpeed) || !_speedQuery.HasComp(entity))
            return;

        comp.SlopeSpeed = speed;
        DirtyField(entity, comp, nameof(CFZPhysicsComponent.SlopeSpeed));
        _speed.RefreshMovementSpeedModifiers(entity.Owner);
    }

    [SubscribeLocalEvent]
    private void OnRefreshSpeed(Entity<CFZPhysicsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.SlopeSpeed < 1f)
            args.ModifySpeed(ent.Comp.SlopeSpeed);
    }

    /// <summary>
    /// CarpFinder: whether the client changes this body's level by itself. Not with a pull on either end: what is
    /// pulled follows by the server's walk (CFZLevelPullingSystem), and the height past 0 or 1 waits for the server.
    /// </summary>
    private bool PredictsLevelChange(EntityUid uid)
    {
        return !HasComp<ActivePullerComponent>(uid) &&
               !HasComp<CFZLevelPullingTransitionComponent>(uid) &&
               !(TryComp(uid, out PullableComponent? pullable) && pullable.BeingPulled);
    }

    /// <param name="counts">False on a re-run of a predicted tick, which must not add to the rest time again.</param>
    private void SleepUpdate(Entity<CFZPhysicsComponent> entity, float frameTime, bool counts)
    {
        var distanceToGround = entity.Comp.LocalPosition - entity.Comp.CachedGroundHeight;
        var almostStopped = float.Abs(entity.Comp.Velocity) < entity.Comp.SleepThreshold && float.Abs(distanceToGround) <= 0.01f;

        if (!almostStopped)
        {
            entity.Comp.SleepTimer = 0f;
            return;
        }

        if (counts)
            entity.Comp.SleepTimer += frameTime;

        if (entity.Comp.SleepTimer < entity.Comp.TimeToSleep)
            return;

        // CarpFinder: changes under 0.001 are not sent, so the resting height is sent as it is. Otherwise the client
        // could keep a sliver of height and draw the body off its floor for good.
        DirtyField(entity, entity.Comp, nameof(CFZPhysicsComponent.LocalPosition));
        DirtyField(entity, entity.Comp, nameof(CFZPhysicsComponent.Velocity));
        SleepBody((entity, entity));
    }
}

/// <summary>
/// Raised directed on an entity when its BodyStatus changes due to Z-physics height sync.
/// </summary>
[ByRefEvent]
public readonly record struct CFZBodyStatusChangedEvent(BodyStatus NewStatus);
