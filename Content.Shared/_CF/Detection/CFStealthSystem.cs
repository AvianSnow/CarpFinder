using Content.Shared.CF.Algorithms;
using System.Numerics;
using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Robust.Shared.Prototypes;
using Content.Shared.Body.Components;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Party;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.CombatMode;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Detection;

/// <summary>
/// Remaster Hide, Sneak and Seek. Each creature keeps its own view of the sneaker in
/// <see cref="CFStealthComponent.Detection"/>, which the AI reads the same way players do.
/// </summary>
public sealed partial class CFStealthSystem : EntitySystem
{
    /// <summary>How far a creature can be and still get a roll: 60 feet.</summary>
    public const float AwarenessTiles = 12f;

    /// <summary>Seek's area, around the spot pointed at.</summary>
    private const float SeekFeet = 30f;

    /// <summary>Added to Perception DCs against another diversion from the same creature.</summary>
    private const int DiversionDcBonus = 4;

    private const int CoverBonusGreater = 4;

    private static readonly TimeSpan ShotRevealDelay = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan DiversionMemory = TimeSpan.FromMinutes(1);

    /// <summary>A diversion lasts until the end of the creature's next turn, unless it Hides or Sneaks.</summary>
    private static readonly TimeSpan DiversionTime = TimeSpan.FromSeconds(6);

