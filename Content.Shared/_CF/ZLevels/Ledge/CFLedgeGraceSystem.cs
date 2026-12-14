using System.Numerics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// A creature that comes over an opening with a level below it does not drop at once: for <see cref="Grace"/> its
/// z-gravity is off, so it stays at floor height and can jump the gap, Leap across or step back. Then it spends its
/// reaction on Grab an Edge, a Reflex save against <see cref="GrabDc"/> to be pulled onto floor within reach, as over
/// the void (<see cref="CFVoidSystem"/>), and failing that it falls a level as before. A creature that cannot act gets
/// no grace, and one that drops during it falls then. Items fall at once. A creature with the Flying trait never falls
/// through an opening. Asked for by the user, 12 December 2026. A creature with a fly Speed or flying movement is
/// to get a longer grace once those exist (roadmap 2.7).
/// </summary>
public sealed partial class CFLedgeGraceSystem : EntitySystem
{
    /// <summary>
    /// How long a creature hangs over an opening. One second, the user's choice on 12 December 2026, cut from two.
    /// Later: a creature with a fly Speed or flying movement will get longer than this (roadmap 2.7).
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);
    public const int GrabDc = 10;
    public const float LeapFeet = 10;

    private static readonly ProtoId<CFTraitPrototype> Flying = "Flying";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private CFVoidSystem _void = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<CFZPhysicsComponent> _zPhysicsQuery = default!;
    [Dependency] private EntityQuery<CFLedgeGraceComponent> _graceQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    [SubscribeLocalEvent]
    private void OnTileEntered(Entity<MobStateComponent> ent, ref CFZTileEnteredEvent args)
    {
        if (!_zPhysicsQuery.TryComp(ent, out var z))
            return;

        // A client only predicts its own bodies; the server's state brings the marker for the rest.
        if (_net.IsClient && (!_physicsQuery.TryComp(ent, out var physics) || !physics.Predict))
            return;

        if (!OverOpening(z))
        {
            if (_graceQuery.HasComp(ent))
                Release(ent);

            return;
        }

        if (_graceQuery.HasComp(ent) || _mobState.IsIncapacitated(ent, ent.Comp))
            return;

        // CarpFinder: a companion dropping down a hole after its master means to fall, so it neither teeters nor grabs.
        if (HasComp<CFDropOnPurposeComponent>(ent))
            return;
        // CarpFinder end

        var grace = EnsureComp<CFLedgeGraceComponent>(ent);
        grace.Ends = _timing.CurTime + Grace;
        grace.Forever = TryComp<CFTraitComponent>(ent, out var traits) && traits.HasTrait(Flying);
        Dirty(ent, grace);
        _zLevels.UpdateGravityState((ent, z));

        if (_net.IsServer && !grace.Forever)
            _popup.PopupEntity(Loc.GetString("cf-ledge-teeter"), ent, ent, PopupType.LargeCaution);
    }

    [SubscribeLocalEvent]
    private void OnCheckGravity(Entity<CFLedgeGraceComponent> ent, ref CFCheckGravityEvent args)
    {
        if (!ent.Comp.Expired)
            args.Gravity = 0f;
    }

    /// <summary>Whether a body is over an opening with floor a level or more below it: what it would fall into.</summary>
    private static bool OverOpening(CFZPhysicsComponent z)
    {
        return z is { Fallable: true, VelocityGravity: true } && z.CachedGroundHeight < -0.01f;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Rolls are the server's: the client hears the result through the networked fields.
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFLedgeGraceComponent, CFZPhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grace, out var z, out var xform))
        {
            if (grace.Expired || grace.Forever)
                continue;

            if (_mobState.IsIncapacitated(uid))
            {
                Expire((uid, grace), z);
                continue;
            }

            // Thrown or leaping: it grabs or falls where it comes down.
            if (now < grace.Ends || z.Disabled)
                continue;

            if (!GrabAnEdge((uid, grace), xform))
                Expire((uid, grace), z);
        }
    }

    /// <summary>Grab an Edge: its reaction and a Reflex save, onto floor within reach.</summary>
    private bool GrabAnEdge(Entity<CFLedgeGraceComponent> ent, TransformComponent xform)
    {
        var uid = ent.Owner;
        var feet = LeapFeet + (CompOrNull<CFSafeFallComponent>(uid)?.GlideFeet ?? 0);
        if (_void.FindLedge(uid, xform, feet) is not { } ledge)
            return false;

        if (!_void.TrySpendReaction(uid))
        {
            _popup.PopupEntity(Loc.GetString("cf-chasm-no-reaction"), uid, uid, PopupType.MediumCaution);
            return false;
        }

        var degree = _conditions.RollDefense(uid, CFDefenseType.Reflex, GrabDc, out var total);
        if (degree < CFDegree.Success)
        {
            _popup.PopupEntity(Loc.GetString("cf-chasm-grab-failed", ("total", total), ("dc", GrabDc)), uid, uid,
                PopupType.MediumCaution);
            return false;
        }

        _transform.SetCoordinates(uid, ledge);
        if (_physicsQuery.TryComp(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        _popup.PopupEntity(
            Loc.GetString("cf-chasm-grab", ("total", total), ("dc", GrabDc)),
            Loc.GetString("cf-chasm-grab-others", ("name", Identity.Entity(uid, EntityManager))),
            uid,
            uid,
            PopupType.Medium);
        Release(uid);
        return true;
    }

    /// <summary>The grace is over: gravity comes back and it falls.</summary>
    private void Expire(Entity<CFLedgeGraceComponent> ent, CFZPhysicsComponent z)
    {
        ent.Comp.Expired = true;
        Dirty(ent);
        _zLevels.UpdateGravityState((ent, z));
    }

    /// <summary>Over floor again: the marker goes and gravity is as it was.</summary>
    private void Release(EntityUid uid)
    {
        if (!_graceQuery.TryComp(uid, out var grace))
            return;

        grace.Expired = true;
        RemComp<CFLedgeGraceComponent>(uid);
        _zLevels.UpdateGravityState(uid);
    }
}
