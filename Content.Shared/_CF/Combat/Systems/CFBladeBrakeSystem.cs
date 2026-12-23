using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Wallmount;
using Content.Shared.CF.ZLevels;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>Blade Brake limits an incoming push, pull or Reposition before it starts.</summary>
public sealed partial class CFBladeBrakeSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CFChasmEdgeSystem _edge = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;

    private List<Entity<MapGridComponent>> _grids = new();

    public int Limit(EntityUid target, int feet)
    {
        if (!_net.IsServer || feet <= 0 || !TryComp(target, out CFCombatOptionsComponent? options)
            || !options.BladeBrake || !CFReactions.CanSpend(options, CFReactions.Granted)
            || !_mobs.IsAlive(target) || !_blocker.CanConsciouslyPerformAction(target)
            || _conditions.IsConfused(target) || _conditions.Has(target, CFConditionKind.Restrained)
            || !CanAnchor(target))
            return feet;

        // A failed manipulate check still costs the reaction.
        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(target, options);
        if (_conditions.DisruptsManipulation(target))
            return feet;

        _popup.PopupEntity(Loc.GetString(feet < 20 ? "cf-blade-brake-stop" : "cf-blade-brake-reduce"), target);
        return feet < 20 ? 0 : 5;
    }

    private bool CanAnchor(EntityUid target)
    {
        var reach = 0;
        foreach (var item in _hands.EnumerateHeld(target))
        {
            if (!HasComp<CFMeleeWeaponComponent>(item) || !TryComp(item, out CFWeaponComponent? weapon))
                continue;
            if ((weapon.Hands == CFWeaponHands.Two || HasComp<MeleeRequiresWieldComponent>(item))
                && CompOrNull<WieldableComponent>(item)?.Wielded != true)
                continue;

            reach = Math.Max(reach, _weapons.ReachFeet(item));
        }

        if (reach == 0)
            return false;

        var origin = _transform.GetMapCoordinates(target);
        var range = _sizes.Reach(target, reach);
        _grids.Clear();
        _map.FindGridsIntersecting(origin.MapId, Box2.CenteredAround(origin.Position, new Vector2(range * 2 + 2)),
            ref _grids, approx: true, includeMap: true);
        foreach (var grid in _grids)
        {
            var local = Vector2.Transform(origin.Position, _transform.GetInvWorldMatrix(grid));
            var underfoot = _map.WorldToTile(grid, grid.Comp, origin.Position);
            foreach (var tile in _map.GetLocalTilesIntersecting(grid, grid.Comp, new Circle(local, range + 0.5f)))
            {
                var index = tile.GridIndices;
                if (index != underfoot
                    && Vector2.DistanceSquared(local, _map.GridTileToLocal(grid, grid.Comp, index).Position) > range * range)
                    continue;

                if (_edge.Solid(grid, grid.Comp, index) && !_water.OpenWater(grid, grid.Comp, index))
                    return true;

                foreach (var anchored in _map.GetAnchoredEntities(grid, grid.Comp, index))
                {
                    if (CFWallmountSystem.IsWall(EntityManager, _tags, anchored))
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>A later push replaces any remaining impulse and its limit.</summary>
    public void TrackPush(EntityUid target, Vector2 direction, float distance, bool reduced)
    {
        if (!reduced)
        {
            RemComp<CFBrakedPushComponent>(target);
            return;
        }

        var push = EnsureComp<CFBrakedPushComponent>(target);
        push.Direction = direction;
        push.Start = _transform.GetMapCoordinates(target);
        push.Distance = distance;
        push.Expires = _timing.CurTime + TimeSpan.FromSeconds(0.25);
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        // Low friction can carry a reduced impulse beyond five feet. Preserve lateral motion.
        var query = EntityQueryEnumerator<CFBrakedPushComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var push, out var body))
        {
            var here = _transform.GetMapCoordinates(uid);
            var forward = Vector2.Dot(body.LinearVelocity, push.Direction);
            if (here.MapId != push.Start.MapId || forward <= 0)
            {
                RemCompDeferred<CFBrakedPushComponent>(uid);
                continue;
            }

            var left = push.Distance - Vector2.Dot(here.Position - push.Start.Position, push.Direction);
            if (left <= 0.001f || _timing.CurTime >= push.Expires)
            {
                _physics.SetLinearVelocity(uid, body.LinearVelocity - push.Direction * forward, body: body);
                RemCompDeferred<CFBrakedPushComponent>(uid);
            }
            else if (frameTime > 0 && forward * frameTime > left)
                _physics.SetLinearVelocity(uid, body.LinearVelocity - push.Direction * (forward - left / frameTime), body: body);
        }
    }
}

[RegisterComponent]
public sealed partial class CFBrakedPushComponent : Component
{
    public Vector2 Direction;
    public MapCoordinates Start;
    public float Distance;
    public TimeSpan Expires;
}