    /// <summary>How long a player has to get back into cover before being seen.</summary>
    public static readonly TimeSpan ExposedGrace = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan ExposureInterval = TimeSpan.FromSeconds(0.2);

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    private readonly CFBufferPool<Entity<MobStateComponent>> _creatures = new();
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFCoverSystem _cover = default!;
    [Dependency] private CFLightSystem _light = default!;
    [Dependency] private CFCenserSystem _censers = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFHazardSystem _hazards = default!;
    [Dependency] private CFPartySystem _party = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var walkers = EntityQueryEnumerator<ActorComponent, InputMoverComponent, CFCombatantComponent>();
        while (walkers.MoveNext(out var walker, out _, out var input, out _))
        {
            var state = EnsureComp<CFWalkStateComponent>(walker);
            var walking = !input.Sprinting;
            if (walking && !state.Walking)
                PressStealth(walker);
            state.Walking = walking;
        }

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFStealthComponent>();
        while (query.MoveNext(out var uid, out var stealth))
        {
            if (!stealth.Active)
                continue;

            if (stealth.RevealAt is { } revealAt && now >= revealAt)
            {
                Reveal(uid);
                continue;
            }

            ExpireDiversions(uid, stealth, now);
            if (stealth.Active && stealth.RevealAt == null && now >= stealth.NextExposureCheck && HasComp<ActorComponent>(uid))
            {
                stealth.NextExposureCheck = now + ExposureInterval;
                CheckExposure(uid, stealth, now);
            }

            if (!stealth.Active || !TryComp(uid, out InputMoverComponent? mover) || !mover.HasDirectionalMovement
                || !TryComp(uid, out CFActionPoolComponent? pool))
                continue;

            // Running is a Stride, which gives a creature away.
            if (mover.Sprinting)
            {
                Reveal(uid);
                continue;
            }

            stealth.SneakProgress += frameTime;
            if (stealth.SneakProgress < _actions.RegenSeconds(uid, pool))
                continue;

            stealth.SneakProgress = 0f;
            TrySneak(uid);
        }
    }

    /// <summary>Cover, concealment or a shadow to Slink in: what it takes to stay unseen by this observer.</summary>
    private bool Covered(EntityUid creature, EntityUid observer)
    {
        return CoverBonus(creature, observer) > 0 || IsConcealed(creature, observer) || CanSlink(creature);
    }

    /// <summary>
    /// Whether an enemy is one to sneak from: an enemy faction, or another player this one can fight. A villager or
    /// a pig could be hurt too, but walking past one must not cost an action or give a sneaker away.
    /// </summary>
    private bool IsFoe(EntityUid user, EntityUid enemy)
    {
        return _factions.GetAlliance(user, enemy) == CFAlliance.Opposition
            || _party.IsPlayerSide(_factions.Side(enemy));
    }

    /// <summary>
    /// A player out of cover keeps what an observer knows of them for <see cref="ExposedGrace"/>, then is seen.
    /// </summary>
    private void CheckExposure(EntityUid uid, CFStealthComponent stealth, TimeSpan now)
    {
        var changed = false;
        var shut = _containers.IsEntityInContainer(uid);
        var watching = new HashSet<EntityUid>();
        foreach (var enemy in Enemies(uid))
        {
            watching.Add(enemy);
            if (!stealth.Detection.TryGetValue(enemy, out var detection))
            {
                if (!IsFoe(uid, enemy))
                    continue;

                detection = CFDetection.Hidden;
                stealth.Detection[enemy] = detection;
                changed = true;
            }

            if (detection == CFDetection.Observed || shut || stealth.FooledUntil.ContainsKey(enemy)
                || Covered(uid, enemy))
            {
                stealth.ExposedSince.Remove(enemy);
                continue;
            }

            if (!stealth.ExposedSince.TryGetValue(enemy, out var since))
            {
                stealth.ExposedSince[enemy] = now;
            }
            else if (now - since >= ExposedGrace)
            {
                stealth.ExposedSince.Remove(enemy);
                stealth.Detection[enemy] = CFDetection.Observed;
                changed = true;
            }
        }

        // One that walked away or fell starts a new window if it comes back.
        foreach (var observer in stealth.ExposedSince.Keys.ToList())
        {
            if (!watching.Contains(observer))
                stealth.ExposedSince.Remove(observer);
        }

        if (!changed)
            return;
        if (stealth.Detection.Values.All(detection => detection == CFDetection.Observed))
            Reveal(uid);
        else
            Dirty(uid, stealth);
    }

    /// <summary>How <paramref name="observer"/> sees this creature.</summary>
    public CFDetection Detection(EntityUid creature, EntityUid observer)
    {
        if (_net.IsServer && creature != observer && TryComp(creature, out CFCharmedObjectComponent? charm)
            && EntityManager.System<CFCharmedSleepSystem>().Fooled(creature, charm, observer))
            return CFDetection.Undetected;

        if (!TryComp(creature, out CFStealthComponent? stealth) || !stealth.Active || stealth.LanternLit)
            return CFDetection.Observed;

        var detection = stealth.Detection.GetValueOrDefault(observer);
        return detection == CFDetection.Undetected && (SensesNearby(observer, creature) || SensesAlly(observer, creature))
            ? CFDetection.Hidden
            : detection;
    }

    /// <summary>An imprecise sense, such as scent, finds the square of a creature it cannot see.</summary>
    public bool SensesNearby(EntityUid observer, EntityUid creature)
    {
        if (!TryComp(observer, out CFSensesComponent? senses))
            return false;

        var feet = senses.ImpreciseFeet;
        if (senses.BloodScent && InWater(observer) && InWater(creature) && Bleeding(creature))
            feet = Math.Max(feet, 5280);
        if (senses.ImpreciseEchoFeet > feet && !_conditions.Deafened(observer))
            feet = senses.ImpreciseEchoFeet;
        if (senses.BriefFeet > feet && _timing.CurTime < senses.BriefUntil)
            feet = senses.BriefFeet;

        if (feet <= 0)
            return false;

        var from = _transform.GetMapCoordinates(observer);
        var to = _transform.GetMapCoordinates(creature);
        return from.MapId == to.MapId
               && (from.Position - to.Position).Length() * CFAreaGrid.FeetPerTile <= feet;
    }

    private bool InWater(EntityUid uid)
    {
        return CompOrNull<CFTerrainWalkerComponent>(uid)?.Water is CFWaterState.Swimming or CFWaterState.Submerged;
    }

    private bool Bleeding(EntityUid uid)
    {
        return CompOrNull<BloodstreamComponent>(uid)?.BleedAmount > 0
            || EntityManager.System<CFBonusSystem>().HasPersistent(uid, "Bleed");
    }

    public bool SensesAlly(EntityUid observer, EntityUid creature)
    {
        return observer != creature && CompOrNull<CFCombatOptionsComponent>(observer)?.SenseAllies == true
            && _factions.GetAlliance(observer, creature) == CFAlliance.Party
            && _transform.InRange((observer, null), (creature, null), 60f / CFAreaGrid.FeetPerTile);
    }

    public bool IsUnseenBy(EntityUid creature, EntityUid observer)
    {
        return Detection(creature, observer) != CFDetection.Observed;
    }

    /// <summary>The bonus to Stealth from cover against this observer: none, cover, or greater cover.</summary>
    public int CoverBonus(EntityUid creature, EntityUid observer)
    {
        return _cover.StealthBonus(creature, observer);
    }

    /// <summary>
    /// One action. Every enemy this creature has cover or concealment from rolls Perception against its Stealth,
    /// and those it beats lose sight of it. A closet passes <paramref name="fixedCover"/> and costs nothing,
    /// because getting in is the action.
    /// </summary>
    public bool TryHide(EntityUid user, int? fixedCover = null)
    {
        if (!_net.IsServer || !HasComp<CFCombatantComponent>(user))
            return false;

        if (fixedCover == null && !_actions.TrySpendActions(user, 1, stealthy: true))
            return false;

        var stealth = EnsureComp<CFStealthComponent>(user);
        var enemies = 0;
        var hiddenFrom = 0;
        foreach (var enemy in Enemies(user))
        {
            enemies++;
            if (stealth.Detection.GetValueOrDefault(enemy) != CFDetection.Observed)
            {
                hiddenFrom++;
                continue;
            }

            var cover = fixedCover ?? CoverBonus(user, enemy);
            var beaten = (cover > 0 || IsConcealed(user, enemy) || CanSlink(user)) && RollStealth(user, enemy, cover).IsSuccess();
            stealth.Detection[enemy] = beaten ? CFDetection.Hidden : CFDetection.Observed;
            if (beaten)
                hiddenFrom++;
        }

        stealth.Active = enemies == 0 || hiddenFrom > 0;
        stealth.RevealAt = null;
        stealth.FooledUntil.Clear();
        stealth.ExposedSince.Clear();
        Dirty(user, stealth);
        _popup.PopupEntity(Loc.GetString(stealth.Active ? "cf-stealth-hidden" : "cf-stealth-seen"), user, user);
        return stealth.Active;
    }

    /// <summary>
    /// What pressing Walk does. With no foe near, it starts sneaking for free. With one near, it Hides if it has
    /// something to hide behind and an action to spend, and otherwise just walks. Already sneaking, it only Hides
    /// again from a foe that has spotted it and that it now has cover from.
    /// </summary>
    public void PressStealth(EntityUid user)
    {
        if (!_net.IsServer || !HasComp<CFCombatantComponent>(user) || !_mobState.IsAlive(user)
            || _conditions.Incapacitated(user) || HasComp<SleepingComponent>(user))
            return;

        var sneaking = CompOrNull<CFStealthComponent>(user) is { Active: true } current ? current : null;
        var near = false;
        var covered = false;
        foreach (var enemy in Enemies(user))
        {
            if (!IsFoe(user, enemy))
                continue;

            near = true;
            if (sneaking != null && (!sneaking.Detection.TryGetValue(enemy, out var known)
                    || known != CFDetection.Observed)
                || !Covered(user, enemy))
                continue;

            covered = true;
            break;
        }

        if (!near)
        {
            if (sneaking != null)
                return;

            var stealth = EnsureComp<CFStealthComponent>(user);
            stealth.Active = true;
            stealth.RevealAt = null;
            stealth.SneakProgress = 0f;
            stealth.Detection.Clear();
            stealth.ExposedSince.Clear();
            Dirty(user, stealth);
            return;
        }

        if (covered && _actions.CanAffordActions(user, 1))
            TryHide(user);
    }

    /// <summary>
    /// One stretch of walking, for one action. The result stays secret, as printed.
    /// With no action to pay, it is a plain Stride and everyone sees it.
    /// </summary>
    public bool TrySneak(EntityUid user)
    {
        if (!_net.IsServer || !TryComp(user, out CFStealthComponent? stealth) || !stealth.Active)
            return false;

        if (!_actions.TrySpendActions(user, 1, stealthy: true))
        {
            Reveal(user);
            return false;
        }

        stealth.RevealAt = null;
        stealth.FooledUntil.Clear();
        foreach (var enemy in Enemies(user))
        {
            // Only those it was hidden from or undetected by are rolled against. A newcomer starts as hidden.
            if (!stealth.Detection.TryGetValue(enemy, out var before))
            {
                if (HasComp<ActorComponent>(user) && !IsFoe(user, enemy))
                    continue;

                before = CFDetection.Hidden;
            }

            if (before == CFDetection.Observed)
                continue;

            if (Covered(user, enemy))
                stealth.Detection[enemy] = AfterSneak(RollStealth(user, enemy, CoverBonus(user, enemy)), before,
                    IsInvisible(user));
            else
                // A player is not seen at once: the window in CheckExposure decides.
                stealth.Detection[enemy] = HasComp<ActorComponent>(user) ? before : CFDetection.Observed;
        }

        Dirty(user, stealth);
        return true;
    }

    private static CFDetection AfterSneak(CFDegree degree, CFDetection before, bool invisible)
    {
        return degree switch
        {
            CFDegree.CriticalSuccess or CFDegree.Success => CFDetection.Undetected,
            CFDegree.Failure => CFDetection.Hidden,
            _ => invisible && before == CFDetection.Hidden ? CFDetection.Hidden : CFDetection.Observed,
        };
    }

    /// <summary>
    /// One action. A single Deception check against each nearby enemy's Perception DC, which is 4 higher for a
    /// minute after any attempt on it. Those it beats lose sight of the creature, and need no cover to do so.
    /// </summary>
    public bool TryDiversion(EntityUid user, bool free = false, bool whistle = false)
    {
        if (!_net.IsServer || whistle && !EntityManager.System<ActionBlockerSystem>().CanSpeak(user)
            || !free && !_actions.TrySpendActions(user, 1, stealthy: true))
            return false;

        var now = _timing.CurTime;
        var stealth = EnsureComp<CFStealthComponent>(user);
        var observers = Enemies(user).Where(enemy => !whistle || !_conditions.Deafened(enemy))
            .OrderBy(enemy => (_transform.GetWorldPosition(user) - _transform.GetWorldPosition(enemy)).LengthSquared())
            .ToList();
        var options = CompOrNull<CFCombatOptionsComponent>(user);
        var degrees = _conditions.RollGroupCharisma(user, "Deception", observers, whistle ? WhistleBonus(user) : 0,
            enemy => _conditions.PerceptionDc(enemy) +
                (stealth.DivertedUntil.GetValueOrDefault(enemy) > now ? DiversionDcBonus : 0));
        var fooled = false;
        for (var i = 0; i < degrees.Count; i++)
        {
            var enemy = observers[i];
            stealth.DivertedUntil[enemy] = now + DiversionMemory;
            if (!degrees[i].IsSuccess())
            {
                stealth.Detection.TryAdd(enemy, CFDetection.Observed);
                continue;
            }

            stealth.FooledUntil[enemy] = now + DiversionDuration(degrees[i], options?.LengthyDiversion == true);
            stealth.Detection[enemy] = CFDetection.Hidden;
            fooled = true;
        }

        if (fooled)
        {
            stealth.Active = true;
            if (options?.PanacheDiversion == true)
                _conditions.GainPanache(user);
        }

        Dirty(user, stealth);
        _popup.PopupEntity(Loc.GetString(fooled ? "cf-stealth-diversion" : "cf-stealth-diversion-fail"), user, user);
        return fooled;
    }

    public static TimeSpan DiversionDuration(CFDegree degree, bool lengthy)
    {
        if (!degree.IsSuccess())
            return TimeSpan.Zero;
        return lengthy && degree == CFDegree.CriticalSuccess ? DiversionTime * 2 : DiversionTime;
    }

    private static readonly ProtoId<CFHeritagePrototype> WitchKholo = "WitchKholo";

    public int WhistleBonus(EntityUid user)
    {
        if (CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage != WitchKholo)
            return 0;
        var bonuses = EntityManager.System<CFBonusSystem>();
        return bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception", circumstanceFloor: 1)
            - bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception");
    }

    private void ExpireDiversions(EntityUid uid, CFStealthComponent stealth, TimeSpan now)
    {
        if (stealth.FooledUntil.Count == 0)
            return;
        var changed = false;
        foreach (var (observer, until) in stealth.FooledUntil)
        {
            if (until > now)
                continue;
            stealth.FooledUntil.Remove(observer);
            stealth.Detection[observer] = CFDetection.Observed;
            changed = true;
        }

        if (!changed)
            return;
        if (stealth.Detection.Values.All(detection => detection == CFDetection.Observed))
            Reveal(uid);
        else
            Dirty(uid, stealth);
    }

    /// <summary>Everyone sees this creature again. Doing anything but Hide, Sneak, or Step does this.</summary>
    public void Reveal(EntityUid uid)
    {
        if (!_net.IsServer || !TryComp(uid, out CFStealthComponent? stealth) || !stealth.Active)
            return;

        stealth.Active = false;
        stealth.RevealAt = null;
        stealth.FooledUntil.Clear();
        stealth.SneakProgress = 0f;
        stealth.ExposedSince.Clear();
        stealth.Detection.Clear();
        Dirty(uid, stealth);
    }

    /// <summary>A shot gives the shooter away once it has landed.</summary>
    public void RevealAfterShot(EntityUid uid)
    {
        if (_net.IsServer && TryComp(uid, out CFStealthComponent? stealth) && stealth.Active)
            stealth.RevealAt ??= _timing.CurTime + ShotRevealDelay;
    }

    /// <summary>Speaking or a loud noise gives a position away, but not sight of the creature.</summary>
    public void MakeNoise(EntityUid uid)
    {
        if (!_net.IsServer || !TryComp(uid, out CFStealthComponent? stealth) || !stealth.Active)
            return;

        foreach (var (observer, detection) in stealth.Detection)
        {
            if (detection == CFDetection.Undetected && !_conditions.Deafened(observer))
                stealth.Detection[observer] = CFDetection.Hidden;
        }

        Dirty(uid, stealth);
    }

    /// <summary>
    /// One action, a secret Perception check against the Stealth DC of each creature hiding from the seeker.
    /// A success turns undetected into hidden and hidden into observed. A critical success sees either.
    /// Hazards in the area get the usual notice check.
    /// </summary>
    public bool TrySeek(EntityUid user, MapCoordinates spot, EntityUid? handler = null)
    {
        if (!_net.IsServer || !_actions.TrySpendActions(user, 1))
            return false;

        var tiles = SeekFeet / CFAreaGrid.FeetPerTile;
        foreach (var hider in _lookup.GetEntitiesInRange<CFStealthComponent>(spot, tiles))
        {
            var before = Detection(hider, user);
            if (hider.Owner == user || before == CFDetection.Observed)
                continue;

            var byEar = (IsInvisible(hider.Owner) || CompOrNull<CFConditionComponent>(user)?.Blinded == true
                         || _light.Obscured(hider.Owner, user) == CFObscured.Hidden)
                        && !SensesNearby(user, hider.Owner);
            if (byEar && _conditions.Deafened(user))
                continue;

            // Keener senses: a circumstance bonus to find a creature close enough to hear or smell.
            var bonus = TryComp(user, out CFSeekSenseComponent? sense)
                        && (!sense.Hearing || !_conditions.Deafened(user))
                        && CFSeekSenses.Covers(EntityManager, sense, hider.Owner)
                        && _transform.InRange((user, null), (hider.Owner, null), sense.RangeFeet / CFAreaGrid.FeetPerTile)
                ? sense.SeekBonus
                : 0;
            bonus += _censers.PerceptionPenalty(user, hider);
            if (byEar)
                bonus -= _conditions.HearingPenalty(user);
            var degree = CFDefense.Roll(_random, _conditions.PerceptionModifier(user) + bonus, _conditions.StealthDc(hider));
            if (!degree.IsSuccess())
                continue;

            var seen = degree == CFDegree.CriticalSuccess || before == CFDetection.Hidden;
            hider.Comp.Detection[user] = seen ? CFDetection.Observed : CFDetection.Hidden;
            if (handler is { } listener && Detection(hider, listener) == CFDetection.Undetected
                && CanAlert(user, listener, hider))
            {
                hider.Comp.Detection[listener] = CFDetection.Hidden;
                _popup.PopupEntity(Loc.GetString("cf-mount-seek-creature"), hider, listener);
            }
            Dirty(hider);
        }

        foreach (var hazard in _lookup.GetEntitiesInRange<CFHazardComponent>(spot, tiles))
        {
            _hazards.TryNotice(hazard, user);
            if (handler is { } listener && hazard.Comp.DetectedBy.Contains(user)
                && !_hazards.CanSee(hazard, listener) && CanAlert(user, listener, hazard))
            {
                hazard.Comp.DetectedBy.Add(listener);
                Dirty(hazard);
                _popup.PopupEntity(Loc.GetString("cf-mount-seek-hazard"), hazard, listener);
            }
        }

        _popup.PopupEntity(Loc.GetString("cf-stealth-seek"), user, user);
        if (handler == null && HasComp<CFPlayerCharacterComponent>(user))
        {
            var sought = new CFSeekEvent(user, spot);
            RaiseLocalEvent(ref sought);
        }

        return true;
    }

    private bool CanAlert(EntityUid animal, EntityUid listener, EntityUid target)
    {
        return listener != target && _mobState.IsAlive(listener) && (!_conditions.Deafened(listener)
            || SeesGesture(listener, animal))
            && EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(listener, target, AwarenessTiles);
    }

    /// <summary>Whether something can be hidden behind: a closet, or anything fixed and solid.</summary>
    public bool IsCover(EntityUid target)
    {
        if (HasComp<EntityStorageComponent>(target))
            return true;

        return Transform(target).Anchored && TryComp(target, out PhysicsComponent? body) && body.CanCollide && body.Hard;
    }

    // A neighbouring creature or solid object's shadow permits the check without a cover bonus.
    public bool CanSlink(EntityUid user)
    {
        if (!HasComp<CFShadowComponent>(user))
            return false;

        foreach (var other in _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(user), 1.5f))
        {
            if (other != user && (HasComp<MobStateComponent>(other) || IsCover(other)))
                return true;
        }
        return false;
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (_net.IsServer && args.CanInteract && HasComp<CFStealthComponent>(args.Target)
            && CanFollowPoint(args.User, args.Target).Count > 0)
        {
            var pointer = args.User;
            var target = args.Target;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-stealth-point-out"),
                Act = () => TryPointOut(pointer, target),
            });
        }

        if (!args.CanAccess || !args.CanInteract || !HasComp<CFCombatantComponent>(args.User)
            || !IsCover(args.Target) && !(HasComp<MobStateComponent>(args.Target) && CanSlink(args.User)))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-stealth-hide"),
            Act = () => TryHide(user),
        });
    }

    [SubscribeLocalEvent]
    private void OnPointedAtGround(Entity<CFCombatOptionsComponent> ent, ref CFPointedAtGroundEvent args)
    {
        if (_combatMode.IsInCombatMode(ent))
            TrySeek(ent, args.Coordinates);
    }

    [SubscribeLocalEvent]
    private void OnSpoke(Entity<CFStealthComponent> ent, ref EntitySpokeEvent args)
    {
        MakeNoise(ent);
    }

    [SubscribeLocalEvent]
    private void OnEmote(Entity<CFStealthComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.Category.HasFlag(EmoteCategory.Vocal))
            MakeNoise(ent);
    }

    /// <summary>A shut closet is greater cover from everyone.</summary>
    [SubscribeLocalEvent]
    private void OnStorageClosed(Entity<EntityStorageComponent> ent, ref StorageAfterCloseEvent args)
    {
        foreach (var inside in ent.Comp.Contents.ContainedEntities)
        {
            if (HasComp<MobStateComponent>(inside))
                TryHide(inside, CoverBonusGreater);
        }
    }

    /// <summary>
    /// Forgets a creature that is going away. <see cref="CFStealthComponent.Detection"/> is networked, and a deleted
    /// key turns into an invalid entity when the state is sent. Two of those in one dictionary collide, and the state
    /// for every player who can see the hider fails each tick from then on.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTerminating(ref EntityTerminatingEvent args)
    {
        var gone = args.Entity.Owner;
        var query = AllEntityQuery<CFStealthComponent>();
        while (query.MoveNext(out var uid, out var stealth))
        {
            stealth.DivertedUntil.Remove(gone);
            stealth.FooledUntil.Remove(gone);
            stealth.ExposedSince.Remove(gone);
            if (stealth.Detection.Remove(gone))
                Dirty(uid, stealth);
        }
    }

    /// <summary>Stock empties a closet before saying it opened, so this watches the creature leave instead.</summary>
    [SubscribeLocalEvent]
    private void OnLeftContainer(Entity<CFStealthComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        Reveal(ent);
    }

    private IEnumerable<EntityUid> Enemies(EntityUid user)
    {
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(user), AwarenessTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var mob in near.List)
        {
            if (mob.Owner != user && _mobState.IsAlive(mob) && _factions.CanHarm(mob, user))
                yield return mob;
        }
    }

    private CFDegree RollStealth(EntityUid user, EntityUid observer, int cover)
    {
        return _conditions.RollSkillAgainst(
            user,
            "Stealth",
            CFAbility.Dexterity,
            _conditions.PerceptionDc(observer),
            out _,
            itemBonus: Math.Max(cover, _conditions.OutwitBonus(user, observer)),
            secret: true);
    }

    /// <summary>Concealed by a condition, or by dim light or darkness the observer cannot see in.</summary>
    public bool IsConcealed(EntityUid uid, EntityUid observer)
    {
        // A limelight is on it for everyone to see.
        if (HasComp<Content.Shared.CF.Items.CFLimelightComponent>(uid))
            return false;

        return !_light.PreciseSense(observer, uid)
            && (TryComp(uid, out CFConditionComponent? cond) && cond.Concealed
                || _light.Obscured(uid, observer) != CFObscured.None
                || _light.AirConceals(observer, uid));
    }

    private bool IsInvisible(EntityUid uid)
    {
        return TryComp(uid, out CFConditionComponent? cond) && cond.Concealed && cond.FlatCheckDc >= CFConditionSystem.HiddenFlatCheck;
    }
}
