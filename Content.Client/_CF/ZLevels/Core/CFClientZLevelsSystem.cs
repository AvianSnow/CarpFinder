// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say. Heights are drawn eased
// (CFZHeightSmoothing) and only for bodies marked with CFZVisualHeightComponent, not every body every frame.

using System.Numerics;
using Content.Client.CF.ZLevels.Core.Overlays;
using Content.Client.Movement.Systems;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Camera;
using Content.Shared.StatusEffectNew.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client.CF.ZLevels.Core;

/// <summary>
/// Only process Eye offset and drawdepth on clientside
/// </summary>
public sealed partial class CFClientZLevelsSystem : CFSharedZLevelsSystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private EntityQuery<CFZVisualHeightComponent> _visualQuery = default!;
    [Dependency] private EntityQuery<CFZPredictedMotionComponent> _motionQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new CFZLevelBlurOverlay());
        _overlay.AddOverlay(new CFZLevelFogOverlay());
        _overlay.AddOverlay(new CFZLevelMistOverlay()); // CarpFinder: closes the view under the lowest level drawn
    }

    /// <summary>Keep the first open level in view when an airship settles. Looking up still uses the full range.</summary>
    public int LevelsAboveInView(Entity<TransformComponent> viewer, bool lookUp)
    {
        if (lookUp)
            return GetVisibleZLevelsAbove(viewer.Owner, viewer.Comp.MapUid);

        if (viewer.Comp.GridUid is not { } grid || !IsAirshipDeck(grid))
            return 0;

        return Math.Min(1, GetVisibleZLevelsAbove(viewer.Owner, viewer.Comp.MapUid));
    }

    private bool IsAirshipDeck(EntityUid grid)
    {
        if (HasComp<CFAirshipHelmComponent>(grid) || HasComp<CFAirshipClimbComponent>(grid))
            return true;

        // The helm can be on a different deck from the rider.
        if (TryGetGridNetwork(grid, out var network))
        {
            foreach (var member in network.Comp.Grids)
            {
                if (HasComp<CFAirshipHelmComponent>(member))
                    return true;
            }
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnEyeOffset(Entity<CFZPhysicsComponent> ent, ref GetEyeOffsetEvent args)
    {
        Angle rotation = _eye.CurrentEye.Rotation * -1;
        var localPosition = VisualHeight(ent, ent.Comp, Transform(ent), ZPhysicsQuery, _visualQuery);
        var offset = rotation.RotateVec(new Vector2(0, localPosition * ZLevelOffset));
        args.Offset += offset;

        if (_motionQuery.TryComp(ent, out var motion))
            args.Offset += motion.Shift;
    }

    /// <summary>
    /// CarpFinder: a height came from the server. A body off its floor is marked to be drawn, and the client's own
    /// body is woken when the server set it moving (a jump, a ladder, flight), so its height is predicted again.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnHeightState(Entity<CFZPhysicsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.LocalPosition != 0f)
            MarkVisual(ent);

        if (Simulated(ent) && (ent.Comp.Velocity != 0f || ent.Comp.LocalPosition != ent.Comp.CachedGroundHeight))
            WakeBody(ent.AsNullable());
    }

    /// <summary>CarpFinder: the client predicted a height for its own body.</summary>
    protected override void OnHeightStepped(Entity<CFZPhysicsComponent> ent)
    {
        if (ent.Comp.LocalPosition != 0f)
            MarkVisual(ent);
    }

    private void MarkVisual(Entity<CFZPhysicsComponent> ent)
    {
        if (_visualQuery.HasComp(ent))
            return;

        var visual = AddComp<CFZVisualHeightComponent>(ent);
        visual.VisualLevel = ent.Comp.CurrentZLevel;
    }

    /// <summary>
    /// The height a body is drawn at. A rider (parented onto another body with vertical physics) never steps its own
    /// height, so it follows the body it rides.
    /// </summary>
    internal static float VisualHeight(
        EntityUid uid,
        CFZPhysicsComponent zPhys,
        TransformComponent xform,
        EntityQuery<CFZPhysicsComponent> zPhysicsQuery,
        EntityQuery<CFZVisualHeightComponent> visualQuery)
    {
        if (xform.ParentUid != xform.MapUid && zPhysicsQuery.TryComp(xform.ParentUid, out var parentZPhys))
        {
            return visualQuery.TryComp(xform.ParentUid, out var parentVisual)
                ? parentVisual.VisualPosition
                : parentZPhys.LocalPosition;
        }

        return visualQuery.TryComp(uid, out var visual) ? visual.VisualPosition : zPhys.LocalPosition;
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFZPhysicsComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (sprite.SnapCardinals)
            return;

        ent.Comp.DrawDepthDefault = sprite.DrawDepth;
        ent.Comp.SpriteOffsetDefault = sprite.Offset;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<CFZLevelBlurOverlay>();
        _overlay.RemoveOverlay<CFZLevelFogOverlay>();
        _overlay.RemoveOverlay<CFZLevelMistOverlay>();
    }
}

