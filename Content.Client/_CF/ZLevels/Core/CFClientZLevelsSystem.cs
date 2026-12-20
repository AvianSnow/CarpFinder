// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say. Heights are drawn eased
// (CFZHeightSmoothing) and only for bodies marked with CFZVisualHeightComponent, not every body every frame.

using System.Numerics;
using Content.Client.CF.ZLevels.Core.Overlays;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Camera;
using Content.Shared.StatusEffectNew.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.Client.CF.ZLevels.Core;

/// <summary>
/// Only process Eye offset and drawdepth on clientside
/// </summary>
public sealed partial class CFClientZLevelsSystem : CFSharedZLevelsSystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private EntityQuery<CFZVisualHeightComponent> _visualQuery = default!;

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
    [Dependency] private SpriteSystem _sprite = default!;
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

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AnimationPlayerSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        ZVisualEntities.Clear();

        // CarpFinder: ease each marked body's drawn height toward its networked one first, so riders read the eased
        // height of what they ride.
        var query = EntityQueryEnumerator<CFZVisualHeightComponent, CFZPhysicsComponent>();
        while (query.MoveNext(out var uid, out var visual, out var zPhys))
        {
            if (_physicsQuery.TryComp(uid, out var physics) && physics.Predict)
            {
                visual.VisualPosition = zPhys.LocalPosition;
                visual.VisualLevel = zPhys.CurrentZLevel;
            }
            else
            {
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
                visual.VisualPosition == 0f)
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
        }

        _toMark.Clear();
        _toUnmark.Clear();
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
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private CFClientZLevelsPreAnimSystem _preAnim = default!;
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

            if (localPosition == 0f)
                continue;

            var rawZ = new Vector2(0, localPosition * CFSharedZLevelsSystem.ZLevelOffset);
            Vector2 zOffset;
            if (sprite.NoRotation)
                zOffset = rawZ;
            else
                zOffset = new Angle(-_xform.GetWorldRotation(xform)).RotateVec(rawZ);
            _sprite.SetOffset((uid, sprite), sprite.Offset + zOffset);
        }
    }
}
