using Content.Shared.CF.RollLog;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Companions;
using System.Linq;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Applies frightened, grabbed, concealed, immobilized, and the other conditions Strikes read.
/// A full action pool is a new turn, so frightened eases and a raised shield drops then.
/// </summary>
public sealed partial class CFConditionSystem : EntitySystem
{
    /// <summary>What a creature resists when someone Demoralizes it.</summary>
    private static readonly HashSet<ProtoId<CFTraitPrototype>> DemoralizeTraits = new() { "Emotion", "Fear", "Mental" };

    /// <summary>What a creature resists when someone Feints it.</summary>
    private static readonly HashSet<ProtoId<CFTraitPrototype>> FeintTraits = new() { "Mental" };

    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFEncumbranceSystem _encumbrance = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFLightSystem _light = default!;
    [Dependency] private CFCenserSystem _censers = default!;
    [Dependency] private Content.Shared.Hands.EntitySystems.SharedHandsSystem _hands = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;

    private const float TurnSeconds = 6f;

    /// <summary>The flat check to affect a hidden creature.</summary>
    public const int HiddenFlatCheck = 11;

    /// <summary>The flat check to target a concealed creature.</summary>
    public const int ConcealedFlatCheck = 5;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        UpdateTemporaryPanache(now);
        var query = EntityQueryEnumerator<CFConditionComponent>();
        while (query.MoveNext(out var uid, out var cond))
        {
            var dirty = false;
            if (cond.Immobilized && now >= cond.ImmobilizedUntil)
            {
                cond.Immobilized = false;
                dirty = true;
                _speed.RefreshMovementSpeedModifiers(uid);
            }

            if (cond.TrickUntil != TimeSpan.Zero && now >= cond.TrickUntil)
            {
                cond.TrickUntil = TimeSpan.Zero;
                dirty = true;
            }

            if (cond.ClumsyValue > 0 && now >= cond.ClumsyUntil)
            {
                cond.ClumsyValue = 0;
                dirty = true;
            }

            if (cond.Sicknesses?.RemoveAll(s => now >= s.Until) > 0)
                RefreshSickness(uid, cond);

            if (cond.StupefiedValue > 0 && now >= cond.StupefiedUntil)
            {
                cond.StupefiedValue = 0;
                dirty = true;
            }

            if (cond.ValueUntil.Count > 0)
            {
                List<CFConditionKind>? over = null;
                foreach (var (kind, until) in cond.ValueUntil)
                {
                    if (now >= until)
                        (over ??= new List<CFConditionKind>()).Add(kind);
                }

                if (over != null)
                {
                    foreach (var kind in over)
                    {
                        cond.ValueUntil.Remove(kind);
                        cond.Values.Remove(kind);
                        ValueEnded(uid, cond, kind);
                    }

                    dirty = true;
                }
            }

            if (cond.Concealed && now >= cond.ConcealedUntil)
            {
                cond.Concealed = false;
                cond.FlatCheckDc = 0;
                cond.ConcealBreaks = false;
                dirty = true;
            }

            if (cond.Sanctuary && now >= cond.SanctuaryUntil)
            {
                cond.Sanctuary = false;
                cond.SanctuaryDc = 0;
                dirty = true;
            }

            if (cond.Charmed && now >= cond.CharmedUntil)
            {
                cond.Charmed = false;
                cond.Charmer = null;
                dirty = true;
            }

            if (cond.Calmed && now >= cond.CalmedUntil)
            {
                cond.Calmed = false;
                dirty = true;
            }

            if (cond.TimedDarkvision && now >= cond.DarkvisionUntil)
            {
                cond.TimedDarkvision = false;
                EntityManager.System<CFCharacterFeatureSystem>().RefreshVision(uid);
                dirty = true;
            }

            if (cond.Blinded && now >= cond.BlindUntil)
            {
                cond.Blinded = false;
                dirty = true;
            }

            if (cond.OffGuardAll && now >= cond.OffGuardAllUntil)
            {
                cond.OffGuardAll = false;
                dirty = true;
            }

            // A grab ends when the grabber is gone or out of reach, or its time is up. A web holds wherever it is.
            if (cond.Grabbed
                && (cond.Grabber is not { } grabber
                    || !Exists(grabber)
                    || !HasComp<CFStickyHoldComponent>(grabber) && !HasComp<CFTetheredComponent>(uid) && !InMelee(grabber, uid)
                    || cond.GrabbedUntil != TimeSpan.Zero && now >= cond.GrabbedUntil))
            {
                ReleaseGrab(uid);
                dirty = true;
            }

            DropExpired(cond.TwistUntil, null, now);
            DropExpired(cond.OffGuardUntil, cond.OffGuardTo, now);
            DropExpired(cond.FeintedUntil, cond.FeintedOnce, now);
            DropExpired(cond.OverextendedUntil, cond.OverextendedOnce, now);
            DropExpired(cond.DemoralizedUntil, null, now);

            if (dirty)
                Dirty(uid, cond);
        }
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFConditionComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        // A creature held on a leash (a frog's tongue) is grabbed and can still move, as far as the leash lets it.
        if (Incapacitated(ent.Owner))
        {
            args.ModifySpeed(0f);
            return;
        }

        var held = ent.Comp.Immobilized || ent.Comp.Grabbed;
        if (held && !ent.Comp.Values.ContainsKey(CFConditionKind.Restrained) && HasComp<CFTetheredComponent>(ent))
            return;

