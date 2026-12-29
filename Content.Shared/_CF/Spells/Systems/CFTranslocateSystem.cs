using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Surfaces;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Spells;

/// <summary>On an action aimed at a point: its user is there at once (Charlatan's Cape).</summary>
[RegisterComponent]
public sealed partial class CFTranslocateComponent : Component
{
    [DataField]
    public int RangeFeet = 120;

    /// <summary>A gas left on the tile departed from and on the one arrived at.</summary>
    [DataField]
    public ProtoId<CFSurfaceGasPrototype>? Gas;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/smoke.ogg");
}

public sealed partial class CFTranslocateEvent : WorldTargetActionEvent;

/// <summary>
/// A short teleport: to open floor on the same level that the user can see, with nothing solid between and nobody
/// standing there. A spot that will not do leaves the action unused, so it costs nothing.
/// </summary>
public sealed partial class CFTranslocateSystem : EntitySystem
{
    /// <summary>Someone's centre within this many tiles of a spot fills it.</summary>
    private const float Taken = 0.45f;

    [Dependency] private INetManager _net = default!;
    [Dependency] private CFMirrorSystem _mirrors = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSpatialQuerySystem _near = default!;
    [Dependency] private CFSurfaceReactionSystem _gases = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<Entity<MobStateComponent>> _there = new();

    [SubscribeLocalEvent]
    private void OnAction(Entity<CFTranslocateComponent> ent, ref CFTranslocateEvent args)
    {
        if (args.Handled || !_net.IsServer)
            return;

        args.Handled = TryGo(args.Performer, args.Target, ent.Comp);
        if (!args.Handled)
            _popup.PopupEntity(Loc.GetString("cf-translocate-cannot"), args.Performer, args.Performer);
    }

    public bool TryGo(EntityUid user, EntityCoordinates at, CFTranslocateComponent how)
    {
        var tiles = how.RangeFeet / CFMelee.FeetPerTile;
        var from = _transform.GetMapCoordinates(user);
        var aimed = _transform.ToMapCoordinates(at);
        if (from.MapId != aimed.MapId || !_maps.TryFindGridAt(aimed, out var gridUid, out var grid))
            return false;

        // The middle of the tile, so nobody ends up partly in a wall.
        var spot = _maps.GridTileToLocal(gridUid, grid, _maps.WorldToTile(gridUid, grid, aimed.Position));
        var to = _transform.ToMapCoordinates(spot);
        if ((to.Position - from.Position).Length() > tiles + 0.5f || !_mirrors.CanStand(user, spot, tiles + 1f))
            return false;

        _there.Clear();
        _near.GetEntitiesInRadius(to, Taken, _there);
        foreach (var other in _there)
        {
            if (other.Owner != user)
                return false;
        }

        // It leaves behind whoever holds it and whatever it holds on to.
        _conditions.ReleaseGrab(user);
        if (TryComp(user, out PullableComponent? pulled) && pulled.BeingPulled)
            _pulling.TryStopPull(user, pulled);

        if (TryComp(user, out PullerComponent? puller) && puller.Pulling is { } held && TryComp(held, out PullableComponent? pullable))
        {
            _conditions.ReleaseGrab(held);
            _pulling.TryStopPull(held, pullable);
        }

        var left = Transform(user).Coordinates;
        Puff(left, how);
        _transform.SetCoordinates(user, spot);
        if (TryComp(user, out PhysicsComponent? body))
            _physics.SetLinearVelocity(user, Vector2.Zero, body: body);

        Puff(spot, how);
        return true;
    }

    private void Puff(EntityCoordinates at, CFTranslocateComponent how)
    {
        _audio.PlayPvs(how.Sound, at);
        var map = _transform.ToMapCoordinates(at);
        if (how.Gas is { } gas && _maps.TryFindGridAt(map, out var gridUid, out var grid))
            _gases.Release((gridUid, grid), _maps.WorldToTile(gridUid, grid, map.Position), gas);
    }
}
