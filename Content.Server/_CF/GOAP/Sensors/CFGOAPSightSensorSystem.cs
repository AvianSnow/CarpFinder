using Content.Shared.CF.Algorithms;
using System.Numerics;
using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Society;
using Content.Server.CF.GOAP.Steering;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Companions;
using Content.Server.CF.GOAP.Influence;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Sensors;

/// <summary>
/// What it can see. This runs before the other sensors, because it decides who the creature is after and they
/// read that.
/// </summary>
public sealed partial class CFGOAPSightSensorSystem : EntitySystem
{
    private const float SightTiles = 12f;

    [Dependency] private CFSizeSystem _sizes = default!;

    /// <summary>How close someone has to come before a creature sent against something turns to fight them.</summary>
    private const float SiegeEngageTiles = 2.5f;

    /// <summary>A creature it gave up on is fought again once it comes this close to the companion's master, in tiles.</summary>
    private const float GivenUpMasterTiles = 2f;

    /// <summary>A target last seen this close to a way's entry, in tiles, went that way when it left the level.</summary>
    private const float TookWayTiles = 2.5f;

    /// <summary>The creature a companion's master pointed at beats any score tactics give, while it can be seen.</summary>
    private const float PointedScore = 1_000_000f;

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    private readonly CFBufferPool<Entity<MobStateComponent>> _creatures = new();
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFGOAPEncounterSystem _encounters = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;
    [Dependency] private CFGOAPInfluenceMapSystem _influence = default!;
    [Dependency] private Content.Shared.CF.Classes.CFTauntSystem _taunts = default!;
    [Dependency] private CFGOAPLairSensorSystem _lair = default!;
    [Dependency] private CFGOAPLevelWaySystem _levelWays = default!;
    [Dependency] private Content.Server.CF.Companions.CFCompanionSystem _companions = default!;

    [SubscribeLocalEvent]
    private void OnSense(ref CFGOAPSenseEvent args)
    {
        var uid = args.Creature.Owner;

        // Called back by its master, it comes straight back and leaves every fight alone until it is there.
        // A peaceful one, such as a familiar, never has an enemy at all.
        if (TryComp(uid, out CFCompanionComponent? companion) && (companion.Recalled || companion.Peaceful))
        {
            args.Creature.Comp.Target = null;
            args.Creature.Comp.Lkp = null;
            return;
        }

        if (!TryFindBestEnemy(args.Creature, args.Here, out var seen) && !TryGetFelt(uid, out seen))
        {
            TrackUpOrDown(args.Creature, args.Here);
            if (Besiege(args.Creature))
                return;

            ForgetIfAtPeace(args.Creature);
            return;
        }

        // Sent against something, it heads there and only stops for whoever gets in its way.
        if (seen != CompOrNull<CFGOAPSiegeComponent>(uid)?.Target
            && (_transform.GetMapCoordinates(seen).Position - args.Here.Position).Length() > SiegeEngageTiles
            && Besiege(args.Creature))
        {
            return;
        }

        seen = PackTarget(uid, seen);
        Follow(args.Creature, seen);
        args.Facts |= CFGOAPFact.TargetVisible;

        if (InReach(uid, seen, args.Here.Position))
            args.Facts |= CFGOAPFact.TargetInReach;
    }

    /// <summary>
    /// Whether it could swing at the target from where it stands. Glass lets it see the target without being able to
    /// touch it. A table is no such thing: a swing goes over it.
    /// </summary>
    public bool InReach(EntityUid uid, EntityUid target, Vector2 here)
    {
        if (TryComp(uid, out CFFormationComponent? formation))
            return EntityManager.System<CFFormationSystem>().CanReach((uid, formation), target);

        // Close only as far as the best legal Strike requires. Flanking still uses body reach.
        var feet = CFFlanking.DefaultReachFeet;
        if (TryComp(uid, out CFMonsterAttacksComponent? attacks) && attacks.Attacks.Count > 0)
        {
            var system = EntityManager.System<CFMonsterAttackSystem>();
            var selected = attacks.Attacks[system.Best((uid, attacks), target)];
            feet = system.ReachFeet(selected);
        }

        var reach = _sizes.ReachTo(uid, target, feet);
        return (_transform.GetMapCoordinates(target).Position - here).LengthSquared() <= reach * reach
               && _interaction.InRangeUnobstructed(uid, target, reach);
    }

