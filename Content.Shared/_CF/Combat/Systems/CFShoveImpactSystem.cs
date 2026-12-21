using System.Numerics;
using Content.Shared.CF.Character;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

public sealed partial class CFShoveImpactSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    public void Track(EntityUid user, EntityUid target, Vector2 direction, float distance)
    {
        var impact = EnsureComp<CFShoveImpactComponent>(target);
        impact.Source = user;
        impact.Direction = direction;
        impact.Start = _transform.GetWorldPosition(target);
        impact.Distance = distance;
        // A push has an initial velocity of six times its distance per second. Allow for deceleration.
        impact.Expires = _timing.CurTime + TimeSpan.FromSeconds(0.25);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<CFShoveImpactComponent>();
        while (query.MoveNext(out var uid, out var impact))
        {
            if (_timing.CurTime > impact.Expires || TerminatingOrDeleted(impact.Source)
                || Vector2.DistanceSquared(_transform.GetWorldPosition(uid), impact.Start) > impact.Distance * impact.Distance)
            {
                RemCompDeferred<CFShoveImpactComponent>(uid);
                continue;
            }

            if (!Blocked(uid, impact.Direction))
                continue;

            RemCompDeferred<CFShoveImpactComponent>(uid);
            var strength = CompOrNull<CFAbilityScoreComponent>(impact.Source)?.GetModifier(CFAbility.Strength) ?? 0;
            _effects.DealDamage(impact.Source, uid, Math.Max(1, strength), CFDamageTypes.Bludgeoning, false);
        }
    }

    private bool Blocked(EntityUid uid, Vector2 direction)
    {
        var contacts = _physics.GetContacts(uid);
        while (contacts.MoveNext(out var contact))
        {
            if (!contact.IsTouching || !contact.Hard || contact.OtherBody(uid).BodyType != BodyType.Static)
                continue;

            // The normal points from A towards B. Ignore a wall behind the target or parallel to the motion.
            contact.GetWorldManifold(_physics.GetPhysicsTransform(contact.EntityA),
                _physics.GetPhysicsTransform(contact.EntityB), out var normal);
            if (Vector2.Dot(direction, contact.EntityA == uid ? normal : -normal) > 0.1f)
                return true;
        }

        return false;
    }
}