/// <summary>
/// Pre-animation pass for Z-level visuals.
/// Runs its <see cref="FrameUpdate"/> BEFORE <see cref="AnimationPlayerSystem"/> every render frame,
/// resetting <see cref="SpriteComponent.Offset"/> to the entity's clean base (no Z).
/// This prevents Z from accumulating across frames when no animation writes to the offset
/// (e.g. entities that only animate scale, like SlimeIceBig).
/// </summary>
internal sealed partial class CFClientZLevelsPreAnimSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<CFZPredictedMotionComponent> _motionQuery = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysQuery = default!;
    [Dependency] private EntityQuery<CFZVisualHeightComponent> _visualQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<StatusEffectComponent> _statusQuery = default!;

    /// <summary>
    /// Per-frame scratch, rebuilt every <see cref="FrameUpdate"/>: entities whose Z visuals need touching this frame.
    /// Shared with <see cref="CFClientZLevelsPostAnimSystem"/> so both passes work on the same small set.
    /// </summary>
    internal readonly HashSet<EntityUid> ZVisualEntities = new();

    /// <summary>Riders to mark and settled bodies to unmark, applied after the marker query is walked.</summary>
    private readonly List<EntityUid> _toMark = new();
    private readonly List<EntityUid> _toUnmark = new();
    private readonly List<EntityUid> _toForget = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AnimationPlayerSystem));

        // CarpFinder: after the engine has moved bodies for this frame, and before the camera reads their heights.
        UpdatesAfter.Add(typeof(TransformSystem));
        UpdatesBefore.Add(typeof(ContentEyeSystem));
    }

    /// <summary>A body that went further than this in one tick was put there, and is not drawn on its way.</summary>
    private const float MaxStitchDistance = 2f;

    /// <summary>
    /// CarpFinder: moves the drawn height of a predicted body between its last tick and this one. Heights change once
    /// a tick and positions every frame, so on a ramp the camera lurched 30 times a second. It also carries the body
    /// across a change of parent, where the engine draws no movement at all.
    /// </summary>
    private CFZPredictedMotionComponent TrackPredicted(EntityUid uid, CFZPhysicsComponent zPhys, TransformComponent xform)
    {
        var height = zPhys.CurrentZLevel + zPhys.LocalPosition;
        if (!_motionQuery.TryComp(uid, out var motion) || motion.Tick != _timing.CurTick)
        {
            // Where the tick ends: while the engine moves a body, its local position is somewhere on the way.
            var end = xform.ActivelyLerping && xform.LerpParent == xform.ParentUid && xform.NextPosition is { } next
                ? next
                : xform.LocalPosition;
            var position = Vector2.Transform(end, _transform.GetWorldMatrix(xform.ParentUid));

            if (motion == null)
            {
                motion = AddComp<CFZPredictedMotionComponent>(uid);
                motion.To = position;
                motion.ToHeight = height;
                motion.Parent = xform.ParentUid;
                motion.Loose = CFSharedZLevelsSystem.IsLoose(xform);
            }

            motion.From = motion.To;
            motion.FromHeight = motion.ToHeight;
            motion.To = position;
            motion.ToHeight = height;
            motion.Tick = _timing.CurTick;

            var near = (motion.To - motion.From).LengthSquared() < MaxStitchDistance * MaxStitchDistance;
            if (!near || MathF.Abs(motion.ToHeight - motion.FromHeight) > 1f)
                motion.FromHeight = motion.ToHeight;

            // Only between grids and maps: getting into a chair or a closet is not a walk.
            var loose = CFSharedZLevelsSystem.IsLoose(xform);
            motion.Reparented = near && loose && motion.Loose && motion.Parent != xform.ParentUid;
            motion.Parent = xform.ParentUid;
            motion.Loose = loose;
        }

        var step = Math.Clamp((float) (_timing.TickRemainder / _timing.TickPeriod), 0f, 1f);
        motion.Height = MathHelper.Lerp(motion.FromHeight, motion.ToHeight, step) - zPhys.CurrentZLevel;
        motion.Shift = motion.Reparented
            ? Vector2.Lerp(motion.From, motion.To, step) - _transform.GetWorldPosition(xform)
            : Vector2.Zero;

        return motion;
    }

    /// <summary>
    /// The player's own body is tracked all the time, standing on its floor or not: the step onto a ramp needs to know
    /// where the one before it ended.
    /// </summary>
    private void TrackOwnBody()
    {
        if (_player.LocalEntity is not { } own ||
            !_zPhysQuery.TryComp(own, out var zPhys) ||
            !_xformQuery.TryComp(own, out var xform) ||
            !xform.ParentUid.IsValid() ||
            !_physicsQuery.TryComp(own, out var physics) ||
            !physics.Predict)
            return;

        var motion = TrackPredicted(own, zPhys, xform);
        if ((motion.Height != 0f || motion.Shift != Vector2.Zero) && !_visualQuery.HasComp(own))
            AddComp<CFZVisualHeightComponent>(own).VisualLevel = zPhys.CurrentZLevel;
    }

    public override void FrameUpdate(float frameTime)
    {
        ZVisualEntities.Clear();
        TrackOwnBody();

        // CarpFinder: ease each marked body's drawn height toward its networked one first, so riders read the eased
        // height of what they ride.
        var query = EntityQueryEnumerator<CFZVisualHeightComponent, CFZPhysicsComponent>();
        while (query.MoveNext(out var uid, out var visual, out var zPhys))
        {
            if (_physicsQuery.TryComp(uid, out var physics) && physics.Predict &&
                _xformQuery.TryComp(uid, out var predictedXform) && predictedXform.ParentUid.IsValid())
            {
                visual.VisualPosition = TrackPredicted(uid, zPhys, predictedXform).Height;
                visual.VisualLevel = zPhys.CurrentZLevel;
            }
            else
            {
                // Let go of by the player: from here on the server's height is eased.
                if (_motionQuery.HasComp(uid))
                    _toForget.Add(uid);

                if (visual.VisualLevel != zPhys.CurrentZLevel)
                {
                    visual.VisualPosition -= zPhys.CurrentZLevel - visual.VisualLevel;
                    visual.VisualLevel = zPhys.CurrentZLevel;
                }

                visual.VisualPosition = CFZHeightSmoothing.Step(visual.VisualPosition, zPhys.LocalPosition, frameTime);
            }

            ZVisualEntities.Add(uid);
        }

        // Phase 1 (per render frame): strip any Z left from last frame so the animation player
        // always starts from a Z-free base, and Phase 2 can add exactly one Z contribution.
        foreach (var uid in ZVisualEntities)
        {
            if (!_zPhysQuery.TryComp(uid, out var zPhys) ||
                !_xformQuery.TryComp(uid, out var xform))
                continue;

            var height = CFClientZLevelsSystem.VisualHeight(uid, zPhys, xform, _zPhysQuery, _visualQuery);

            if (_spriteQuery.TryComp(uid, out var sprite))
            {
                _sprite.SetOffset((uid, sprite), zPhys.SpriteOffsetDefault);
                _sprite.SetDrawDepth((uid, sprite), height > 0 ? (int)Shared.DrawDepth.DrawDepth.OverMobs : zPhys.DrawDepthDefault);
            }

            zPhys.VisualZApplied = height != 0f;

            // Riders follow this body's height; status effects drawn on it are offset by it.
            var zOffset = new Vector2(0, height * CFSharedZLevelsSystem.ZLevelOffset);
            var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (height != 0f && _zPhysQuery.HasComp(child) && !_visualQuery.HasComp(child))
                    _toMark.Add(child);

                if (_statusQuery.HasComp(child) && _spriteQuery.TryComp(child, out var childSprite))
                    _sprite.SetOffset((child, childSprite), zOffset);
            }

            if (height == 0f &&
                zPhys.LocalPosition == 0f &&
                _visualQuery.TryComp(uid, out var visual) &&
                visual.VisualPosition == 0f &&
                (!_motionQuery.TryComp(uid, out var motion) || motion.Shift == Vector2.Zero))
            {
                _toUnmark.Add(uid);
            }
        }

        foreach (var uid in _toMark)
        {
            if (!_visualQuery.HasComp(uid) && _zPhysQuery.TryComp(uid, out var zPhys))
                AddComp<CFZVisualHeightComponent>(uid).VisualLevel = zPhys.CurrentZLevel;
        }

        foreach (var uid in _toUnmark)
        {
            RemComp<CFZVisualHeightComponent>(uid);
            if (uid != _player.LocalEntity)
                RemComp<CFZPredictedMotionComponent>(uid);
        }

        foreach (var uid in _toForget)
        {
            RemComp<CFZPredictedMotionComponent>(uid);
        }

        _toMark.Clear();
        _toUnmark.Clear();
        _toForget.Clear();
    }
}

