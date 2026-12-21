using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Effects;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Flight;

/// <summary>Each round carries a glider up to 25 feet forward and half a level down.</summary>
public sealed partial class CFGlideSystem : EntitySystem
{
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private CFEidolonSystem _eidolons = default!;
    [Dependency] private CFLedgeGraceSystem _ledges = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public bool Begin(EntityUid user, CFActivityKind kind)
    {
        var glider = user;
        if (kind == CFActivityKind.GliderForm)
        {
            if (_eidolons.Manifested(user) is not { } body)
            {
                _popup.PopupEntity(Loc.GetString("cf-eidolon-none"), user, user);
                return false;
            }
            glider = body;
        }

        if (_mobs.IsIncapacitated(glider) || !TryComp(glider, out CFZPhysicsComponent? z) || z.Disabled)
            return false;

        var glide = EnsureComp<CFGlidingComponent>(glider);
        glide.Until = _timing.CurTime + CFBonusSystem.Round;
        glide.Direction = _transform.GetWorldRotation(user).ToWorldVec();
        var levels = kind == CFActivityKind.TripkeeGlide && _hands.CountFreeHands(glider) < 2 ? 1f : 0.5f;
        glide.Descent = levels / (float) CFBonusSystem.Round.TotalSeconds;
        Dirty(glider, glide);
        _ledges.ReleaseForGlide(glider);
        _levels.RefreshVelocityRaiseEvent((glider, z));
        return true;
    }

    [SubscribeLocalEvent]
    private void OnRefresh(Entity<CFGlidingComponent> ent, ref CFRefreshVelocityRaiseEvent args)
    {
        if (ent.Comp.Until > _timing.CurTime)
            args.Raise = true;
    }

    [SubscribeLocalEvent]
    private void OnVelocity(Entity<CFGlidingComponent> ent, ref CFGetZVelocityEvent args)
    {
        var z = args.Target.Comp;
        if (args.FrameTime <= 0 || ent.Comp.Until <= _timing.CurTime || z.Velocity >= -ent.Comp.Descent
            || z.LocalPosition <= z.CachedGroundHeight)
            return;

        // Z physics integrates this acceleration after gravity. Cap descent without adding lift.
        args.VelocityDelta += (-ent.Comp.Descent - z.Velocity) / args.FrameTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFGlidingComponent, CFZPhysicsComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var glide, out var z, out var body))
        {
            var flying = z.LocalPosition - z.CachedGroundHeight > 0.05f;
            if (glide.Until <= _timing.CurTime || z.Disabled || _mobs.IsIncapacitated(uid)
                || glide.Airborne && !flying)
            {
                if (glide.Airborne && !z.Disabled)
                    _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

                RemComp<CFGlidingComponent>(uid);
                _levels.RefreshVelocityRaiseEvent((uid, z));
                continue;
            }

            // Allow activation on a ledge, followed by a step into the opening.
            if (!flying)
                continue;

            glide.Airborne = true;
            _physics.SetLinearVelocity(uid, glide.Direction * (5f / (float) CFBonusSystem.Round.TotalSeconds), body: body);
        }
    }
}
