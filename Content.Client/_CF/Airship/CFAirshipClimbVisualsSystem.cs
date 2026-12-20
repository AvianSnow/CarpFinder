using Content.Shared.CF.Airship;
using System.Numerics;
using Content.Client.CF.ZLevels.Core;
using Content.Client.Movement.Systems;
using Content.Shared.CF;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Camera;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client.CF.Airship;

/// <summary>
/// Draws a climbing airship scaled (<see cref="CFAirshipClimbScale"/>): every sprite aboard is scaled and pushed out
/// from the ship's middle so it keeps its place on the drawn deck, the camera of a player aboard gets the same push,
/// and <see cref="CFAirshipClimbFloorOverlay"/> draws the floor. Only how it looks: positions and collision are
/// untouched. This is the apply pass, run after the z-level height is added; <see cref="CFAirshipClimbStripSystem"/>
/// takes it all back before the next frame's animations, so nothing adds up.
/// </summary>
public sealed partial class CFAirshipClimbVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private readonly List<EntityUid> _stack = new();
    private readonly List<EntityUid> _gone = new();

    /// <summary>The player's setting, <see cref="CFCVars.AirshipShrinkInPlace"/>.</summary>
    private bool _shrinkInPlace;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(CFClientZLevelsPostAnimSystem));
        // The camera reads the push: it must be there before the eye offset is worked out this frame.
        UpdatesBefore.Add(typeof(ContentEyeSystem));
        Subs.CVar(_cfg, CFCVars.AirshipShrinkInPlace, value => _shrinkInPlace = value, true);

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

    /// <summary>How large the ship is drawn now, 1 when it is not climbing.</summary>
    public float FactorOf(CFAirshipClimbComponent climb)
    {
        if (climb.PilotControlled)
            return CFAirshipClimbScale.Factor(1, ProgressOf(climb));

        return CFAirshipClimbScale.Factor(climb.Offset, ProgressOf(climb),
            ShrinksInPlace(climb));
    }

    private float ProgressOf(CFAirshipClimbComponent climb)
    {
        return climb.PilotControlled ? Math.Clamp(climb.Progress, 0f, 1f) :
            CFAirshipClimbScale.Progress(_timing.CurTime, climb);
    }

    public float VerticalOffsetOf(CFAirshipClimbComponent climb)
    {
        var progress = ProgressOf(climb);
        return (climb.PilotControlled ? progress : climb.Offset > 0 ? progress : 1f - progress)
               * CFSharedZLevelsSystem.ZLevelOffset;
    }

    /// <summary>
    /// Whether climbing ships have their real floor painted over with what lies under it, so a ship drawn larger shows
    /// none of it in its notches and one drawn smaller none round it. Part of the same setting: it costs a screen copy.
    /// </summary>
    public bool CoversFloors => _shrinkInPlace;

    /// <summary>Whether this ship is drawn below its own size, its real floor covered by what lies under it.</summary>
    public bool ShrinksInPlace(CFAirshipClimbComponent climb)
    {
        return _shrinkInPlace && climb.Offset < 0;
    }

    public override void FrameUpdate(float frameTime)
    {
        var ships = EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (ships.MoveNext(out var ship, out var climb, out var grid, out var shipXform))
        {
            var factor = FactorOf(climb);
            var verticalOffset = VerticalOffsetOf(climb);
            if (factor == 1f && verticalOffset == 0f)
                continue;

            var centre = Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(shipXform));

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

                Apply((uid, sprite, xform), centre, factor, verticalOffset);
            }
        }

        // What no climbing ship reached this frame (the climb is over, it walked off) was put back by the strip pass.
        var markers = EntityQueryEnumerator<CFAirshipClimbScaledComponent>();
        while (markers.MoveNext(out var uid, out var scaled))
        {
            if (!scaled.Applied)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            RemComp<CFAirshipClimbScaledComponent>(uid);
        }

        _gone.Clear();
    }

    private void Apply(Entity<SpriteComponent, TransformComponent> ent, Vector2 centre, float factor, float verticalOffset)
    {
        // The strip pass has already put back the sprite's own values, so what it holds now is its base.
        var scaled = EnsureComp<CFAirshipClimbScaledComponent>(ent);
        var (worldPos, worldRot) = _transform.GetWorldPositionRotation(ent.Comp2);
        var worldPush = (worldPos - centre) * (factor - 1f) + new Vector2(0f, verticalOffset);
        var pushed = CFAirshipSpritePush.Local(worldPush, worldRot, _eye.CurrentEye.Rotation, ent.Comp1.NoRotation,
            ent.Comp1.SnapCardinals);

        scaled.BaseScale = ent.Comp1.Scale;
        scaled.BaseOffset = ent.Comp1.Offset;
        scaled.WrittenScale = scaled.BaseScale * factor;
        scaled.WrittenOffset = scaled.BaseOffset + pushed;
        scaled.WorldPush = worldPush;
        scaled.Factor = factor;
        scaled.Applied = true;

        _sprite.SetOffset((ent, ent.Comp1), scaled.WrittenOffset);
        _sprite.SetScale((ent, ent.Comp1), scaled.WrittenScale);
    }

    /// <summary>
    /// The camera of a player aboard follows their body to where it is drawn, so it stays centred. An eye's offset is
    /// in world space, as the push is.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnEyeOffset(Entity<CFAirshipClimbScaledComponent> ent, ref GetEyeOffsetEvent args)
    {
        args.Offset += ent.Comp.WorldPush;
    }
}

/// <summary>
/// The strip pass of <see cref="CFAirshipClimbVisualsSystem"/>: before the animations and the z-level passes run, each
/// sprite it changed last frame gets back its own scale and offset. A value something else set in between (a body's
/// size, a thrown item landing) is kept as the sprite's own instead. The marker stays; the apply pass takes it off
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
        var query = EntityQueryEnumerator<CFAirshipClimbScaledComponent>();
        while (query.MoveNext(out var uid, out var scaled))
        {
            if (scaled.Applied && _spriteQuery.TryComp(uid, out var sprite))
            {
                if (sprite.Scale == scaled.WrittenScale)
                    _sprite.SetScale((uid, sprite), scaled.BaseScale);

                if (sprite.Offset == scaled.WrittenOffset)
                    _sprite.SetOffset((uid, sprite), scaled.BaseOffset);
            }

            scaled.Applied = false;
        }
    }
}