    /// <summary>Makes this the creature it is after, and starts a new search from where it is now.</summary>
    public void Follow(Entity<CFGOAPComponent> ent, EntityUid target)
    {
        ent.Comp.Target = target;
        ent.Comp.NodesChecked = 0;
        ent.Comp.Lkp = _transform.GetMapCoordinates(target);
        ent.Comp.LkpReached = false;
        ent.Comp.LkpHeading = CompOrNull<PhysicsComponent>(target)?.LinearVelocity ?? Vector2.Zero;
    }

    /// <summary>
    /// Its target has left its level, last seen beside a way up or down toward the level it is on now: it saw where
    /// they went, as a player watching them climb would, so it looks next at the far end of that way. It never reads
    /// where the target really is.
    /// </summary>
    private void TrackUpOrDown(Entity<CFGOAPComponent> ent, MapCoordinates here)
    {
        if (ent.Comp.Target is not { } target
            || TerminatingOrDeleted(target)
            || ent.Comp.Lkp is not { } lkp
            || lkp.MapId != here.MapId)
            return;

        var there = Transform(target).MapID;
        if (there == here.MapId || !_levelWays.TryGetOffset(here.MapId, there, out var offset) || Math.Abs(offset) != 1)
            return;

        var ways = new List<CFGOAPLevelWay>();
        _levelWays.CollectWays(ent, HasComp<CFCompanionComponent>(ent), ways);
        CFGOAPLevelWay? best = null;
        var bestDistance = TookWayTiles;
        foreach (var way in ways)
        {
            var distance = Vector2.Distance(way.Entry, lkp.Position);
            if (Math.Sign(way.Offset) != Math.Sign(offset) || distance > bestDistance)
                continue;

            best = way;
            bestDistance = distance;
        }

        if (best is not { } taken)
            return;

        ent.Comp.Lkp = new MapCoordinates(taken.Exit, taken.To);
        ent.Comp.LkpReached = false;
    }

    /// <summary>An enemy its rays touched, which they only do in plain view.</summary>
    private bool TryGetFelt(EntityUid uid, out EntityUid felt)
    {
        felt = CompOrNull<CFGOAPSteeringComponent>(uid)?.Felt ?? default;
        return felt.IsValid() && !TerminatingOrDeleted(felt) && !_tribes.Ignores(uid, felt)
               && _factions.CanHunt(uid, felt) && !_lair.IsGivenUp(uid, felt) && _influence.CanLocate(uid, felt);
    }

    /// <summary>A creature its tribe has made peace with is not hunted or looked for any more.</summary>
    private void ForgetIfAtPeace(Entity<CFGOAPComponent> ent)
    {
        if (ent.Comp.Target is not { } target || !_tribes.Ignores(ent, target))
            return;

        ent.Comp.Target = null;
        ent.Comp.Lkp = null;
    }