        if (held || ent.Comp.Values.ContainsKey(CFConditionKind.Restrained))
            args.ModifySpeed(0f);
    }

    [SubscribeLocalEvent]
    private void OnTurn(EntityUid uid, CFActionPoolComponent component, CFTurnRefilledEvent args)
    {
        if (!_net.IsServer)
            return;

        if (TryComp(uid, out CFConditionComponent? cond))
        {
            foreach (var target in cond.TwistTargets)
                CompOrNull<CFConditionComponent>(target)?.TwistUntil.Remove(uid);
            cond.TwistTargets.Clear();
            if (cond.Frightened > 0)
                ReduceFrightened(uid, CompOrNull<CFCombatOptionsComponent>(uid)?.ShakesOffFear == true ? 2 : 1);
        }

        if (!TryComp(uid, out CFCombatOptionsComponent? opt))
            return;

        // A confused creature has no reactions.
        if (IsConfused(uid))
            CFReactions.Forfeit(opt);
        else
        {
            opt.ReactionSpent = 0;
            opt.RestrictedReactionsSpent = 0;
            opt.GuardianReactions = opt.ReactionTime ? 1 : 0;
        }
        opt.PreyHitThisTurn = false;
        opt.ApproachedPrey = null;
        opt.ApproachingMount = null;
        Dirty(uid, opt);
    }

    /// <summary>Lowers frightened, but not below 1 while something is holding it there.</summary>
    public void ReduceFrightened(EntityUid uid, int amount)
    {
        if (!TryComp(uid, out CFConditionComponent? cond) || cond.Frightened <= 0)
            return;

        var floor = _timing.CurTime < cond.FrightenedFloorUntil ? 1 : 0;
        cond.Frightened = Math.Max(floor, cond.Frightened - amount);
        Dirty(uid, cond);
    }

    public CFConditionComponent Ensure(EntityUid uid)
    {
        return EnsureComp<CFConditionComponent>(uid);
    }

    public int Frightened(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond) ? cond.Frightened : 0;
    }

    /// <summary>Records that the creature has just cast a spell.</summary>
    public void NoteCast(EntityUid caster)
    {
        Ensure(caster).LastCastAt = _timing.CurTime;
    }

    /// <summary>Whether the creature cast a spell in the last hour.</summary>
    public bool CastRecently(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond)
               && cond.LastCastAt is { } at
               && _timing.CurTime - at <= TimeSpan.FromHours(1);
    }

    public void NudgeFate(EntityUid target, float seconds)
    {
        Ensure(target).NudgedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    /// <summary>
    /// Nudge Fate's +1 status bonus, if the creature has it and it would turn this result into a better one. It is used
    /// up when it does. A creature that already has a status bonus that large gains nothing.
    /// </summary>
    public CFDegree TryNudge(EntityUid uid, CFBonusStat stat, int d20, int modifier, int dc, ref int total, CFDegree degree)
    {
        if (!TryComp(uid, out CFConditionComponent? cond)
            || _timing.CurTime >= cond.NudgedUntil
            || degree.IsSuccess()
            || _bonuses.TotalOfType(uid, stat, CFBonusType.Status) >= 1)
        {
            return degree;
        }

        var nudged = CFDegrees.DegreeOfSuccess(d20, modifier + 1, dc);
        if (nudged <= degree)
            return degree;

        cond.NudgedUntil = TimeSpan.Zero;
        total += 1;
        _popup.PopupEntity(Loc.GetString("cf-hex-nudge-fate"), uid);
        return nudged;
    }

    public void ApplyFrightened(EntityUid target, int value)
    {
        if (CompOrNull<CFCombatOptionsComponent>(target)?.Bravery == true && --value <= 0)
            return;

        // Only a creature that is not frightened yet becomes frightened, so a reaction to that has nothing to answer otherwise.
        if (value > 0 && Frightened(target) == 0)
            value = _reactions.AnswerFrightened(target, value);

        if (value <= 0)
            return;

        var cond = Ensure(target);
        var newlyFrightened = cond.Frightened == 0;
        cond.Frightened = Math.Max(cond.Frightened, Math.Clamp(value, 1, 4));
        if (newlyFrightened)
            EntityManager.System<CFKitsuneSystem>().Invigorate(target);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-cond-frightened", ("value", cond.Frightened)), target);
    }

    /// <param name="seconds">How long the grab holds if it is not escaped first. 0 means until it is escaped.</param>
    public void ApplyGrabbed(EntityUid target, EntityUid grabber, float seconds = 0f)
    {
        if (HasComp<CFFormationComponent>(target) || _reactions.TrySlipGrab(target))
            return;

        var cond = Ensure(target);
        cond.Grabbed = true;
        cond.Grabber = grabber;
        cond.GrabbedUntil = seconds > 0f ? _timing.CurTime + TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
        cond.Immobilized = true;
        cond.ImmobilizedUntil = _timing.CurTime + TimeSpan.FromSeconds(60);
        Dirty(target, cond);
        _speed.RefreshMovementSpeedModifiers(target);
        _popup.PopupEntity(Loc.GetString("cf-cond-grabbed"), target);
        var grabbed = new CFGrabbedEvent(grabber);
        RaiseLocalEvent(target, ref grabbed);
    }

    public void ReleaseGrab(EntityUid target)
    {
        if (!TryComp(target, out CFConditionComponent? cond) || !cond.Grabbed)
            return;

        // A web that held it is torn, and goes.
        if (cond.Grabber is { } was && TryComp(was, out CFStickyHoldComponent? sticky) && sticky.Held == target)
        {
            sticky.Held = null;
            if (_net.IsServer)
                QueueDel(was);
        }

        cond.Grabbed = false;
        cond.Grabber = null;
        cond.Immobilized = false;
        RemComp<CFTetheredComponent>(target);

        // A critical Grapple restrains for as long as the grab holds.
        if (cond.Values.Remove(CFConditionKind.Restrained))
            cond.ValueUntil.Remove(CFConditionKind.Restrained);

        Dirty(target, cond);
        _speed.RefreshMovementSpeedModifiers(target);

        // The grab and its pull end together.
        if (TryComp(target, out PullableComponent? pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(target, pullable);
    }

    public void ApplyImmobilized(EntityUid target, float seconds)
    {
        var cond = Ensure(target);
        cond.Immobilized = true;
        cond.ImmobilizedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _speed.RefreshMovementSpeedModifiers(target);
        _popup.PopupEntity(Loc.GetString("cf-cond-immobilized"), target);
    }

    /// <param name="beaconed">Homing Beacon's own concealment, the one thing a beaconed creature can have.</param>
    public void ApplyConcealed(EntityUid target, int flatDc, bool breaks, float seconds, bool beaconed = false)
    {
        if (!beaconed && EntityManager.System<Content.Shared.CF.Classes.CFPsiSystem>().IsBeaconed(target))
            return;

        var cond = Ensure(target);
        cond.Concealed = true;
        cond.FlatCheckDc = Math.Max(cond.FlatCheckDc, flatDc);
        if (cond.FlatCheckDc >= HiddenFlatCheck)
            EnsureComp<CFStealthComponent>(target);
        cond.ConcealBreaks = breaks;
        cond.ConcealedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString(breaks ? "cf-cond-hidden" : "cf-cond-concealed"), target);
    }

    public void ApplySanctuary(EntityUid target, int dc, float seconds)
    {
        var cond = Ensure(target);
        cond.Sanctuary = true;
        cond.SanctuaryDc = dc;
        cond.SanctuaryUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-cond-sanctuary"), target);
    }

    public void ApplyCharm(EntityUid target, EntityUid caster, float seconds)
    {
        var cond = Ensure(target);
        cond.Charmed = true;
        cond.Charmer = caster;
        cond.CharmedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-cond-charmed"), target);
    }

    public void ApplyCalm(EntityUid target, float seconds)
    {
        var cond = Ensure(target);
        cond.Calmed = true;
        cond.CalmedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-cond-calmed"), target);
    }

    public void ApplyBlind(EntityUid target, float seconds)
    {
        var cond = Ensure(target);
        cond.Blinded = true;
        cond.BlindUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-cond-blinded"), target);
    }

    /// <summary>
    /// Darkvision, for <paramref name="seconds"/> when that is set. A creature that already sees in the dark keeps
    /// its own sight when the time runs out.
    /// </summary>
    public void ApplyDarkvision(EntityUid target, float seconds = 0f)
    {
        var features = EntityManager.System<CFCharacterFeatureSystem>();
        if (seconds <= 0f)
            features.GrantSense(target, CFSense.Darkvision);
        else if (CompOrNull<CFSensesComponent>(target)?.Darkvision != true)
        {
            var cond = Ensure(target);
            var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
            if (!cond.TimedDarkvision || until > cond.DarkvisionUntil)
                cond.DarkvisionUntil = until;

            cond.TimedDarkvision = true;
            Dirty(target, cond);
            features.RefreshVision(target);
        }

        _popup.PopupEntity(Loc.GetString("cf-cond-darkvision"), target);
    }

    public void SetOffGuardAll(EntityUid target, float seconds)
    {
        var cond = Ensure(target);
        cond.OffGuardAll = true;
        cond.OffGuardAllUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
    }

    public void SetOffGuardTo(EntityUid target, EntityUid attacker, float seconds)
    {
        var cond = Ensure(target);
        // The same Strike can grant Surprise Attack first and the shorter unseen bonus second.
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (cond.OffGuardUntil.TryGetValue(attacker, out var current) && current >= until)
            return;

        cond.OffGuardTo.Add(attacker);
        cond.OffGuardUntil[attacker] = until;
        Dirty(target, cond);
    }

    /// <param name="melee">A Feint only leaves the target off-guard against melee attacks.</param>
    public bool IsOffGuardTo(EntityUid target, EntityUid attacker, bool melee = true)
    {
        if (TryComp(attacker, out CFDisguiseSurpriseComponent? surprise) && _timing.CurTime < surprise.Until
            && surprise.Observers.Contains(target))
            return true;

        if (CompOrNull<CFTerrainWalkerComponent>(target)?.BalancingOffGuard == true)
            return true;

        if (TryComp(target, out CFTerrainWalkerComponent? swimmer)
            && swimmer.Water is CFWaterState.Swimming or CFWaterState.Submerged
            && swimmer.ActiveSwimFeet == 0 && !_water.HasMarauder(target, swimmer))
            return true;

        if (!TryComp(target, out CFConditionComponent? cond))
            return false;

        // Held by a web or the like is immobilized, not off-guard as a grab leaves a creature.
        var grabbed = cond.Grabbed && (cond.Grabber is not { } holder || !HasComp<CFStickyHoldComponent>(holder));
        if (grabbed
            || cond.OffGuardAll
            || cond.TwistUntil.Count > 0
            || cond.Blinded
            || cond.OffGuardTo.Contains(attacker)
            || cond.Values.ContainsKey(CFConditionKind.Restrained)
            || cond.Values.ContainsKey(CFConditionKind.Confused))
        {
            return true;
        }

        var now = _timing.CurTime;
        return (melee || cond.FeintedRanged.Contains(attacker))
               && (now < cond.FeintedAllUntil
                   || cond.FeintedUntil.TryGetValue(attacker, out var until) && now < until);
    }

    /// <summary>
    /// <paramref name="attacker"/> has just made an attack roll against <paramref name="target"/>. A Feint good for one
    /// melee attack is used up, and so is an Overextending Feint's penalty to one attack.
    /// </summary>
    /// <returns>The bonuses spent on this roll, accounting for existing bonuses of the same type.</returns>
    public int NoteAttackRoll(EntityUid attacker, EntityUid target, bool melee, int circumstanceFloor = 0)
    {
        NoteThreat(attacker, target);
        RemComp<CFDisguiseSurpriseComponent>(attacker);
        if (TryComp(target, out CFConditionComponent? targetCond)
            && (melee || targetCond.FeintedRanged.Contains(attacker))
            && targetCond.FeintedOnce.Remove(attacker))
        {
            targetCond.FeintedRanged.Remove(attacker);
            targetCond.FeintedUntil.Remove(attacker);
            _bonuses.RemoveBonusesFrom(target, FeintSource(attacker));
        }

        if (TryComp(attacker, out CFConditionComponent? attackerCond) && attackerCond.OverextendedOnce.Remove(target))
        {
            attackerCond.OverextendedUntil.Remove(target);
            attackerCond.OverextendedPenalty.Remove(target);
        }

        var floor = Math.Max(circumstanceFloor, Math.Max(ShowBonus(attacker, target), TakeAssistingShot(attacker, target)));
        return _bonuses.TakeKnowledgeBonus(attacker, target, circumstanceFloor: floor);
    }

    /// <summary>
    /// The circumstance penalty to an attack roll by <paramref name="attacker"/> against <paramref name="target"/>: prone,
    /// or an Overextending Feint. They do not stack with each other or with another circumstance penalty.
    /// </summary>
    public int CircumstanceAttackPenalty(EntityUid attacker, EntityUid target, bool ranged = false, int terrainPenalty = 0, EntityUid? item = null)
    {
        var penalty = Math.Min(terrainPenalty, IsProne(attacker) ? -2 : 0);
        penalty = Math.Min(penalty, GripPenalty(attacker, item));
        penalty = Math.Min(penalty, ShowPenalty(attacker, target));
        if (ranged && penalty == 0 && _censers.InSmoke(target))
            penalty = -1;
        if (TryComp(attacker, out CFConditionComponent? cond)
            && cond.OverextendedUntil.TryGetValue(target, out var until)
            && _timing.CurTime < until)
        {
            penalty = Math.Min(penalty, -cond.OverextendedPenalty.GetValueOrDefault(target, 2));
        }

        if (penalty == 0)
            return 0;

        var other = TryComp(attacker, out CFBonusesComponent? bonuses)
            ? bonuses.Bonuses.Where(b => b.Stat == CFBonusStat.AttackRoll && b.Type == CFBonusType.Circumstance).Select(b => b.Value).DefaultIfEmpty(0).Min()
            : 0;
        return Math.Min(0, penalty - other);
    }

    public int GripPenalty(EntityUid attacker, EntityUid? item)
    {
        return item != null && TryComp(attacker, out CFConditionComponent? grip)
            && grip.LoosenedItems.Contains(item.Value) ? -2 : 0;
    }

    private static string FeintSource(EntityUid feinter)
    {
        return $"feint:{feinter}";
    }

    public bool IsCalmed(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond) && cond.Calmed;
    }

    public bool IsCharmedAgainst(EntityUid attacker, EntityUid target)
    {
        if (TryComp(attacker, out CFConditionComponent? attackerCond)
            && attackerCond.Charmed
            && attackerCond.Charmer == target)
            return true;

        return TryComp(target, out CFConditionComponent? targetCond)
               && targetCond.Charmed
               && targetCond.Charmer == attacker;
    }

    /// <summary>
    /// A concealed or hidden creature, or a blinded attacker, forces one flat check.
    /// Failure means the effect misses. Attacking yourself skips it.
    /// </summary>
    /// <param name="ignoreConcealed">The concealed condition does not count (Hunter's Aim). Being hidden still does.</param>
    public bool PassFlatCheck(EntityUid attacker, EntityUid target, bool ignoreConcealed = false, int? d20 = null,
        bool targetedSpell = false)
    {
        var dc = TargetingDc(attacker, target, ignoreConcealed, targetedSpell);
        if (dc <= 0)
            return true;

        var roll = d20 ?? _random.Next(1, 21);
        if (roll >= dc && (roll >= dc + 2 || !_reactions.BlendIntoShadows(target, attacker, ignoreConcealed)))
        {
            _rolls.Check(attacker, "cf-log-flat", roll, 0, dc, CFDegree.Success, target);
            return true;
        }

        _rolls.Check(attacker, "cf-log-flat", roll, 0, dc, CFDegree.Failure, target);
        _popup.PopupEntity(Loc.GetString("cf-cond-flat-miss"), attacker, attacker);
        return false;
    }

    public int TargetingDc(EntityUid attacker, EntityUid target, bool ignoreConcealed = false, bool targetedSpell = false)
    {
        if (attacker == target)
            return 0;

        // A precise nonvisual sense bypasses visual concealment. An enemy can still Hide or Sneak.
        if (_light.PreciseSense(attacker, target))
            return !_stealth.IsUnseenBy(target, attacker) ? 0
                : _stealth.SensesAlly(attacker, target) ? 5 : HiddenFlatCheck;

        var dc = 0;
        if (TryComp(attacker, out CFConditionComponent? blind) && blind.Blinded)
            dc = 11;
        else if (Value(attacker, CFConditionKind.Dazzled) > 0)
            dc = 5;

        // Keener senses (a Whisper Elf's hearing) make the check easier against a creature close enough.
        var sense = CompOrNull<CFSeekSenseComponent>(attacker);
        if (sense != null
            && (sense.Hearing && Deafened(attacker)
                || !CFSeekSenses.Covers(EntityManager, sense, target)
                || !_transform.InRange((attacker, null), (target, null), sense.RangeFeet / CFMelee.FeetPerTile)))
        {
            sense = null;
        }

        ignoreConcealed |= HasComp<CFHobgoblinArcherComponent>(attacker);
        ignoreConcealed |= HasComp<Content.Shared.CF.Items.CFLimelightComponent>(target);
        if (!ignoreConcealed && TryComp(target, out CFConditionComponent? cond) && cond.Concealed)
        {
            var concealment = ConcealmentDc(target, cond);
            dc = Math.Max(dc, sense is { ConcealedFlatDc: > 0 } ? Math.Min(concealment, sense.ConcealedFlatDc) : concealment);
        }

        // Dim light conceals from eyes with no low-light vision, and darkness hides from eyes with no darkvision.
        var obscured = _light.Obscured(target, attacker);
        if (!ignoreConcealed && (obscured == CFObscured.Concealed || _light.AirConceals(attacker, target, targetedSpell)))
            dc = Math.Max(dc, sense is { ConcealedFlatDc: > 0 } ? Math.Min(ConcealedFlatCheck, sense.ConcealedFlatDc) : ConcealedFlatCheck);

        var unseen = obscured == CFObscured.Hidden || _stealth.IsUnseenBy(target, attacker);
        if (unseen)
            dc = Math.Max(dc, sense is { HiddenFlatDc: > 0 } ? sense.HiddenFlatDc : HiddenFlatCheck);

        // Murkeyed Azarketis and a raging Barbarian with Supernatural Senses have easier targeting checks.
        if ((CompOrNull<CFTerrainWalkerComponent>(attacker)?.Murkeyed == true
             || CompOrNull<CFCombatOptionsComponent>(attacker) is { Raging: true, RageKeenSenses: true })
            && (blind == null || !blind.Blinded)
            && Value(attacker, CFConditionKind.Dazzled) <= 0)
        {
            dc = Math.Min(dc, unseen || dc >= HiddenFlatCheck ? 9 : 3);
        }

        return dc >= HiddenFlatCheck && _stealth.SensesAlly(attacker, target) ? 5 : dc;
    }

    public int ConcealmentDc(EntityUid target, CFConditionComponent condition)
    {
        return CompOrNull<CFStealthComponent>(target)?.LanternLit == true
            ? Math.Min(ConcealedFlatCheck, condition.FlatCheckDc)
            : condition.FlatCheckDc;
    }

    public void NoteAttack(EntityUid actor)
    {
        if (!TryComp(actor, out CFConditionComponent? cond) || !cond.ConcealBreaks)
            return;

        cond.Concealed = false;
        cond.FlatCheckDc = 0;
        cond.ConcealBreaks = false;
        Dirty(actor, cond);
    }

    public bool TrySpendReaction(EntityUid uid, int bit)
    {
        if (!TryComp(uid, out CFCombatOptionsComponent? opt))
            return false;

        if (bit == CFReactions.Strike && TryComp(uid, out CFHydraComponent? hydra))
        {
            if (Incapacitated(uid) || IsConfused(uid) || !opt.ReactiveStrike || hydra.StrikesLeft <= 0)
                return false;

            hydra.StrikesLeft--;
            if (hydra.StrikesLeft > 0)
                return true;
        }

        if (Incapacitated(uid) || !CFReactions.Knows(opt, bit) || !CFReactions.CanSpend(opt, bit))
            return false;

        CFReactions.Spend(opt, bit);
        Dirty(uid, opt);
        return true;
    }

    public bool IsProne(EntityUid uid)
    {
        return HasComp<KnockedDownComponent>(uid);
    }

    /// <summary>
    /// −2 circumstance to attack rolls while prone. It does not stack with another circumstance penalty,
    /// such as a loosened grip, so only the part beyond that one counts.
    /// </summary>
    public int ProneAttackPenalty(EntityUid uid)
    {
        if (!IsProne(uid))
            return 0;

        var other = TryComp(uid, out CFBonusesComponent? bonuses)
            ? bonuses.Bonuses.Where(b => b.Stat == CFBonusStat.AttackRoll && b.Type == CFBonusType.Circumstance).Select(b => b.Value).DefaultIfEmpty(0).Min()
            : 0;
        return Math.Min(0, -2 - other);
    }

    /// <summary>
    /// Uses a shield spell's hardness once, then the spell's block is gone.
    /// Returns the damage that remains.
    /// </summary>
    public int BlockWithSpell(EntityUid target, int damage)
    {
        if (damage <= 0 || !TryComp(target, out CFConditionComponent? cond) || cond.ShieldHardness <= 0)
            return damage;

        var blocked = Math.Min(damage, cond.ShieldHardness);
        damage -= blocked;
        cond.ShieldHardness = 0;
        Dirty(target, cond);
        _popup.PopupEntity(Loc.GetString("cf-act-shield-block", ("amount", blocked)), target);
        return damage;
    }

    public void GrantSpellShield(EntityUid target, int hardness)
    {
        var cond = Ensure(target);
        cond.ShieldHardness = Math.Max(cond.ShieldHardness, hardness);
        Dirty(target, cond);
    }

    /// <summary>Holds help for this creature's next check. It fades after a turn if nothing uses it.</summary>
    public void SetAid(EntityUid uid, int bonus)
    {
        var cond = Ensure(uid);
        cond.AidBonus = bonus;
        cond.AidUntil = _timing.CurTime + TimeSpan.FromSeconds(TurnSeconds);
    }

    /// <summary>Guiding Shot: the next creature other than <paramref name="by"/> to attack <paramref name="target"/> gets the bonus.</summary>
    public void SetGuidance(EntityUid target, EntityUid by, int bonus, float seconds)
    {
        var cond = Ensure(target);
        cond.GuidedBonus = bonus;
        cond.GuidedBy = by;
        cond.GuidedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    /// <summary>The bonus an attacker gets against a guided target, used up by the first attacker that is not the guide.</summary>
    public int TakeGuidance(EntityUid target, EntityUid attacker)
    {
        if (!TryComp(target, out CFConditionComponent? cond) || cond.GuidedBonus == 0 || cond.GuidedBy == attacker)
            return 0;

        var bonus = _timing.CurTime < cond.GuidedUntil ? cond.GuidedBonus : 0;
        cond.GuidedBonus = 0;
        cond.GuidedBy = null;
        return bonus;
    }

    /// <summary>Protective Screen: for a while, the creature's spells and ranged attacks set off no reactions.</summary>
    public void Screen(EntityUid target, float seconds)
    {
        Ensure(target).ScreenedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    public bool IsScreened(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond) && _timing.CurTime < cond.ScreenedUntil;
    }

    /// <summary>Uses up any help waiting for this creature, and returns the bonus for this check.</summary>
    public int TakeAid(EntityUid uid)
    {
        if (!TryComp(uid, out CFConditionComponent? cond) || cond.AidBonus == 0)
            return 0;

        var bonus = _timing.CurTime < cond.AidUntil ? cond.AidBonus : 0;
        cond.AidBonus = 0;
        return bonus;
    }

    public bool CanRecall(EntityUid user, EntityUid target)
    {
        return !TryComp(user, out CFConditionComponent? cond) || !cond.Recalled.Contains(target);
    }

    public void NoteRecall(EntityUid user, EntityUid target)
    {
        Ensure(user).Recalled.Add(target);
    }

    public bool IsGrabbing(EntityUid user, EntityUid target)
    {
        return TryComp(target, out CFConditionComponent? cond)
               && cond.Grabbed
               && TryComp(target, out PullableComponent? pullable)
               && pullable.Puller == user;
    }

    /// <summary>The creature this one holds in a grab, or null. A plain pull of a friend is not a grab.</summary>
    public EntityUid? Grabbing(EntityUid user)
    {
        return TryComp(user, out PullerComponent? puller) && puller.Pulling is { Valid: true } pulled && IsGrabbing(user, pulled)
            ? pulled
            : null;
    }

    public int PerceptionModifier(EntityUid uid)
    {
        return CFDefense.PerceptionModifier(
            _prototypes,
            CompOrNull<CFCombatantComponent>(uid),
            CompOrNull<CFAbilityScoreComponent>(uid),
            DefenseStatus(uid, CFDefenseType.Perception),
            Frightened(uid));
    }

    public int PerceptionDc(EntityUid uid)
    {
        return 10 + PerceptionModifier(uid);
    }

    /// <summary>10 plus the creature's Stealth, for anyone looking for it.</summary>
    public int StealthDc(EntityUid uid)
    {
        if (!TryComp(uid, out CFCombatantComponent? combat) || !TryComp(uid, out CFAbilityScoreComponent? abilities))
            return 10;

        var mod = CFDefense.SkillModifier(_prototypes, combat, abilities, "Stealth", CFAbility.Dexterity, SkillBonus(uid, "Stealth"), Frightened(uid));
        return 10 + mod + _armor.CheckPenalty(uid, "Stealth", CFAbility.Dexterity, false) - Clumsy(uid);
    }

    /// <summary>False if the target cannot be frightened, or has faced down the user within the last minute.</summary>
    public bool CanDemoralize(EntityUid user, EntityUid target)
    {
        if (HasComp<CFFormationComponent>(target) || IsImmune(target, CFConditionKind.Frightened) || !CanHearThreat(user, target))
            return false;

        return !TryComp(target, out CFConditionComponent? cond)
               || !cond.DemoralizedUntil.TryGetValue(user, out var until)
               || until <= _timing.CurTime;
    }

    /// <summary>Whether a stat block's immunities rule this condition out.</summary>
    public bool IsImmune(EntityUid target, CFConditionKind kind)
    {
        if (kind is CFConditionKind.Asleep or CFConditionKind.Doomed or CFConditionKind.Drained
            or CFConditionKind.Fatigued or CFConditionKind.Paralyzed or CFConditionKind.Sickened
            && EntityManager.System<CFCombatBridgeSystem>().IsObjectTarget(target))
            return true;

        return TryComp(target, out CFConditionImmunityComponent? immunity) && immunity.Conditions.Contains(kind);
    }

    /// <summary>Whether the creature is immune to effects with any of these traits (mental, poison, disease, death...).</summary>
    public bool IsImmuneToTraits(EntityUid target, IEnumerable<ProtoId<CFTraitPrototype>>? traits)
    {
        if (traits != null && EntityManager.System<CFCombatBridgeSystem>().IsObjectTarget(target)
            && traits.Any(t => t.Id is "Mental" or "Disease" or "Poison" or "Death" or "Visual" or "Healing" or "Sleep"))
            return true;

        if (traits != null && CompOrNull<CFSensesComponent>(target)?.Sightless == true && traits.Contains("Visual"))
            return true;

        if (traits != null && Deafened(target) && traits.Contains("Auditory"))
            return true;

        if (traits == null || !TryComp(target, out CFConditionImmunityComponent? immunity) || immunity.Traits.Count == 0)
            return false;

        foreach (var trait in traits)
        {
            if (immunity.Traits.Contains(trait))
                return true;
        }

        return false;
    }

    /// <summary>A critical hit on this creature deals the damage of a hit.</summary>
    public bool ImmuneToCriticalHits(EntityUid target)
    {
        return CompOrNull<CFConditionImmunityComponent>(target)?.CriticalHits == true;
    }

    public bool ImmuneToNonlethal(EntityUid target)
    {
        return EntityManager.System<CFCombatBridgeSystem>().IsObjectTarget(target)
            || CompOrNull<CFConditionImmunityComponent>(target)?.Nonlethal == true;
    }

    /// <summary>Covers direct healing too, such as a potion or stock healing converted to CF hit points.</summary>
    public bool ImmuneToHealing(EntityUid target)
    {
        return EntityManager.System<CFCombatBridgeSystem>().IsObjectTarget(target)
            || CompOrNull<CFConditionImmunityComponent>(target)?.Traits.Contains("Healing") == true
            || CompOrNull<CFTraitComponent>(target)?.HasTrait("Construct") == true;
    }

    /// <summary>Precision damage is not dealt to this creature.</summary>
    public bool ImmuneToPrecision(EntityUid target)
    {
        return Petrified(target) || CompOrNull<CFConditionImmunityComponent>(target)?.Precision == true;
    }

    /// <summary>
    /// Calmed, restrained or fleeing: the creature cannot Strike or use an activity. <see cref="CannotCast"/> is the
    /// same question for spells, which calm leaves alone.
    /// </summary>
    public bool CannotActHostile(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond)
               && (cond.Calmed || Incapacitated(uid)
                   || cond.Values.ContainsKey(CFConditionKind.Restrained)
                   || cond.Values.ContainsKey(CFConditionKind.Fleeing));
    }

    /// <summary>Restrained or fleeing: the creature cannot cast.</summary>
    public bool CannotCast(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond)
               && (Incapacitated(uid) || cond.Values.ContainsKey(CFConditionKind.Restrained) || cond.Values.ContainsKey(CFConditionKind.Fleeing));
    }

    public bool IsConfused(EntityUid uid)
    {
        return Value(uid, CFConditionKind.Confused) > 0;
    }

    /// <summary>
    /// How many actions the creature holds: 3, less its slowed value, one more when quickened, and never above an
    /// action cap from <see cref="CFBonusSystem.SetActionCap"/>.
    /// </summary>
    public void RefreshMaxActions(EntityUid uid)
    {
        if (!HasComp<CFActionPoolComponent>(uid))
            return;

        var max = 3 - Value(uid, CFConditionKind.Slowed) + (Value(uid, CFConditionKind.Quickened) > 0 ? 1 : 0);
        if (CompOrNull<CFBonusesComponent>(uid) is { ActionCap: not 0 } capped)
            max = capped.ActionCap > 3 ? Math.Max(max, capped.ActionCap) : Math.Min(max, capped.ActionCap);

        if (CompOrNull<CFEidolonLinkComponent>(uid) is { Riding: true, SteedForm: false })
            max--;

        _actions.SetMaxActions(uid, Incapacitated(uid) ? 0 : Math.Max(0, max));
    }

    /// <summary>What has to be put back when one of the conditions in <see cref="CFConditionComponent.Values"/> ends.</summary>
    private void ValueEnded(EntityUid uid, CFConditionComponent cond, CFConditionKind kind)
    {
        switch (kind)
        {
            case CFConditionKind.Slowed:
                cond.TimedSlowed = 0;
                if (cond.AfflictionSlowed > 0)
                    cond.Values[kind] = cond.AfflictionSlowed;
                goto case CFConditionKind.Quickened;
            case CFConditionKind.Quickened:
                RefreshMaxActions(uid);
                break;
            case CFConditionKind.Petrified:
                RefreshStone(uid);
                break;
            case CFConditionKind.Stunned:
                RefreshMaxActions(uid);
                goto case CFConditionKind.Restrained;
            case CFConditionKind.Restrained:
                _speed.RefreshMovementSpeedModifiers(uid);
                break;
            case CFConditionKind.Fascinated:
                RemCompDeferred<CFFascinatedComponent>(uid);
                break;
            case CFConditionKind.Controlled:
                cond.Controller = null;
                break;
            case CFConditionKind.Fleeing:
                cond.FleeingFrom = null;
                break;
        }
    }

    /// <summary>Each time a confused creature is damaged, a DC 11 flat check ends the confusion.</summary>
    [SubscribeLocalEvent]
    private void OnConfusedDamaged(Entity<CFConditionComponent> ent, ref CFDamagedEvent args)
    {
        if (_net.IsServer && args.Amount > 0 && !args.Persistent && ent.Comp.Values.ContainsKey(CFConditionKind.Fascinated))
            EndCondition(ent.Owner, CFConditionKind.Fascinated);

        if (!_net.IsServer
            || args.Amount <= 0
            || !ent.Comp.Values.ContainsKey(CFConditionKind.Confused)
            || _random.Next(1, 21) < HiddenFlatCheck)
        {
            return;
        }

        EndCondition(ent, CFConditionKind.Confused);
        _popup.PopupEntity(Loc.GetString("cf-cond-confused-over"), ent, ent);
    }

    /// <summary>What Demoralize would roll against. Nothing is rolled or changed.</summary>
    /// <summary>
    /// The Outwit edge: +2 circumstance to Deception, Intimidation and Stealth checks against the ranger's prey.
    /// </summary>
    public int OutwitBonus(EntityUid user, EntityUid target)
    {
        return TryComp(user, out CFCombatOptionsComponent? style) && style.PreyOutwit && style.Prey == target ? 2 : 0;
    }

    /// <summary>
    /// Demoralize is at -4 against a creature that does not understand the language the user is speaking, unless
    /// the user has Intimidating Glare. A creature with no languages of its own, such as an animal, is not counted.
    /// </summary>
    public int DemoralizeLanguagePenalty(EntityUid user, EntityUid target)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.IntimidatingGlare == true)
            return 0;

        var languages = EntityManager.System<Content.Shared.CF.Languages.CFLanguageSystem>();
        return languages.TryGetSpoken(user, out var spoken) && !languages.Understands(target, spoken.ID) ? 4 : 0;
    }

    public bool TryGetDemoralizeCheck(EntityUid user, EntityUid target, out int skill, out int dc, int circumstance = 0)
    {
        skill = 0;
        dc = 0;
        if (HasComp<CFFormationComponent>(target) || IsImmune(target, CFConditionKind.Frightened) || !CanHearThreat(user, target)
            || !TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return false;

        skill = CFDefense.SkillModifier(
            _prototypes,
            combat,
            abilities,
            "Intimidation",
            CFAbility.Charisma,
            Math.Max(circumstance, OutwitBonus(user, target)) + SkillBonus(user, "Intimidation") - DemoralizeLanguagePenalty(user, target),
            Frightened(user));

        // Versatile Performance: a performance frightens as well as a threat.
        if (CompOrNull<CFCombatOptionsComponent>(user)?.VersatilePerformance == true)
        {
            skill = Math.Max(skill, CFDefense.SkillModifier(
                _prototypes,
                combat,
                abilities,
                "Performance",
                CFAbility.Charisma,
                Math.Max(circumstance, OutwitBonus(user, target)) + SkillBonus(user, "Performance"),
                Frightened(user)));
        }
        dc = 10 + CFDefense.SaveModifier(
            _prototypes,
            CompOrNull<CFCombatantComponent>(target),
            CompOrNull<CFAbilityScoreComponent>(target),
            CFDefenseType.Will,
            DefenseStatus(target, CFDefenseType.Will, DemoralizeTraits),
            Frightened(target));
        return true;
    }

    /// <summary>What Feint would roll against. Nothing is rolled or changed.</summary>
    public bool TryGetFeintCheck(EntityUid user, EntityUid target, out int skill, out int dc)
    {
        skill = 0;
        dc = 0;
        if (!TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return false;

        skill = CFDefense.SkillModifier(
            _prototypes,
            combat,
            abilities,
            "Deception",
            CFAbility.Charisma,
            OutwitBonus(user, target) + SkillBonus(user, "Deception"),
            Frightened(user));
        dc = 10 + CFDefense.PerceptionModifier(
            _prototypes,
            CompOrNull<CFCombatantComponent>(target),
            CompOrNull<CFAbilityScoreComponent>(target),
            DefenseStatus(target, CFDefenseType.Perception, FeintTraits),
            Frightened(target));
        return true;
    }

    /// <summary>Both Zoophonic Communication and Bestial Snarling allow the better of these skills.</summary>
    public bool PerformanceBeatsNature(EntityUid user)
    {
        return TryComp(user, out CFCombatantComponent? combat) && TryComp(user, out CFAbilityScoreComponent? abilities)
            && CFDefense.SkillModifier(_prototypes, combat, abilities, "Performance", CFAbility.Charisma,
                SkillBonus(user, "Performance"))
            > CFDefense.SkillModifier(_prototypes, combat, abilities, "Nature", CFAbility.Wisdom,
                SkillBonus(user, "Nature"));
    }

    /// <summary>A group conversation rolls once. Aid and fortune apply only once, against the chosen listener.</summary>
    public List<CFDegree> RollGroupWill(EntityUid user, string skill, IReadOnlyList<EntityUid> listeners, int adjustment,
        Func<EntityUid, int>? listenerBonus = null, CFAbility ability = CFAbility.Charisma)
    {
        return RollGroupSkill(user, skill, ability, listeners, adjustment, target =>
            10 + CFDefense.SaveModifier(_prototypes, CompOrNull<CFCombatantComponent>(target),
                CompOrNull<CFAbilityScoreComponent>(target), CFDefenseType.Will,
                DefenseStatus(target, CFDefenseType.Will), Frightened(target)), listenerBonus);
    }

    public List<CFDegree> RollGroupCharisma(EntityUid user, string skill, IReadOnlyList<EntityUid> listeners,
        int adjustment, Func<EntityUid, int> defense, Func<EntityUid, int>? listenerBonus = null)
        => RollGroupSkill(user, skill, CFAbility.Charisma, listeners, adjustment, defense, listenerBonus);

    /// <summary>One roll against each observer's defense. A reroll changes that die for everyone.</summary>
    public List<CFDegree> RollGroupSkill(EntityUid user, string skill, CFAbility ability,
        IReadOnlyList<EntityUid> listeners, int adjustment, Func<EntityUid, int> defense,
        Func<EntityUid, int>? listenerBonus = null, bool secret = false)
        => RollGroupSkill(user, skill, ability, listeners, adjustment, defense, out _, 0, listenerBonus, secret);

    /// <param name="total">The check's result. With a <paramref name="dieFloor"/> it is rolled even with nobody there to beat.</param>
    /// <param name="dieFloor">The least the die counts as (Experienced Smuggler).</param>
    /// <param name="secret">Leaves the roll out of the chat's Log, for one whose result the roller must not learn.</param>
    public List<CFDegree> RollGroupSkill(EntityUid user, string skill, CFAbility ability,
        IReadOnlyList<EntityUid> listeners, int adjustment, Func<EntityUid, int> defense, out int total, int dieFloor,
        Func<EntityUid, int>? listenerBonus = null, bool secret = false)
    {
        total = 0;
        var results = new List<CFDegree>();
        if (listeners.Count == 0 && dieFloor <= 0 || !TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return results;

        var altered = true;
        var d20 = AssuredDie;
        if (!IsAssured(user, skill, out var mod, out var cancelled))
        {
            mod = CFDefense.SkillModifier(_prototypes, combat, abilities, skill, ability,
                adjustment + SkillBonus(user, skill), Frightened(user)) + TakeAid(user);
            if (ability == CFAbility.Dexterity)
                mod += _armor.CheckPenalty(user, skill, ability, false) - Clumsy(user);
            d20 = _bonuses.RollWithFortune(user, _random, _random.Next(1, 21), fortune: cancelled, out altered);
            d20 = Math.Max(d20, dieFloor);
        }

        total = d20 + mod;
        foreach (var target in listeners)
        {
            var dc = defense(target);
            // Only the base roll is shared. A benefit against one listener cannot carry over to another.
            dc -= listenerBonus?.Invoke(target) ?? 0;
            var degree = CFDegrees.DegreeOfSuccess(d20, total - d20, dc);
            if (results.Count == 0)
                degree = _reactions.AnswerGroupSkillCheck(user, skill, ref d20, mod, dc, ref total, degree, altered);
            results.Add(degree);
        }

        if (!secret)
            _rolls.GroupSkill(user, skill, d20, total - d20, results);

        return results;
    }

    /// <summary>A d20 against a DC with a skill modifier already worked out, with the creature's reactions to a bad roll.</summary>
    private CFDegree RollSkillCheck(EntityUid user, EntityUid target, string skill, int modifier, int dc, CFDefenseType defense,
        HashSet<ProtoId<CFTraitPrototype>> traits)
    {
        var assured = IsAssured(user, skill, out var steady, out _);
        if (assured)
            modifier = steady;

        var d20 = assured ? AssuredDie : _random.Next(1, 21);
        var total = d20 + modifier;
        var degree = _reactions.AnswerGroupSkillCheck(user, skill, ref d20, modifier, dc, ref total,
            CFDegrees.DegreeOfSuccess(d20, modifier, dc), fortune: assured);
        var factors = assured ? null : _rolls.Collect(user, target);
        if (factors != null)
        {
            AddSkillFactors(factors, user, skill, CFAbility.Charisma);
            AddDefenseFactors(factors, target, defense, traits, onDc: true);
            AddFactor(factors, "cf-factor-boost", total - d20 - modifier);
        }

        _rolls.Skill(user, skill, d20, total - d20, dc, degree, target, factors);
        return degree;
    }

    public bool TryDemoralize(EntityUid user, EntityUid target, int circumstance = 0)
    {
        if (!TryGetDemoralizeCheck(user, target, out var skill, out var dc, circumstance))
            return false;

        var cond = Ensure(target);
        if (cond.DemoralizedUntil.TryGetValue(user, out var until) && until > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("cf-act-demoralize-immune"), user, user);
            return false;
        }

        if (Deafened(user) && CompOrNull<CFCombatOptionsComponent>(user)?.IntimidatingGlare != true
            && FailsDisruptionCheck(user))
            return false;

        cond.DemoralizedUntil[user] = _timing.CurTime + TimeSpan.FromSeconds(60);
        var degree = RollSkillCheck(user, target, "Intimidation", skill, dc, CFDefenseType.Will, DemoralizeTraits);
        if (degree is CFDegree.Success or CFDegree.CriticalSuccess)
        {
            ApplyFrightened(target, degree == CFDegree.CriticalSuccess ? 2 : 1);
            GainPanache(user);
            return true;
        }

        _popup.PopupEntity(Loc.GetString("cf-act-demoralize-fail"), user, user);
        return false;
    }

    /// <summary>Gives panache to a creature with the Panache class feature.</summary>
    public void GainPanache(EntityUid user)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? style) || !style.PanacheStyle)
            return;

        // A lasting grant promotes existing temporary panache even when the flag is already set.
        RemComp<CFTemporaryPanacheComponent>(user);
        if (style.Panache)
            return;

        style.Panache = true;
        Dirty(user, style);
        _popup.PopupEntity(Loc.GetString("cf-act-panache"), user, user);
    }

    /// <summary>Gives panache for a successful Athletics maneuver, to a style that gains it that way.</summary>
    public void GainManeuverPanache(EntityUid user)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.PanacheManeuvers == true)
            GainPanache(user);
    }

    /// <summary>Gives panache for a successful Disarm: to a style that gains it from maneuvers, or with Disarming Flair.</summary>
    public void GainDisarmPanache(EntityUid user)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user) is { } style && (style.PanacheManeuvers || style.PanacheDisarm))
            GainPanache(user);
    }

    /// <param name="overextending">
    /// An Overextending Feint: instead of off-guard, the target takes -2 circumstance to its next attack roll against the
    /// user, or to all of them for 6 seconds on a critical success.
    /// </param>
    public bool TryFeint(EntityUid user, EntityUid target, bool overextending = false)
    {
        if (!TryGetFeintCheck(user, target, out var skill, out var dc))
            return false;

        var degree = RollSkillCheck(user, target, "Deception", skill, dc, CFDefenseType.Perception, FeintTraits);
        if (degree is not (CFDegree.Success or CFDegree.CriticalSuccess))
        {
            if (degree == CFDegree.CriticalFailure)
                SetOffGuardTo(user, target, TurnSeconds);

            _popup.PopupEntity(Loc.GetString("cf-act-feint-fail"), user, user);
            return false;
        }

        var critical = degree == CFDegree.CriticalSuccess;
        if (overextending)
            Overextend(target, user, once: !critical);
        else
            ApplyFeint(user, target, critical);

        GainPanache(user);
        _popup.PopupEntity(Loc.GetString("cf-act-feint"), target);
        return true;
    }

    /// <summary>The Feint <paramref name="user"/> has just landed on <paramref name="target"/> counts for ranged attacks too (Pistol Twirl).</summary>
    public void FeintAlsoRanged(EntityUid user, EntityUid target)
    {
        var cond = Ensure(target);
        cond.FeintedRanged.Add(user);
        Dirty(target, cond);
    }

    /// <summary>The target is off-guard to the user's next melee attack within 6 seconds, as after a Feint (Sword and Pistol).</summary>
    public void OffGuardToNextMelee(EntityUid user, EntityUid target)
    {
        var cond = Ensure(target);
        cond.FeintedRanged.Remove(user);
        cond.FeintedUntil[user] = _timing.CurTime + TimeSpan.FromSeconds(TurnSeconds);
        cond.FeintedOnce.Add(user);
        Dirty(target, cond);
    }

    /// <summary>
    /// A Feint landed. A success leaves the target off-guard to the user's next melee attack within 6 seconds, and a
    /// critical success to all of them for 6 seconds. A Scoundrel gets more: 6 seconds on a success, every creature's melee
    /// attacks on a critical success, and a free Step after it with an agile or finesse weapon.
    /// </summary>
    public void ApplyFeint(EntityUid user, EntityUid target, bool critical)
    {
        var options = CompOrNull<CFCombatOptionsComponent>(user);
        var scoundrel = options?.ScoundrelFeint == true;
        var cond = Ensure(target);
        var until = _timing.CurTime + TimeSpan.FromSeconds(TurnSeconds);
        if (scoundrel && critical)
        {
            if (until > cond.FeintedAllUntil)
                cond.FeintedAllUntil = until;
        }

        cond.FeintedRanged.Remove(user);
        cond.FeintedUntil[user] = until;
        if (critical || scoundrel)
            cond.FeintedOnce.Remove(user);
        else
            cond.FeintedOnce.Add(user);

        if (options?.DistractingFeint == true)
        {
            var source = FeintSource(user);
            _bonuses.RemoveBonusesFrom(target, source);
            _bonuses.AddBonus(target, CFBonusStat.Perception, CFBonusType.Circumstance, -2, TurnSeconds, source: source);
            _bonuses.AddBonus(target, CFBonusStat.Reflex, CFBonusType.Circumstance, -2, TurnSeconds, source: source);
        }

        if (scoundrel && HoldsAgileOrFinesse(user))
            _reactions.CoverSteps(user, StepAfterFeintSeconds);
    }

    /// <summary>How long the Scoundrel's free Step after a Feint lasts.</summary>
    private const float StepAfterFeintSeconds = 2f;

    private bool HoldsAgileOrFinesse(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!HasComp<CFMeleeWeaponComponent>(held))
                continue;

            var traits = _weapons.Traits(held);
            if (traits.Agile || traits.Finesse)
                return true;
        }

        return false;
    }

    /// <summary>The attacker takes -2 circumstance to attack rolls against <paramref name="against"/>, once or for 6 seconds.</summary>
    /// <param name="penalty">How much, as a positive number. 2 for Overextending Feint, 1 for Charming Push.</param>
    public void Overextend(EntityUid attacker, EntityUid against, bool once, int penalty = 2, float seconds = TurnSeconds)
    {
        var cond = Ensure(attacker);
        cond.OverextendedUntil[against] = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (penalty == 2)
            cond.OverextendedPenalty.Remove(against);
        else
            cond.OverextendedPenalty[against] = penalty;

        if (once)
            cond.OverextendedOnce.Add(against);
        else
            cond.OverextendedOnce.Remove(against);
    }

    /// <summary>-1 to its next melee Strike at the wearer of unnerving armor, unless something worse is on it already.</summary>
    public void Unnerve(EntityUid attacker, EntityUid wearer)
    {
        if (CompOrNull<CFConditionComponent>(attacker) is { } cond
            && cond.OverextendedUntil.TryGetValue(wearer, out var until)
            && _timing.CurTime < until)
        {
            return;
        }

        Overextend(attacker, wearer, once: true, penalty: 1);
    }

    public bool TrySkill(EntityUid user, EntityUid target, string skill, CFAbility ability, CFDefenseType defense)
    {
        return RollSkill(user, target, skill, ability, defense).IsSuccess();
    }

    /// <summary>
    /// A skill check against a target's defense DC (10 + their save or Perception).
    /// Worn armor's check penalty applies unless <paramref name="attackTrait"/> (Trip, Shove, Grapple, Disarm).
    /// <paramref name="itemBonus"/> is a weapon's potency when it has the matching maneuver trait.
    /// <paramref name="map"/> is how a check with the attack trait takes and adds to the multiple attack penalty.
    /// </summary>
    public CFDegree RollSkill(
        EntityUid user,
        EntityUid target,
        string skill,
        CFAbility ability,
        CFDefenseType defense,
        bool attackTrait = false,
        int itemBonus = 0,
        CFBonusStat? also = null,
        CFAttackMap map = CFAttackMap.None,
        bool agile = false,
        bool disarm = false)
        => RollSkill(user, target, skill, ability, defense, out _, out _, attackTrait, itemBonus, also, map, agile, disarm);

    /// <summary>Return the final die and total after reactions, so the same check can be applied to other DCs.</summary>
    public CFDegree RollSkill(
        EntityUid user,
        EntityUid target,
        string skill,
        CFAbility ability,
        CFDefenseType defense,
        out int d20,
        out int total,
        bool attackTrait = false,
        int itemBonus = 0,
        CFBonusStat? also = null,
        CFAttackMap map = CFAttackMap.None,
        bool agile = false,
        bool disarm = false)
    {
        d20 = total = 0;
        // A check against a mirror image is against its owner's numbers.
        target = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(target);
        if (!TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return CFDegree.Failure;

        if (IsAssured(user, skill, out var steady, out _))
        {
            // The penalty does not apply to the result, but the attempt still counts as an attack.
            if (attackTrait)
                _actions.TakeAttackMap(user, map, agile);
            var against = disarm ? DisarmDc(target) : 10 + DefenseModifier(target, defense);
            if (!disarm && attackTrait && skill == "Athletics")
                against = HoldsFast(target, against + _bonuses.Total(target, CFBonusStat.ManeuverDc));

            d20 = AssuredDie;
            total = d20 + steady;
            var certain = _reactions.AnswerGroupSkillCheck(user, skill, ref d20, steady, against, ref total,
                CFDegrees.DegreeOfSuccess(d20, steady, against), fortune: true);
            _rolls.Skill(user, skill, d20, total - d20, against, certain, target);
            return certain;
        }

        var aid = TakeAid(user);
        var floor = disarm ? Math.Max(0, aid) : 0;
        if (disarm)
            floor = Math.Max(floor, EntityManager.System<CFManeuverSystem>().DisarmBonus(user, target));
        // Athletics maneuvers and skill bonuses share one set of typed bonus limits.
        var maneuver = attackTrait && skill == "Athletics";
        var skillBonus = SkillBonus(user, skill, maneuver || disarm ? CFBonusStat.Maneuvers : also, floor);
        var mod = CFDefense.SkillModifier(_prototypes, combat, abilities, skill, ability, itemBonus + skillBonus, Frightened(user));
        var factors = _rolls.Collect(user, target);
        if (factors != null)
        {
            CFBonusStat? stat = maneuver || disarm ? CFBonusStat.Maneuvers : also;
            AddFactor(factors, disarm && aid >= floor ? "cf-log-aid" : disarm ? "cf-factor-grip" : "cf-log-aid",
                disarm ? skillBonus - SkillBonus(user, skill, stat) + Math.Min(0, aid) : aid);
            AddSkillFactors(factors, user, skill, ability, stat, floor);
        }

        if (attackTrait)
        {
            mod += _actions.TakeAttackMap(user, map, agile);
            var known = _bonuses.TakeKnowledgeBonus(user, target, skill, also);
            mod += known;
            if (factors != null)
                AddFactor(factors, "cf-factor-support", known);
        }

        mod += _armor.CheckPenalty(user, skill, ability, attackTrait) + (disarm ? Math.Min(0, aid) : aid);
        if (ability == CFAbility.Strength)
            mod -= Value(user, CFConditionKind.Enfeebled);

        if (ability == CFAbility.Dexterity)
            mod -= Clumsy(user);

        var dc = disarm ? DisarmDc(target) : 10 + DefenseModifier(target, defense);

        // Only Athletics attacks are maneuvers. A Thievery attack still counts toward the attack penalty.
        var fast = false;
        if (!disarm && maneuver)
        {
            var braced = dc + _bonuses.Total(target, CFBonusStat.ManeuverDc);
            dc = HoldsFast(target, braced);
            fast = dc > braced;
        }

        // A creature that holds fast has the one DC, whatever is on it.
        if (factors != null && !fast)
        {
            AddDefenseFactors(factors, target, disarm ? CFDefenseType.Reflex : defense, onDc: true);
            if (disarm || maneuver)
                _bonuses.AddFactors(factors, target, CFBonusStat.ManeuverDc, onDc: true);
        }

        d20 = _random.Next(1, 21);
        total = d20 + mod;
        var degree = _reactions.AnswerGroupSkillCheck(user, skill, ref d20, mod, dc, ref total, CFDegrees.DegreeOfSuccess(d20, mod, dc));
        if (factors != null)
            AddFactor(factors, "cf-factor-boost", total - d20 - mod);
        _rolls.Skill(user, skill, d20, total - d20, dc, degree, target, factors);
        return degree;
    }

    /// <summary>The DC to move a creature or knock it down, which an immovable potion makes much higher.</summary>
    public int HoldsFast(EntityUid target, int dc)
    {
        return Math.Max(dc, CompOrNull<Content.Shared.CF.Alchemy.CFImmovableComponent>(target)?.Dc ?? 0);
    }

    public int DisarmDc(EntityUid target)
    {
        var floor = CompOrNull<CFActiveStanceComponent>(target)?.InDisarmingStance == true ? 2 : 0;
        return 10 + DefenseModifier(target, CFDefenseType.Reflex, circumstanceFloor: floor)
            + _bonuses.Total(target, CFBonusStat.ManeuverDc);
    }

    /// <summary>The check modifier before deciding which roll to make or spending Aid.</summary>
    public int SkillCheckModifier(EntityUid user, string skill, CFAbility ability,
        bool attackTrait = false, int itemBonus = 0, CFBonusStat? also = null)
    {
        var mod = 0;
        if (TryComp(user, out CFCombatantComponent? combat) && TryComp(user, out CFAbilityScoreComponent? abilities))
            mod = CFDefense.SkillModifier(_prototypes, combat, abilities, skill, ability, itemBonus + SkillBonus(user, skill, also), Frightened(user));
        else
            mod -= Frightened(user);

        mod += _armor.CheckPenalty(user, skill, ability, attackTrait);
        if (ability == CFAbility.Strength)
            mod -= Value(user, CFConditionKind.Enfeebled);

        if (ability == CFAbility.Dexterity)
            mod -= Clumsy(user);
        return mod;
    }

    /// <summary>
    /// A skill check against a fixed DC (disabling a trap, picking a lock). Armor check penalty and clumsy apply.
    /// <paramref name="total"/> is the d20 plus modifier, for the popup.
    /// </summary>
    /// <param name="secret">Leaves the roll out of the chat's Log, for one whose result the roller must not learn.</param>
    /// <param name="against">The creature the DC is from, when it is one's. The Log does not show a monster's DC.</param>
    public CFDegree RollSkillAgainst(
        EntityUid user,
        string skill,
        CFAbility ability,
        int dc,
        out int total,
        bool attackTrait = false,
        int itemBonus = 0,
        CFBonusStat? also = null,
        bool secret = false,
        EntityUid? against = null)
        => RollSkillAgainst(user, skill, ability, dc, out total, out _, attackTrait, itemBonus, also, secret, against);

    /// <summary>Retain the final die after reactions for checks against more than one DC.</summary>
    public CFDegree RollSkillAgainst(EntityUid user, string skill, CFAbility ability, int dc,
        out int total, out int d20, bool attackTrait = false, int itemBonus = 0, CFBonusStat? also = null, bool secret = false,
        EntityUid? against = null)
    {
        var altered = true;
        d20 = AssuredDie;
        List<CFRollFactor>? factors = null;
        if (!IsAssured(user, skill, out var mod, out var cancelled))
        {
            var aid = TakeAid(user);
            mod = SkillCheckModifier(user, skill, ability, attackTrait, itemBonus, also) + aid;
            factors = secret ? null : _rolls.Collect(user);
            if (factors != null)
            {
                AddFactor(factors, "cf-log-aid", aid);
                AddSkillFactors(factors, user, skill, ability, also);
            }

            d20 = _bonuses.RollWithFortune(user, _random, _random.Next(1, 21), fortune: cancelled, out altered);
        }

        total = d20 + mod;
        var degree = _reactions.AnswerGroupSkillCheck(user, skill, ref d20, mod, dc, ref total, CFDegrees.DegreeOfSuccess(d20, mod, dc), altered);
        if (factors != null)
            AddFactor(factors, "cf-factor-boost", total - d20 - mod);
        if (!secret)
            _rolls.Skill(user, skill, d20, total - d20, dc, degree, factors: factors, against: against);
        return degree;
    }

    /// <summary>
    /// Clumsy value: a penalty to AC, Reflex saves, ranged attack rolls, and Dexterity-based checks.
    /// Encumbered creatures are clumsy 1.
    /// </summary>
    public int Clumsy(EntityUid uid)
    {
        var timed = TryComp(uid, out CFConditionComponent? cond)
            ? Math.Max(cond.ClumsyValue, cond.Values.GetValueOrDefault(CFConditionKind.Clumsy))
            : 0;
        var enlarged = CompOrNull<Content.Shared.CF.Spells.CFHumanoidFormComponent>(uid)?.Enlarged == true;
        return Math.Max(timed, enlarged || cond?.TrickUntil > _timing.CurTime || _encumbrance.IsEncumbered(uid) || HoldsOversized(uid) ? 1 : 0);
    }

    /// <summary>Whether the creature has a weapon built for a larger creature in hand, which makes it clumsy 1.</summary>
    public bool HoldsOversized(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<CFOversizedWeaponComponent>(held))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Rolls a save or Perception against a DC. Every save in the game comes through here, so bonuses against a trait
    /// and upgrades to the degree apply to all of them. <paramref name="total"/> is the d20 plus modifier.
    /// </summary>
    /// <param name="traits">What is being resisted: the source's traits, such as Fear or Poison.</param>
    /// <param name="circumstance">A circumstance bonus to this one save, from a shield or a cloak.</param>
    public CFDegree MentalControlResult(EntityUid target, CFDegree degree)
    {
        return degree == CFDegree.Success && CompOrNull<CFCombatOptionsComponent>(target)?.HaughtyObstinacy == true
            ? CFDegree.CriticalSuccess : degree;
    }

    public CFDegree RollDefense(
        EntityUid uid,
        CFDefenseType defense,
        int dc,
        out int total,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null,
        EntityUid? source = null,
        int cover = 0,
        int circumstance = 0)
    {
        // A save asked of a mirror image is its owner's to make.
        uid = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(uid);

        // A thrall fails every check.
        if (HasComp<CFThrallComponent>(uid))
        {
            total = 0;
            return CFDegree.Failure;
        }

        var ward = source is { } attacker && defense.IsSave()
            ? Math.Max(_bonuses.TakeSaveWard(uid, attacker), _bonuses.TakeRecognized(uid, attacker)) : 0;
        var esoteric = source is { } foe && defense.IsSave() ? _bonuses.TakeEsotericSave(uid, foe) : 0;
        var floor = Math.Max(0, Math.Max(ward, circumstance) - cover);
        if (defense.IsSave() && traits?.Contains("Divine") == true && floor == 0 && cover == 0
            && EntityManager.System<CFKitsuneSystem>().InvokePrivilege(uid))
            floor = 1;
        var mod = DefenseModifier(uid, defense, traits, floor, esoteric);
        var factors = _rolls.Collect(uid, source);
        if (factors != null)
        {
            AddDefenseFactors(factors, uid, defense, traits, floor, esoteric);
            // Cover has already lowered the DC.
            AddFactor(factors, "cf-factor-cover", cover);
        }

        var d20 = _random.Next(1, 21);
        var fortune = _bonuses.TryConsumeSaveFortune(uid);
        if (fortune)
            d20 = Math.Max(d20, _random.Next(1, 21));

        total = d20 + mod;
        var degree = _reactions.AnswerSave(uid, defense, ref d20, mod, dc, ref total, CFDegrees.DegreeOfSuccess(d20, mod, dc), traits, fortune);
        degree = _bonuses.UpgradeSave(uid, defense, degree, traits);
        if (factors != null)
            AddFactor(factors, "cf-factor-boost", total - d20 - mod);
        _rolls.Save(uid, defense, d20, total - d20, dc, degree, source, factors);
        return degree;
    }

    public bool CanAvertGaze(EntityUid user)
    {
        return HasComp<CFCombatantComponent>(user) && !Incapacitated(user)
            && !Has(user, CFConditionKind.Blinded)
            && CompOrNull<CFSensesComponent>(user)?.Sightless != true
            && !(CompOrNull<CFSkillActionsComponent>(user)?.AvertedUntil > _timing.CurTime);
    }

    public bool TryAvertGaze(EntityUid user)
    {
        if (!CanAvertGaze(user) || !EntityManager.System<CFActionPoolSystem>().TrySpendActions(user, 1))
            return false;

        EnsureComp<CFSkillActionsComponent>(user).AvertedUntil = _timing.CurTime + TimeSpan.FromSeconds(TurnSeconds);
        _popup.PopupEntity(Loc.GetString("cf-skill-gaze-averted"), user, user);
        return true;
    }

    /// <summary>Only use for effects that require looking at the creature or object, not area flashes.</summary>
    public int GazeDefenseModifier(EntityUid uid, CFDefenseType defense, HashSet<ProtoId<CFTraitPrototype>>? traits)
    {
        var averted = traits?.Contains("Visual") == true
            && CompOrNull<CFSkillActionsComponent>(uid)?.AvertedUntil > _timing.CurTime;
        return DefenseModifier(uid, defense, traits, circumstanceFloor: averted ? 2 : 0);
    }

    /// <summary>A save or Perception as a roll would use it right now.</summary>
    public int DefenseModifier(EntityUid uid, CFDefenseType defense, HashSet<ProtoId<CFTraitPrototype>>? traits = null, int circumstanceFloor = 0, int statusFloor = 0)
    {
        return CFDefense.SaveModifier(
            _prototypes,
            CompOrNull<CFCombatantComponent>(uid),
            CompOrNull<CFAbilityScoreComponent>(uid),
            defense,
            DefenseStatus(uid, defense, traits, circumstanceFloor, statusFloor),
            Frightened(uid));
    }

    /// <summary>
    /// Everything on a creature that moves its AC from <see cref="CFCombatantComponent.ArmorClass"/>, except off-guard,
    /// which depends on who is attacking.
    /// </summary>
    public int ArmorClassModifier(EntityUid uid)
    {
        // Rage has no AC penalty: that was the legacy rule, and Player Core 2 dropped it.
        var shield = _shields.RaisedBonus(uid);
        var formation = shield == 0 && HasComp<CFHobgoblinFormationComponent>(uid)
            ? EntityManager.System<CFWarbandSystem>().Formation(uid) : 0;
        return _bonuses.Total(uid, CFBonusStat.ArmorClass, circumstanceFloor: formation) + shield - Frightened(uid)
               - Math.Max(Clumsy(uid), Value(uid, CFConditionKind.Fatigued) > 0 ? 1 : 0);
    }

    /// <summary>Bonuses to one skill: those to all skills, and those to this skill alone.</summary>
    public int SkillBonus(EntityUid uid, string skill, CFBonusStat? also = null, int circumstanceFloor = 0)
    {
        var aquatic = skill == "Stealth" && HasComp<CFHydraComponent>(uid)
            && TryComp(uid, out CFTerrainWalkerComponent? walker) && walker.Water != CFWaterState.Dry;
        if (skill == "Survival" && CompOrNull<CFSkillFeatsComponent>(uid)?.Terrain is { } terrain
            && EntityManager.System<CFSurroundingsSystem>().IsIn(uid, terrain))
            circumstanceFloor = Math.Max(circumstanceFloor, 1);
        return _bonuses.Total(uid, CFBonusStat.SkillChecks, also, skill: skill, circumstanceFloor: Math.Max(circumstanceFloor, aquatic ? 3 : 0))
               - (Value(uid, CFConditionKind.Fascinated) > 0 ? 2 : 0);
    }

    /// <summary>Stupefied value: a penalty to Will saves and Perception.</summary>
    public int Stupefied(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond) ? cond.StupefiedValue : 0;
    }

    private void ApplyClumsy(EntityUid target, int value, float seconds)
    {
        var cond = EnsureComp<CFConditionComponent>(target);
        cond.ClumsyValue = Math.Max(cond.ClumsyValue, value);
        cond.ClumsyUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
    }

    private void ApplyStupefied(EntityUid target, int value, float seconds)
    {
        var cond = EnsureComp<CFConditionComponent>(target);
        cond.StupefiedValue = Math.Max(cond.StupefiedValue, value);
        cond.StupefiedUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(target, cond);
    }

    public void KnockProne(EntityUid target)
    {
        if (IsImmune(target, CFConditionKind.Prone))
            return;

        // Players stand up themselves, which costs an action. Anyone else keeps stock auto-stand.
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(3), refresh: true, autoStand: !HasComp<ActorComponent>(target), drop: false, force: true);
        _popup.PopupEntity(Loc.GetString("cf-spell-prone"), target);
    }

    /// <summary>Shoves the target away from <paramref name="origin"/>, or toward it when <paramref name="pull"/>.</summary>
    /// <returns>The allowed distance after reactions, before any collisions.</returns>
    public int Push(EntityUid origin, EntityUid target, int feet, bool pull = false, bool shove = false)
    {
        if (feet <= 0 || !TryComp(target, out PhysicsComponent? body) || body.BodyType == BodyType.Static)
            return 0;

        // Only a check that beat its DC moves something anchored in place.
        if (!shove && HasComp<Content.Shared.CF.Alchemy.CFImmovableComponent>(target))
            return 0;

        var requested = feet;
        var brake = EntityManager.System<CFBladeBrakeSystem>();
        feet = brake.Limit(target, feet);
        if (feet == 0)
            return 0;

        var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(origin);
        if (direction.LengthSquared() < 0.01f)
            direction = new Vector2(1f, 0f);
        else
            direction = Vector2.Normalize(direction);

        if (pull)
            direction = -direction;

        var distance = feet / CFMelee.FeetPerTile;
        if (_net.IsServer)
            brake.TrackPush(target, direction, distance, feet < requested);
        if (_net.IsServer && shove && CompOrNull<CFCombatOptionsComponent>(origin)?.PowerfulShove == true)
            EntityManager.System<CFShoveImpactSystem>().Track(origin, target, direction, distance);
        else if (HasComp<CFShoveImpactComponent>(target))
            RemComp<CFShoveImpactComponent>(target);

        if (_net.IsServer)
            Ensure(target).ForcedMovementUntil = _timing.CurTime + TimeSpan.FromSeconds(0.25);

        var speed = distance * 6f;
        _physics.SetLinearVelocity(target, direction * speed, body: body);
        return feet;
    }

    /// <summary>
    /// The one entry point effects use to give a condition. <paramref name="dc"/> is the source's DC
    /// (sanctuary's Will save). <paramref name="source"/> is the creature that caused it (charm).
    /// </summary>
    /// <returns>False when immunity, an invalid controller or a counteract blocked the attempt.</returns>
    public bool ApplyCondition(EntityUid target, CFConditionKind kind, int value, float seconds, EntityUid source, int dc, int rank = 0,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null)
    {
        target = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(target);
        if (IsImmune(target, kind)
            || kind == CFConditionKind.Controlled && (source == target || !source.IsValid()))
            return false;

        if (kind is CFConditionKind.Confused or CFConditionKind.Controlled
            && _reactions.ProtectConstruct(target, source, dc, rank))
            return false;

        seconds = Math.Max(1f, seconds);
        switch (kind)
        {
            case CFConditionKind.Frightened:
                ApplyFrightened(target, value);
                break;
            case CFConditionKind.Prone:
                KnockProne(target);
                break;
            case CFConditionKind.Asleep:
                KnockOutFor(target, seconds, "cf-spell-sleep");
                var asleep = new CFPutToSleepEvent();
                RaiseLocalEvent(target, ref asleep);
                break;
            case CFConditionKind.Paralyzed:
                KnockOutFor(target, seconds, "cf-spell-paralyze");
                break;
            case CFConditionKind.Immobilized:
                ApplyImmobilized(target, seconds);
                break;
            case CFConditionKind.Concealed:
                ApplyConcealed(target, 5, breaks: false, seconds);
                break;
            case CFConditionKind.Invisible:
                ApplyConcealed(target, 11, breaks: true, seconds);
                break;
            case CFConditionKind.Sanctuary:
                ApplySanctuary(target, dc, seconds);
                break;
            case CFConditionKind.Charmed:
                ApplyCharm(target, source, seconds);
                break;
            case CFConditionKind.Calmed:
                ApplyCalm(target, seconds);
                break;
            case CFConditionKind.Blinded:
                ApplyBlind(target, seconds);
                break;
            case CFConditionKind.Darkvision:
                ApplyDarkvision(target, seconds);
                break;
            case CFConditionKind.SpellShield:
                GrantSpellShield(target, value);
                break;
            case CFConditionKind.OffGuard:
                SetOffGuardAll(target, seconds);
                break;
            case CFConditionKind.Clumsy:
                ApplyClumsy(target, value, seconds);
                break;
            case CFConditionKind.Stupefied:
                ApplyStupefied(target, value, seconds);
                break;
            case CFConditionKind.Sickened:
                ApplySickened(target, value, seconds, source, dc, traits);
                break;
            case CFConditionKind.Petrified:
                ApplyValue(target, kind, 1, seconds);
                RefreshStone(target);
                break;
            case CFConditionKind.Stunned:
                if (value == 0)
                {
                    ApplyValue(target, kind, 1, seconds);
                    RefreshMaxActions(target);
                    _speed.RefreshMovementSpeedModifiers(target);
                    break;
                }

                // A numbered stun takes that many actions at once.
                for (var i = 0; i < Math.Max(1, value); i++)
                {
                    _actions.TrySpendActions(target, 1, stealthy: true);
                }

                break;
            case CFConditionKind.Enfeebled:
            case CFConditionKind.Drained:
            case CFConditionKind.Doomed:
            case CFConditionKind.Shrouded:
            case CFConditionKind.Dazzled:
            case CFConditionKind.Fatigued:
            case CFConditionKind.Deafened:
            case CFConditionKind.RingingEars:
            case CFConditionKind.DistractedHands:
            case CFConditionKind.Fascinated:
            case CFConditionKind.HealingHalved:
            case CFConditionKind.HealingBlocked:
            case CFConditionKind.Poisoned:
            case CFConditionKind.Diseased:
                ApplyValue(target, kind, value, seconds);
                break;
            case CFConditionKind.Slowed:
            case CFConditionKind.Quickened:
                ApplyValue(target, kind, value, seconds);
                RefreshMaxActions(target);
                Announce(target, kind);
                break;
            case CFConditionKind.Restrained:
                ApplyValue(target, kind, value, seconds);
                _speed.RefreshMovementSpeedModifiers(target);
                Announce(target, kind);
                break;
            case CFConditionKind.Confused:
                ApplyValue(target, kind, value, seconds);
                if (TryComp(target, out CFCombatOptionsComponent? confusedOptions))
                {
                    CFReactions.Forfeit(confusedOptions);
                    Dirty(target, confusedOptions);
                }

                Announce(target, kind);
                break;
            case CFConditionKind.Fleeing:
                ApplyValue(target, kind, value, seconds);
                Ensure(target).FleeingFrom = source;
                var fleeing = new CFFleeingEvent(source, seconds);
                RaiseLocalEvent(target, ref fleeing);
                Announce(target, kind);
                break;
            case CFConditionKind.Controlled:
                ApplyValue(target, kind, value, seconds);
                var controlled = Ensure(target);
                controlled.Controller = source;
                Dirty(target, controlled);
                Announce(target, kind);
                break;
        }

        return true;
    }

    private void Announce(EntityUid target, CFConditionKind kind)
    {
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString($"cf-cond-{kind.ToString().ToLowerInvariant()}"), target);
    }

    /// <summary>The value of one of the conditions kept in <see cref="CFConditionComponent.Values"/>, or 0 without it.</summary>
    public int Value(EntityUid uid, CFConditionKind kind)
    {
        if (!TryComp(uid, out CFConditionComponent? cond))
            return 0;
        var value = cond.Values.GetValueOrDefault(kind);
        return kind == CFConditionKind.Enfeebled ? Math.Max(value, cond.ShadowEnfeebled) : value;
    }

    /// <summary>
    /// Sets one of the conditions in <see cref="CFConditionComponent.Values"/> to exactly this value with no end, or
    /// removes it at 0. For a condition another system keeps, as afflictions keep Poisoned and Diseased.
    /// </summary>
    public void SetMarker(EntityUid target, CFConditionKind kind, int value)
    {
        if (value <= 0)
        {
            if (TryComp(target, out CFConditionComponent? had) && had.Values.Remove(kind))
            {
                had.ValueUntil.Remove(kind);
                Dirty(target, had);
            }

            return;
        }

        var cond = EnsureComp<CFConditionComponent>(target);
        if (cond.Values.GetValueOrDefault(kind) == value)
            return;

        cond.Values[kind] = value;
        cond.ValueUntil.Remove(kind);
        Dirty(target, cond);
    }

    private void ApplyValue(EntityUid target, CFConditionKind kind, int value, float seconds)
    {
        var cond = EnsureComp<CFConditionComponent>(target);
        if (kind == CFConditionKind.Fascinated)
            EnsureComp<CFFascinatedComponent>(target);

        if (kind == CFConditionKind.Slowed)
            cond.TimedSlowed = Math.Max(Math.Max(1, value), cond.TimedSlowed);
        cond.Values[kind] = Math.Max(Math.Max(1, value), cond.Values.GetValueOrDefault(kind));
        var until = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        if (!cond.ValueUntil.TryGetValue(kind, out var old) || until > old)
            cond.ValueUntil[kind] = until;

        Dirty(target, cond);
    }

    /// <summary>Whether the creature has one of the conditions <see cref="EndCondition"/> can end with a value or a flag.</summary>
    public bool Has(EntityUid target, CFConditionKind kind)
    {
        if (!TryComp(target, out CFConditionComponent? cond))
            return false;

        return kind switch
        {
            CFConditionKind.Frightened => cond.Frightened > 0,
            CFConditionKind.Stupefied => cond.StupefiedValue > 0,
            CFConditionKind.Sickened => cond.SickenedValue > 0,
            CFConditionKind.Clumsy => cond.ClumsyValue > 0 || cond.TrickUntil > _timing.CurTime
                || cond.Values.GetValueOrDefault(CFConditionKind.Clumsy) > 0,
            CFConditionKind.Blinded => cond.Blinded,
            CFConditionKind.Immobilized => cond.Immobilized,
            CFConditionKind.Enfeebled => Value(target, kind) > 0,
            _ => cond.Values.GetValueOrDefault(kind) > 0,
        };
    }

    /// <summary>
    /// Ends a condition early, as a successful counteract does. False for one that cannot be ended this way yet: asleep,
    /// paralyzed and darkvision.
    /// </summary>
    public bool EndCondition(EntityUid target, CFConditionKind kind)
    {
        if (!TryComp(target, out CFConditionComponent? cond))
            return false;

        switch (kind)
        {
            case CFConditionKind.Sickened:
                cond.Sicknesses?.Clear();
                cond.Dander = false;
                RefreshSickness(target, cond);
                return true;
            case CFConditionKind.Frightened:
                cond.Frightened = 0;
                break;
            case CFConditionKind.Immobilized:
                cond.Immobilized = false;
                cond.ImmobilizedUntil = TimeSpan.Zero;
                _speed.RefreshMovementSpeedModifiers(target);
                break;
            case CFConditionKind.Concealed:
            case CFConditionKind.Invisible:
                cond.Concealed = false;
                cond.FlatCheckDc = 0;
                cond.ConcealBreaks = false;
                cond.ConcealedUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Sanctuary:
                cond.Sanctuary = false;
                cond.SanctuaryUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Charmed:
                cond.Charmed = false;
                cond.Charmer = null;
                cond.CharmedUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Calmed:
                cond.Calmed = false;
                cond.CalmedUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Blinded:
                cond.Blinded = false;
                cond.BlindUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.OffGuard:
                cond.OffGuardAll = false;
                cond.OffGuardAllUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Darkvision:
                if (cond.TimedDarkvision)
                {
                    cond.TimedDarkvision = false;
                    cond.DarkvisionUntil = TimeSpan.Zero;
                    EntityManager.System<CFCharacterFeatureSystem>().RefreshVision(target);
                }

                break;
            case CFConditionKind.Clumsy:
                cond.ClumsyValue = 0;
                cond.ClumsyUntil = TimeSpan.Zero;
                cond.TrickUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.Enfeebled:
            case CFConditionKind.Drained:
            case CFConditionKind.Doomed:
            case CFConditionKind.Shrouded:
            case CFConditionKind.Dazzled:
            case CFConditionKind.Fatigued:
            case CFConditionKind.Deafened:
            case CFConditionKind.RingingEars:
            case CFConditionKind.DistractedHands:
            case CFConditionKind.Fascinated:
            case CFConditionKind.HealingHalved:
            case CFConditionKind.HealingBlocked:
            case CFConditionKind.Confused:
            case CFConditionKind.Controlled:
            case CFConditionKind.Fleeing:
            case CFConditionKind.Restrained:
            case CFConditionKind.Petrified:
            case CFConditionKind.Stunned:
            case CFConditionKind.Slowed:
            case CFConditionKind.Quickened:
            case CFConditionKind.Poisoned:
            case CFConditionKind.Diseased:
                if (kind == CFConditionKind.Enfeebled)
                    cond.ShadowEnfeebled = 0;
                cond.Values.Remove(kind);
                cond.ValueUntil.Remove(kind);
                ValueEnded(target, cond, kind);
                break;
            case CFConditionKind.Stupefied:
                cond.StupefiedValue = 0;
                cond.StupefiedUntil = TimeSpan.Zero;
                break;
            case CFConditionKind.SpellShield:
                cond.ShieldHardness = 0;
                break;
            default:
                return false;
        }

        Dirty(target, cond);
        return true;
    }

    private void KnockOutFor(EntityUid target, float seconds, string message)
    {
        if (!_stun.TryKnockdown(target, TimeSpan.FromSeconds(seconds), refresh: true, autoStand: false, drop: true, force: true))
            return;

        var cond = Ensure(target);
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (until > cond.KnockedOutUntil)
            cond.KnockedOutUntil = until;

        _popup.PopupEntity(Loc.GetString(message), target);
    }

    private int DefenseStatus(EntityUid uid, CFDefenseType defense, HashSet<ProtoId<CFTraitPrototype>>? traits = null, int circumstanceFloor = 0, int statusFloor = 0)
    {
        if (defense.IsSave() && HasComp<CFHobgoblinFormationComponent>(uid))
            circumstanceFloor = Math.Max(circumstanceFloor, EntityManager.System<CFWarbandSystem>().Formation(uid));

        var ward = defense != CFDefenseType.Perception && traits?.Contains("Magical") == true
            && _shields.TryGetRaisedAdeptShield(uid, out _)
            ? _shields.RaisedBonus(uid)
            : 0;
        ward = Math.Max(ward, statusFloor);
        var status = defense switch
        {
            CFDefenseType.Perception => _bonuses.Total(uid, CFBonusStat.Perception, traits: traits),
            CFDefenseType.Reflex => _bonuses.Total(uid, CFBonusStat.Saves, CFBonusStat.Reflex, traits, statusFloor: ward, circumstanceFloor: circumstanceFloor),
            CFDefenseType.Will => _bonuses.Total(uid, CFBonusStat.Saves, CFBonusStat.Will, traits, statusFloor: ward, circumstanceFloor: circumstanceFloor),
            _ => _bonuses.Total(uid, CFBonusStat.Saves, CFBonusStat.Fortitude, traits, statusFloor: ward, circumstanceFloor: circumstanceFloor),
        };

        // Fatigued lowers every save, and deafened and fascinated lower Perception. The worst of them counts, once.
        var extra = defense == CFDefenseType.Perception
            ? Math.Max(Value(uid, CFConditionKind.Deafened) > 0 ? 2 : 0, Value(uid, CFConditionKind.Fascinated) > 0 ? 2 : 0)
            : Value(uid, CFConditionKind.Fatigued) > 0 ? 1 : 0;

        return defense switch
        {
            CFDefenseType.Reflex => status - Math.Max(Clumsy(uid), extra),
            CFDefenseType.Will => status - Math.Max(Stupefied(uid), extra),
            CFDefenseType.Perception => status - Math.Max(Stupefied(uid), extra),
            CFDefenseType.Fortitude => status - Math.Max(Value(uid, CFConditionKind.Drained), extra),
            _ => status,
        };
    }

    private static void DropExpired(Dictionary<EntityUid, TimeSpan> times, HashSet<EntityUid>? also, TimeSpan now)
    {
        List<EntityUid>? expired = null;
        foreach (var (who, until) in times)
        {
            if (now < until)
                continue;

            expired ??= new List<EntityUid>();
            expired.Add(who);
        }

        if (expired == null)
            return;

        foreach (var who in expired)
        {
            times.Remove(who);
            also?.Remove(who);
        }
    }

    private bool InMelee(EntityUid from, EntityUid to)
    {
        return EntityManager.System<CFSizeSystem>().InReach(from, to);
    }
}