/// <summary>
/// Post-animation pass for Z-level visuals.
/// Runs its <see cref="FrameUpdate"/> AFTER <see cref="AnimationPlayerSystem"/> so that
/// whatever offset the animation player wrote to <see cref="SpriteComponent.Offset"/> this frame
/// (loop animation, one-shot swing, idle bob, etc.) is preserved, and the Z-height contribution
/// is simply added on top.  No animation code needs to know about Z levels.
/// </summary>
internal sealed partial class CFClientZLevelsPostAnimSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private CFClientZLevelsPreAnimSystem _preAnim = default!;
    [Dependency] private EntityQuery<CFZPredictedMotionComponent> _motionQuery = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysQuery = default!;
    [Dependency] private EntityQuery<CFZVisualHeightComponent> _visualQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        // Phase 2: add the Z-height contribution on top of the animation-player's output.
        // At this point sprite.Offset == animationValue (or SpriteOffsetDefault if no anim ran).
        // The offset is counter-rotated by the entity's world angle so it always points world-up,
        // preventing it from orbiting the pivot when the entity has angular velocity (e.g. shurikens).
        // Only the entities collected by the pre-anim pass can have a non-zero Z this frame.
        foreach (var uid in _preAnim.ZVisualEntities)
        {
            if (!_zPhysQuery.TryComp(uid, out var zPhys) ||
                !_spriteQuery.TryComp(uid, out var sprite) ||
                !_xformQuery.TryComp(uid, out var xform))
                continue;

            var localPosition = CFClientZLevelsSystem.VisualHeight(uid, zPhys, xform, _zPhysQuery, _visualQuery);

            var shift = _motionQuery.TryComp(uid, out var motion) ? motion.Shift : Vector2.Zero;

            if (localPosition == 0f && shift == Vector2.Zero)
                continue;

            var rawZ = new Vector2(0, localPosition * CFSharedZLevelsSystem.ZLevelOffset);
            Vector2 zOffset;
            if (sprite.NoRotation)
                zOffset = rawZ + _eye.CurrentEye.Rotation.RotateVec(shift); // the shift is in the world, the sprite on the screen
            else
                zOffset = new Angle(-_xform.GetWorldRotation(xform)).RotateVec(rawZ + shift);
            _sprite.SetOffset((uid, sprite), sprite.Offset + zOffset);
        }
    }
}