    /// <summary>
    /// The enemy it can really see that its tactics rate highest. An undetected creature is not seen, however close it
    /// is. Sight is checked last, because it costs the most and most enemies are already ruled out by then.
    /// </summary>
    private bool TryFindBestEnemy(Entity<CFGOAPComponent> ent, MapCoordinates here, out EntityUid target)
    {
        target = default;
        var uid = ent.Owner;
        var best = float.MinValue;
        var companion = CompOrNull<CFCompanionComponent>(uid);
        var siege = CompOrNull<CFGOAPSiegeComponent>(uid);
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(here, SightTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var mob in near.List)
        {
            if (mob.Owner == uid
                || !_mobState.IsAlive(mob)
                || !_factions.CanHunt(uid, mob)
                || _tribes.Ignores(uid, mob)
                || !_influence.CanLocate(uid, mob))
                continue;

            // A companion goes for real enemies by itself, and for anything else only when its master points at it.
            var pointedAt = companion != null && mob.Owner == companion.Target;

            // A creature it gave up chasing is left alone for a while, unless it comes within reach or at its master,
            // or its master sends it there again.
            if (!pointedAt && _lair.IsGivenUp(uid, mob) && !InReach(uid, mob, here.Position)
                && !NearMaster(companion, mob, GivenUpMasterTiles))
                continue;

            // A companion on guard only fights what comes close to its master or itself. An order is still an order.
            if (companion != null && !pointedAt && !NearGuarded(uid, companion, mob, here))
                continue;

            var distance = (_transform.GetMapCoordinates(mob).Position - here.Position).Length();
            var score = pointedAt ? PointedScore : _tactics.ScoreTarget(ent, mob, distance);

            // A Guardian's Taunt draws the mob to the Guardian, as the rules say even a mindless creature is drawn.
            if (!pointedAt && _taunts.IsTauntedBy(uid, mob))
                score = PointedScore;

            // What it was sent against comes before anyone else.
            if (siege != null && mob.Owner == siege.Target)
                score = PointedScore * 2f;

            if (score <= best || !_examine.InRangeUnOccluded(uid, mob, SightTiles))
                continue;

            best = score;
            target = mob;
        }

        return best > float.MinValue;
    }

    private bool NearGuarded(EntityUid uid, CFCompanionComponent companion, EntityUid mob, MapCoordinates here)
    {
        var guard = _companions.GuardTiles(companion);
        if (guard <= 0f)
            return true;

        if ((_transform.GetMapCoordinates(mob).Position - here.Position).Length() <= guard)
            return true;

        return NearMaster(companion, mob, guard);
    }

    /// <summary>Whether the creature stands within this many tiles of the companion's master. False with no master.</summary>
    private bool NearMaster(CFCompanionComponent? companion, EntityUid mob, float tiles)
    {
        if (companion == null || !Exists(companion.Summoner))
            return false;

        var master = _transform.GetMapCoordinates(companion.Summoner);
        var position = _transform.GetMapCoordinates(mob);
        return master.MapId == position.MapId && (position.Position - master.Position).Length() <= tiles;
    }

    /// <summary>
    /// A creature sent against something it cannot see heads for where that thing stands, as an encounter's order
    /// sends it. False when it was sent against nothing, or the thing is gone.
    /// </summary>
    private bool Besiege(Entity<CFGOAPComponent> ent)
    {
        if (!TryComp(ent, out CFGOAPSiegeComponent? siege)
            || TerminatingOrDeleted(siege.Target)
            || !_mobState.IsAlive(siege.Target)
            || Transform(siege.Target).MapID != Transform(ent).MapID)
            return false;

        // Arrived and still not in sight: look again from where it stands.
        if (ent.Comp.Target != siege.Target || ent.Comp.LkpReached)
            Follow(ent, siege.Target);

        return true;
    }

    /// <summary>
    /// The group goes for one creature, so it can surround it. A member only joins in on a target it can see itself.
    /// </summary>
    private EntityUid PackTarget(EntityUid uid, EntityUid seen)
    {
        if (!_encounters.TryGetGroup(uid, out var group))
            return seen;

        if (group.Target is { } shared && !TerminatingOrDeleted(shared) && _mobState.IsAlive(shared) && !_tribes.Ignores(uid, shared))
        {
            return _influence.CanLocate(uid, shared) && _examine.InRangeUnOccluded(uid, shared, SightTiles)
                ? shared
                : seen;
        }

        group.Target = seen;
        group.FlankAngle = _random.NextFloat(0f, MathF.Tau);
        return seen;
    }
}
