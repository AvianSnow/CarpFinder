using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Combat;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Shared.CF.Actions;

public sealed partial class CFManeuverSystem
{
    private void OfferShoveStride(EntityUid user, EntityUid target, int feet)
    {
        if (!_net.IsServer || !TryComp(target, out PhysicsComponent? body) || body.BodyType == BodyType.Static)
            return;

        var origin = _transform.GetMapCoordinates(user);
        var start = _transform.GetMapCoordinates(target);
        var delta = start.Position - origin.Position;
        if (origin.MapId != start.MapId || delta.LengthSquared() < 0.01f)
            return;

        var stride = EnsureComp<CFShoveStrideComponent>(user);
        stride.Following = false;
        stride.Resolved = false;
        stride.Target = target;
        stride.Origin = origin;
        stride.TargetStart = start.Position;
        stride.Direction = Vector2.Normalize(delta);
        stride.Limit = feet / CFMelee.FeetPerTile;
        stride.Expires = _timing.CurTime + TimeSpan.FromSeconds(3);
        // Wait for the push impulse to resolve before an NPC decides to close the gap.
        stride.ResolveAt = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        if (HasComp<ActorComponent>(user))
            _popup.PopupEntity(Loc.GetString("cf-act-shove-offer"), user, user);
    }

    private void UpdateShoveStrides(float frameTime)
    {
        var query = EntityQueryEnumerator<CFShoveStrideComponent>();
        while (query.MoveNext(out var user, out var stride))
        {
            if (!TryComp(user, out PhysicsComponent? body))
            {
                RemCompDeferred<CFShoveStrideComponent>(user);
                continue;
            }

            var here = _transform.GetMapCoordinates(user);
            if (stride.Following)
            {
                // Clip only the forward component of the impulse on low-friction surfaces.
                var remaining = stride.Limit - Vector2.Dot(here.Position - stride.Origin.Position, stride.Direction);
                var velocity = body.LinearVelocity;
                var forward = Vector2.Dot(velocity, stride.Direction);
                if (here.MapId != stride.Origin.MapId || forward <= 0)
                    RemCompDeferred<CFShoveStrideComponent>(user);
                else if (_timing.CurTime >= stride.Expires || remaining <= 0.001f)
                {
                    _physics.SetLinearVelocity(user, velocity - stride.Direction * forward);
                    RemCompDeferred<CFShoveStrideComponent>(user);
                }
                else if (frameTime > 0 && forward * frameTime > remaining)
                {
                    // Keep tracking the final frame so its velocity cannot carry over on ice.
                    _physics.SetLinearVelocity(user, velocity - stride.Direction * (forward - remaining / frameTime));
                }
                continue;
            }

            if (_timing.CurTime >= stride.Expires || TerminatingOrDeleted(stride.Target) || here.MapId != stride.Origin.MapId
                || Vector2.DistanceSquared(here.Position, stride.Origin.Position) > 0.04f)
            {
                RemCompDeferred<CFShoveStrideComponent>(user);
                continue;
            }

            if (stride.Resolved || _timing.CurTime < stride.ResolveAt)
                continue;

            // Freeze the distance cleared by this push. Walking away later cannot enlarge it.
            stride.Resolved = true;
            var target = _transform.GetMapCoordinates(stride.Target);
            stride.Limit = Math.Min(stride.Limit, Vector2.Dot(target.Position - stride.TargetStart, stride.Direction));
            if (target.MapId != here.MapId || stride.Limit < 0.1f
                || !HasComp<ActorComponent>(user) && !TryShoveStride(user, stride))
                RemCompDeferred<CFShoveStrideComponent>(user);
        }
    }

    public bool TryShoveStride(EntityUid user, CFShoveStrideComponent stride)
    {
        if (!_net.IsServer || stride.Following || CompOrNull<CFShoveStrideComponent>(user) != stride
            || _timing.CurTime >= stride.Expires || TerminatingOrDeleted(stride.Target)
            || !_mobState.IsAlive(user) || _conditions.IsProne(user)
            || _conditions.Has(user, CFConditionKind.Immobilized)
            || _conditions.Has(user, CFConditionKind.Restrained)
            || !EntityManager.System<ActionBlockerSystem>().CanMove(user)
            || !TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out PhysicsComponent? body) || body.BodyType == BodyType.Static)
            return false;

        var here = _transform.GetMapCoordinates(user);
        var there = _transform.GetMapCoordinates(stride.Target);
        if (here.MapId != stride.Origin.MapId || there.MapId != here.MapId
            || Vector2.DistanceSquared(here.Position, stride.Origin.Position) > 0.04f)
            return false;

        // Only follow the distance actually cleared. A target pushed against a wall grants no movement.
        var cleared = Vector2.Dot(there.Position - stride.TargetStart, stride.Direction);
        var distance = Math.Min(Math.Min(cleared, stride.Limit), combat.SpeedFeet / CFMelee.FeetPerTile);
        var destination = new MapCoordinates(here.Position + stride.Direction * distance, here.MapId);
        if (distance < 0.1f || !_interaction.InRangeUnobstructed(user, destination, distance + 0.1f))
            return false;

        // Match Push's impulse so collision resolution remains with physics. This is a Stride, not a Step.
        stride.Following = true;
        stride.Origin = here;
        stride.Limit = distance;
        stride.Expires = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        _conditions.Ensure(user).ShoveStrideUntil = stride.Expires;
        _physics.SetLinearVelocity(user, stride.Direction * distance * 6f, body: body);
        return true;
    }
}
