using System.Numerics;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.Map;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFDastardlyDashActionComponent : Component;

/// <summary>One straight, physical half-Stride. The target never steers the runner after departure.</summary>
[RegisterComponent]
public sealed partial class CFDastardlyDashComponent : Component
{
    public EntityUid Source;
    public EntityUid Target;
    public bool DirtyTrick;
    public bool Attempted;
    public MapCoordinates Previous;
    public Vector2 Direction;
    public float TilesLeft;
    public float TilesPerStride;
    public float Stalled;
    public TimeSpan Expires;
}

public sealed partial class CFActivitySystem
{
    private bool KnowsDash(EntityUid user, EntityUid source)
    {
        return TryComp(source, out ActionComponent? action) && action.AttachedEntity == user && action.Enabled
               && _features.HasFeat(user, "CFDastardlyDash");
    }

    private bool DashLane(EntityUid user, EntityUid target, EntityUid source, out bool trick,
        out Vector2 direction, out float stride, out float limit)
    {
        var mode = Comp<CFModeChoiceComponent>(source).Chosen;
        trick = mode == 2;
        direction = default;
        stride = ChargeStride(user, groundOnly: true);
        limit = stride / 2f;
        if (mode is not (1 or 2) || stride <= 0f || !KnowsDash(user, source)
            || HasComp<CFSuddenChargeComponent>(user) || HasComp<CFDastardlyDashComponent>(user)
            || !_actions.CanFlourish(user) || !_actions.CanAffordActions(user, 1)
            || !_maneuvers.CanPrepareDashManeuver(user, target, trick, out var feet)
            || !AdvanceTarget(user, target, out var delta))
            return false;

        var distance = delta.Length();
        var reach = _sizes.ReachTo(user, target, feet);
        if (distance < 0.01f || distance > limit + reach)
            return false;

        // Aim along a tangent to the foe's space, choosing a clear side that passes within reach.
        var forward = delta / distance;
        var clearance = _sizes.SpaceRadius(user) + _sizes.SpaceRadius(target) + 0.05f;
        var sine = Math.Min(1f, clearance / distance);
        var cosine = MathF.Sqrt(1f - sine * sine);
        var side = new Vector2(-forward.Y, forward.X) * sine;
        var here = _transform.GetMapCoordinates(user);
        for (var sign = 1; sign >= -1; sign -= 2)
        {
            var lane = forward * cosine + side * sign;
            var closest = lane * Math.Min(limit, distance * cosine);
            if ((delta - closest).Length() > reach)
                break;

            var end = new MapCoordinates(here.Position + lane * limit, here.MapId);
            if (!_interaction.InRangeUnobstructed(user, end, limit + 0.1f))
                continue;

            direction = lane;
            return true;
        }

        // A foe at the very edge of reach may only be approachable head-on. Stop before its space.
        direction = forward;
        limit = Math.Min(limit, distance - clearance);
        return limit > 0f && distance - limit <= reach;
    }

    [SubscribeLocalEvent]
    private void OnDashAttempt(Entity<CFDastardlyDashActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && args.Target is { } target
            && !DashLane(args.User, target, ent, out _, out _, out _, out _))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-dastardly-dash-invalid");
        }
    }

    [SubscribeLocalEvent]
    private void OnDash(Entity<CFDastardlyDashActionComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        if (!DashLane(user, args.Target, ent, out var trick, out var direction, out var stride, out var limit))
            return;

        // The radial action pays once and marks Flourish. Movement resolves on later physics ticks.
        args.Handled = true;
        var dash = EnsureComp<CFDastardlyDashComponent>(user);
        dash.Source = ent;
        dash.Target = args.Target;
        dash.DirtyTrick = trick;
        dash.Previous = _transform.GetMapCoordinates(user);
        dash.Direction = direction;
        dash.TilesLeft = limit;
        dash.TilesPerStride = stride;
        dash.Expires = _timing.CurTime + CFBonusSystem.Round;
    }

    private void UpdateDashes(float frameTime)
    {
        if (frameTime <= 0f)
            return;

        var query = EntityQueryEnumerator<CFDastardlyDashComponent>();
        while (query.MoveNext(out var user, out var dash))
        {
            if (AdvanceDash(user, dash, frameTime))
                continue;

            StopAdvance(user, dash.Direction);
            RemCompDeferred<CFDastardlyDashComponent>(user);
        }
    }

    private bool AdvanceDash(EntityUid user, CFDastardlyDashComponent dash, float frameTime)
    {
        var here = _transform.GetMapCoordinates(user);
        if (here.MapId != dash.Previous.MapId || _timing.CurTime >= dash.Expires
            || !KnowsDash(user, dash.Source) || !CanAdvance(user))
            return false;

        var displacement = here.Position - dash.Previous.Position;
        var forward = Vector2.Dot(displacement, dash.Direction);
        if (forward < -0.01f || (displacement - dash.Direction * forward).LengthSquared() > 0.01f)
            return false;

        dash.Stalled = forward < 0.0001f ? dash.Stalled + frameTime : 0f;
        dash.TilesLeft -= displacement.Length();
        if (dash.Stalled > 0.2f || dash.TilesLeft < -0.001f)
            return false;

        dash.Previous = here;
        if (!dash.Attempted)
        {
            if (TerminatingOrDeleted(dash.Target) || !_mobState.IsAlive(dash.Target)
                || !_effects.CanReachCreature(user, here, dash.Target))
                return false;

            if (forward > 0f && _maneuvers.TryDashManeuver(user, dash.Target, dash.DirtyTrick))
            {
                dash.Attempted = true;
                if (!CanAdvance(user))
                    return false;
            }
        }

        // Pay actual distance at the Speed on that stretch. Entering difficult terrain shortens the remainder.
        var stride = ChargeStride(user, groundOnly: true);
        if (stride <= 0f || dash.TilesLeft <= 0.0001f)
            return false;
        // Never extend a committed lane past the endpoint checked at activation.
        dash.TilesLeft *= Math.Min(1f, stride / dash.TilesPerStride);
        dash.TilesPerStride = stride;
        var speed = Math.Min(2f * stride, (dash.TilesLeft + 0.00005f) / frameTime);
        _physics.SetLinearVelocity(user, dash.Direction * speed);
        return true;
    }
}
