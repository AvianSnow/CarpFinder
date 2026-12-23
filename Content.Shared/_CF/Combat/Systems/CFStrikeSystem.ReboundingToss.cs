using System.Numerics;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.CF.Combat;

public sealed partial class CFStrikeSystem
{
    private const float ReboundRange = 10f / CFMelee.FeetPerTile;

    [SubscribeLocalEvent]
    private void OnReboundStopped(Entity<CFReboundingFlightComponent> ent, ref StopThrowEvent args)
    {
        RemComp<CFReboundingFlightComponent>(ent);
    }

    private bool LegalRebound(EntityUid thrower, EntityUid target, MapCoordinates origin)
    {
        if (target == thrower || TerminatingOrDeleted(target) || !_mobState.IsAlive(target)
            || !TryComp(target, out CFCombatantComponent? combat) || _dying.IsDown(combat)
            || _factions.GetAlliance(thrower, target) != CFAlliance.Opposition
            || !_factions.CanHarm(thrower, target) || _conditions.IsCharmedAgainst(thrower, target)
            || _conditions.CannotActHostile(thrower) || _stealth.IsUnseenBy(target, thrower))
            return false;

        var here = _transform.GetMapCoordinates(target);
        return origin.MapId == here.MapId
            && Vector2.DistanceSquared(origin.Position, here.Position) <= ReboundRange * ReboundRange
            && EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(origin, target, ReboundRange);
    }

    /// <summary>
    /// Redirect the original flight. Landing and rethrowing would trigger return, embedding
    /// and impact handlers twice. The weapon finishes its throw at the last impact or on timeout.
    /// </summary>
    private bool TryRebound(EntityUid item, ThrownItemComponent thrown, CFReboundingFlightComponent flight,
        EntityUid first, MapCoordinates impact)
    {
        if (flight.Second != null || thrown.Landed || !TryComp(item, out PhysicsComponent? body)
            || _transform.GetMapCoordinates(item).MapId != impact.MapId)
            return false;

        EntityUid? next = null;
        var best = float.MaxValue;
        foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(impact, ReboundRange))
        {
            if (uid == first || !LegalRebound(flight.Thrower, uid, impact))
                continue;

            var distance = Vector2.DistanceSquared(impact.Position, _transform.GetWorldPosition(uid));
            if (distance > best || distance == best && next is { } tie && uid.CompareTo(tie) >= 0)
                continue;

            best = distance;
            next = uid;
        }

        if (next is not { } target)
            return false;

        var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(item);
        if (direction.LengthSquared() < 0.0001f)
            return false;

        flight.FirstImpact = impact;
        flight.Second = target;
        flight.Resolving = false;
        var speed = Math.Max(1f, body.LinearVelocity.Length());
        thrown.ThrownTime = _timing.CurTime;
        thrown.LandTime = _timing.CurTime + TimeSpan.FromSeconds(direction.Length() / speed * ThrownFlightStretch);
        Dirty(item, thrown);
        EntityManager.System<SharedPhysicsSystem>().SetLinearVelocity(item, Vector2.Normalize(direction) * speed, body: body);
        return true;
    }
}
