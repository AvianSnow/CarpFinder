// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using System.Numerics;
using Robust.Shared.Analyzers;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Combat;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Pulling;

public sealed partial class CFZLevelPullingSystem : EntitySystem
{
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private CFConditionSystem _conditions = default!;

    private EntityQuery<CFZLevelPullingTransitionComponent> _transitionQuery;
    private EntityQuery<CFZPhysicsComponent> _zPhysicsQuery;

    public override void Initialize()
    {
        base.Initialize();

        _transitionQuery = GetEntityQuery<CFZLevelPullingTransitionComponent>();
        _zPhysicsQuery = GetEntityQuery<CFZPhysicsComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        var query = EntityQueryEnumerator<CFZLevelPullingTransitionComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.NextTransition is null)
                continue;

            if (comp.TargetPuller is null)
                continue;

            if (comp.NextTransition < _timing.CurTime)
            {
                FinishTransition(uid, comp);
                continue;
            }

            // Walked towards where the puller crossed, by physics, so a wall in the way stops it: it used to be
            // set along a straight line, through anything (CarpFinder).
            var offset = comp.TargetPosition - _transform.GetWorldPosition(uid);
            var distance = offset.Length();
            var velocity = distance < 0.05f
                ? Vector2.Zero
                : offset / distance * MathF.Min(comp.TransitionSpeed, distance / MathF.Max(frameTime, 0.001f));
            _physics.SetLinearVelocity(uid, velocity);
        }
    }

    [SubscribeLocalEvent]
    private void OnPullerMove(Entity<ActivePullerComponent> ent, ref CFZLevelBeforeMapMoveEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (!TryComp<PullerComponent>(ent, out var puller) || puller.Pulling == null)
            return;

        var pulledEntity = puller.Pulling.Value;

        // Get the current position of the puller before transition
        var pullerPos = _transform.GetWorldPosition(ent);

        // Add transition component to the pulled entity
        var transComp = EnsureComp<CFZLevelPullingTransitionComponent>(pulledEntity);
        transComp.TargetPuller = ent;
        transComp.StartPosition = _transform.GetWorldPosition(pulledEntity);
        transComp.TargetPosition = pullerPos;  // Save puller's position at the moment of transition
        // The event already holds the level being moved to: adding the offset again aimed one level too far, and
        // the pull only came back if the walk timed out on the right map (CarpFinder).
        transComp.TargetZLevel = args.CurrentZLevel;
        transComp.WasGrabbed = _conditions.IsGrabbing(ent, pulledEntity);

        var distance = Vector2.Distance(transComp.StartPosition, transComp.TargetPosition);
        // Room to spare: a walk by physics can be slowed, where the old straight line never was.
        var duration = TimeSpan.FromSeconds(distance / transComp.TransitionSpeed * 2f + 0.5f);
        transComp.NextTransition = _timing.CurTime + duration;

        Dirty(pulledEntity, transComp);
    }

    [SubscribeLocalEvent]
    private void OnPulledEntityMove(Entity<CFZLevelPullingTransitionComponent> ent, ref CFZLevelMapMoveEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        // Check if the pulled entity reached the target z-level
        if (args.CurrentZLevel != ent.Comp.TargetZLevel)
            return;

        TryResumePulling(ent, ent.Comp);
    }

    private void FinishTransition(EntityUid uid, CFZLevelPullingTransitionComponent comp)
    {
        comp.NextTransition = null;
        Dirty(uid, comp);

        // If still transitioning and entity didn't move to target level, stop transition
        if (!Exists(uid) || !_transitionQuery.HasComp(uid))
            return;

        TryResumePulling(uid, comp);
    }

    /// <summary>
    /// Attempts to resume pulling after the transition is complete (either by time or z-level change).
    /// Removes the transition component whether pulling succeeds or not.
    /// </summary>
    private void TryResumePulling(EntityUid uid, CFZLevelPullingTransitionComponent comp)
    {
        // A mob with no player has no friction, so the walk would carry on forever.
        if (TryComp<PhysicsComponent>(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        var puller = comp.TargetPuller;
        if (puller is not { } p
            || !Exists(p)
            || Transform(uid).MapUid != Transform(p).MapUid
            || !_actionBlocker.CanInteract(p, uid))
        {
            RemComp<CFZLevelPullingTransitionComponent>(uid);
            return;
        }

        // The component is still on: the Grapple roll steps aside for a pull carried across a level.
        if (_pulling.TryStartPull(p, uid) && comp.WasGrabbed)
            _conditions.ApplyGrabbed(uid, p);

        RemComp<CFZLevelPullingTransitionComponent>(uid);
    }
}
