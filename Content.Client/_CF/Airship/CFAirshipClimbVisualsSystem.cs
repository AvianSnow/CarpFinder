using Content.Shared.CF.Airship;
using System.Numerics;
using Content.Client.CF.ZLevels.Core;
using Content.Client.Movement.Systems;
using Content.Shared.Camera;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client.CF.Airship;

/// <summary>
/// Translates sprites and the rider's eye together for timed climbs on a regular map.
/// The viewport handles pilot-controlled flight, including the floor and everyone aboard.
/// </summary>
public sealed partial class CFAirshipClimbVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private readonly List<EntityUid> _stack = new();
    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(CFClientZLevelsPostAnimSystem));
        // The camera reads the push: it must be there before the eye offset is worked out this frame.
        UpdatesBefore.Add(typeof(ContentEyeSystem));

        var capture = new CFAirshipClimbCaptureOverlay();
        _overlays.AddOverlay(capture);
        _overlays.AddOverlay(new CFAirshipClimbFloorOverlay(capture));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<CFAirshipClimbFloorOverlay>();
        _overlays.RemoveOverlay<CFAirshipClimbCaptureOverlay>();
    }

    public Vector2 DeckOffset(CFAirshipClimbComponent climb)
    {
        var height = CFAirshipClimbProjection.DeckHeight(_timing.CurTime, climb);
        return height == 0f ? Vector2.Zero : CFAirshipClimbProjection.LevelShift(_eye.CurrentEye.Rotation, height);
    }

    /// <summary>Whether a timed climb draws this ship's deck away from where it is.</summary>
    public bool IsDisplaced(EntityUid ship)
    {
        return TryComp(ship, out CFAirshipClimbComponent? climb) && DeckOffset(climb) != Vector2.Zero;
    }

    public override void FrameUpdate(float frameTime)
    {
        var ships = EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (ships.MoveNext(out var ship, out var climb, out _, out _))
        {
            var offset = DeckOffset(climb);
            if (offset == Vector2.Zero)
                continue;

            _stack.Clear();
            _stack.Add(ship);
            while (_stack.Count > 0)
            {
                var uid = _stack[^1];
                _stack.RemoveAt(_stack.Count - 1);

                if (!_xformQuery.TryComp(uid, out var xform))
                    continue;

                var children = xform.ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    // Held, worn and stored things are drawn as part of what holds them, if at all.
                    if (_metaQuery.TryComp(child, out var meta) && (meta.Flags & MetaDataFlags.InContainer) != 0)
                        continue;

                    _stack.Add(child);
                }

                if (uid == ship || !_spriteQuery.TryComp(uid, out var sprite))
                    continue;

                Apply((uid, sprite, xform), offset);
            }
        }

        // What no climbing ship reached this frame (the climb is over, it walked off) was put back by the strip pass.
        var markers = EntityQueryEnumerator<CFAirshipClimbOffsetComponent>();
        while (markers.MoveNext(out var uid, out var marker))
        {
            if (!marker.Applied)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            RemComp<CFAirshipClimbOffsetComponent>(uid);
        }

        _gone.Clear();
    }

    private void Apply(Entity<SpriteComponent, TransformComponent> ent, Vector2 worldPush)
    {
        // The strip pass has already put back the sprite's own values, so what it holds now is its base.
        var marker = EnsureComp<CFAirshipClimbOffsetComponent>(ent);
        var worldRot = _transform.GetWorldRotation(ent.Comp2);
        var pushed = CFAirshipSpritePush.Local(worldPush, worldRot, _eye.CurrentEye.Rotation, ent.Comp1.NoRotation,
            ent.Comp1.SnapCardinals);

        marker.BaseOffset = ent.Comp1.Offset;
        marker.WrittenOffset = marker.BaseOffset + pushed;
        marker.WorldPush = worldPush;
        marker.Applied = true;

        _sprite.SetOffset((ent, ent.Comp1), marker.WrittenOffset);
    }

    /// <summary>
    /// The camera of a player aboard follows their body to where it is drawn, so it stays centred. An eye's offset is
    /// in world space, as the push is.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnEyeOffset(Entity<CFAirshipClimbOffsetComponent> ent, ref GetEyeOffsetEvent args)
    {
        args.Offset += ent.Comp.WorldPush;
    }
}

/// <summary>
/// The strip pass of <see cref="CFAirshipClimbVisualsSystem"/>: before the animations and the z-level passes run, each
/// sprite it changed last frame gets back its own offset. A value something else set in between (a thrown
/// item landing) is kept as the sprite's own instead. The marker stays; the apply pass takes it off
/// what it no longer reaches.
/// </summary>
public sealed partial class CFAirshipClimbStripSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AnimationPlayerSystem));
        UpdatesBefore.Add(typeof(CFClientZLevelsPreAnimSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<CFAirshipClimbOffsetComponent>();
        while (query.MoveNext(out var uid, out var marker))
        {
            if (marker.Applied && _spriteQuery.TryComp(uid, out var sprite) && sprite.Offset == marker.WrittenOffset)
                _sprite.SetOffset((uid, sprite), marker.BaseOffset);

            marker.Applied = false;
        }
    }
}
