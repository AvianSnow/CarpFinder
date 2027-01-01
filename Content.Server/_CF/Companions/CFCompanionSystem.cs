using Content.Server.CF.GOAP.Steering;
using Content.Shared.CF.Classes;
using Robust.Shared.Prototypes;
using Content.Shared.CF.Combat;
using Robust.Shared.Timing;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Sensors;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CombatMode;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Pointing;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.CF.Character;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server.CF.Companions;

/// <summary>
/// A companion thinks with a GOAP brain: it fights enemies it sees by itself and keeps close to its summoner
/// (<c>CFGOAPCompanionSensorSystem</c>). Pointing only helps it. At a creature, that creature becomes the one it goes for
/// first (<see cref="CFCompanionComponent.Target"/>, read by the sight sensor). At the summoner, it comes straight back.
/// At an item, it fetches it, with its brain paused for the trip. At the floor, it forgets the creature it was sent at.
/// A ghost in the body is left in control.
/// </summary>
public sealed partial class CFCompanionSystem : EntitySystem
{
    private const float BindRange = 4f;
    private const float FollowRange = 1.5f;
    private const float PickupRange = 0.6f;
    private const int FetchGiveUp = 45;

    [Dependency] private Content.Server.CF.Character.CFExperienceSystem _experience = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFGOAPDriverSystem _driver = default!;
    [Dependency] private PullingSystem _pulling = default!;

    /// <summary>The submenu its master picks a stance from.</summary>
    public static readonly VerbCategory StanceCategory = new("cf-verb-category-stance", null);

    private readonly List<(EntityUid Companion, EntityUid Item)> _pendingGives = new();
    private readonly HashSet<EntityUid> _thrown = new();
    private readonly HashSet<EntityUid> _leaveOnGround = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CFCompanionComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<CFCompanionComponent, DidUnequipHandEvent>(OnUnequip);
        SubscribeLocalEvent<CFCompanionComponent, BeforeThrowEvent>(OnBeforeThrow);
        SubscribeLocalEvent<CFSummonerComponent, AfterPointedAtEvent>(OnPointed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        DeliverDrops();

        var query = EntityQueryEnumerator<CFCompanionComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Fetch.IsValid())
            {
                UpdateFetch(uid, comp);
                continue;
            }

            // The creature it was sent at is gone, so it goes back to choosing for itself.
            if (comp.Target.IsValid() && (!Exists(comp.Target) || !IsLiving(comp.Target)))
            {
                comp.Target = EntityUid.Invalid;
                Dirty(uid, comp);
            }
        }
    }

    private void OnBeforeThrow(Entity<CFCompanionComponent> ent, ref BeforeThrowEvent args)
    {
        _thrown.Add(args.ItemUid);
    }

    private void OnUnequip(EntityUid uid, CFCompanionComponent comp, DidUnequipHandEvent args)
    {
        _pendingGives.Add((uid, args.Unequipped));
    }

    /// <summary>
    /// A drop beside the summoner goes into their hands. A throw stays a throw.
    /// </summary>
    private void DeliverDrops()
    {
        foreach (var (companion, item) in _pendingGives)
        {
            if (_thrown.Contains(item) || HasComp<ThrownItemComponent>(item))
                continue;

            if (_leaveOnGround.Remove(item))
                continue;

            if (!Exists(companion) || !Exists(item) || _containers.IsEntityInContainer(item))
                continue;

            if (!TryComp(companion, out CFCompanionComponent? comp)
                || !comp.Summoner.IsValid()
                || !Exists(comp.Summoner)
                || !TryComp(item, out ItemComponent? itemComp))
                continue;

            if (!Transform(companion).Coordinates.TryDistance(EntityManager, Transform(comp.Summoner).Coordinates, out var distance)
                || distance > SharedInteractionSystem.InteractionRange)
                continue;

            if (_hands.TryPickupAnyHand(comp.Summoner, item, checkActionBlocker: true, item: itemComp))
            {
                _popup.PopupEntity(Loc.GetString("cf-companion-give"), comp.Summoner, comp.Summoner);
                continue;
            }

            _transform.PlaceNextTo(item, comp.Summoner);
            _popup.PopupEntity(Loc.GetString("cf-companion-give-ground"), comp.Summoner, comp.Summoner);
        }

        _pendingGives.Clear();
        _thrown.Clear();
    }

    private void OnMapInit(Entity<CFCompanionComponent> ent, ref MapInitEvent args)
    {
        _actions.Ensure(ent);
        if (HasComp<CFTrainedMountComponent>(ent))
            return;

        if (ent.Comp.Summoner.IsValid() && Exists(ent.Comp.Summoner) && ent.Comp.Summoner != ent.Owner)
        {
            Bind(ent.Comp.Summoner, ent);
            return;
        }

        if (FindSummoner(ent) is { } nearest)
            Bind(nearest, ent);
    }

    /// <summary>
    /// A companion with no way to its master, such as on another level with no stair, vanishes in a puff of smoke and
    /// appears beside them in another, as summons come and go.
    /// </summary>
    public void Rejoin(EntityUid companion)
    {
        if (!TryComp(companion, out CFCompanionComponent? comp)
            || !comp.Summoner.IsValid()
            || TerminatingOrDeleted(comp.Summoner))
            return;

        Rejoin(companion, _transform.GetMoverCoordinates(comp.Summoner));
    }

    /// <summary>The same, to a spot of the caller's choosing. It is let go of, unbuckled and taken out of whatever it is in.</summary>
    public void Rejoin(EntityUid companion, EntityCoordinates beside)
    {
        if (TryComp(companion, out PullableComponent? pullable))
            _pulling.TryStopPull(companion, pullable);

        _buckle.TryUnbuckle(companion, null, popup: false);
        SpawnAtPosition(RejoinPuff, _transform.GetMoverCoordinates(companion));
        _containers.TryRemoveFromContainer(companion, force: true);
        _transform.SetCoordinates(companion, beside);
        SpawnAtPosition(RejoinPuff, beside);
        ThinkNow(companion);
    }

    private static readonly EntProtoId RejoinPuff = "CFSummonPuff";

    /// <summary>
    /// Puts the companion in a stance: its leash, how long it keeps after a runner, and for Guard how close an enemy must
    /// come before it fights.
    /// </summary>
    public void SetStance(EntityUid companion, ProtoId<CFCompanionStancePrototype> stance)
    {
        if (!TryComp(companion, out CFCompanionComponent? comp) || !_prototypes.TryIndex(stance, out var proto))
            return;

        comp.Stance = stance;
        Dirty(companion, comp);

        if (TryComp(companion, out CFGOAPLairComponent? lair))
        {
            lair.LeashTiles = proto.LeashTiles;
            lair.OrderLeashTiles = proto.OrderLeashTiles;
            lair.ChaseTime = proto.ChaseTime;
            lair.GiveUpSeconds = proto.GiveUpSeconds;
        }

        ThinkNow(companion);
    }

    /// <summary>
    /// How far from its master or itself an enemy must be before this companion leaves it alone, in tiles. 0 when its
    /// stance does not guard.
    /// </summary>
    public float GuardTiles(CFCompanionComponent comp)
    {
        return _prototypes.TryIndex(comp.Stance, out var stance) ? stance.GuardTiles : 0f;
    }

    /// <summary>Its master picks a stance from its right-click menu. Nobody else sees the choice.</summary>
    [SubscribeLocalEvent]
    private void OnEquipmentVerbs(Entity<CFCompanionComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User != ent.Comp.Summoner)
            return;

        EntityManager.System<CFCompanionSupportSystem>().AddDrawVerbs(ent, args);
        EntityManager.System<CFBardingSystem>().AddVerbs(ent, args);
        EntityManager.System<CFCompanionBannerSystem>().AddVerbs(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFCompanionComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Comp.Summoner || !args.CanInteract)
            return;

        var companion = ent.Owner;
        var user = args.User;
        foreach (var stance in _prototypes.EnumeratePrototypes<CFCompanionStancePrototype>())
        {
            var id = stance.ID;
            var name = Loc.GetString(stance.Name);
            args.Verbs.Add(new Verb
            {
                Text = name,
                Category = StanceCategory,
                Priority = -stance.Order,
                Disabled = ent.Comp.Stance == id,
                Act = () =>
                {
                    SetStance(companion, id);
                    _popup.PopupEntity(Loc.GetString("cf-companion-stance-set", ("stance", name)), companion, user);
                },
            });
        }

        // A caster can be told to keep its spell slots for when a friend is dying.
        if (!HasComp<CFSpellbookComponent>(companion))
            return;

        var saving = ent.Comp.SaveSpells;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-companion-save-spells"),
            Message = Loc.GetString(saving ? "cf-companion-save-spells-on" : "cf-companion-save-spells-off"),
            Category = StanceCategory,
            Priority = -100,
            Act = () =>
            {
                ent.Comp.SaveSpells = !saving;
                Dirty(companion, ent.Comp);
                _popup.PopupEntity(Loc.GetString(saving ? "cf-companion-save-spells-stopped" : "cf-companion-save-spells-started"), companion, user);
            },
        });
    }

    /// <summary>Sends a companion at a creature.</summary>
    public void OrderAttack(EntityUid companion, EntityUid target)
    {
        if (TryComp(companion, out CFCompanionComponent? comp))
            Order(companion, comp, target);
    }

    /// <summary>Makes a companion stop what it was ordered to do.</summary>
    public void StopOrder(EntityUid companion)
    {
        if (TryComp(companion, out CFCompanionComponent? comp))
            Stop(companion, comp);
    }

    private void OnPointed(Entity<CFSummonerComponent> ent, ref AfterPointedAtEvent args)
    {
        var attack = IsOrder(ent.Owner, args.Pointed);
        var changed = false;
        var any = false;

        var query = EntityQueryEnumerator<CFCompanionComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Summoner != ent.Owner || HasComp<CFMountComponent>(uid) && _vehicles.HasOperator(uid))
                continue;

            any = true;
            if (args.Pointed == ent.Owner)
            {
                Follow(uid, comp);
                changed = true;
            }
            else if (attack && args.Pointed != uid)
            {
                if (comp.Target == args.Pointed)
                    continue;

                Order(uid, comp, args.Pointed);
                changed = true;
            }
            else if (IsFetchable(args.Pointed))
            {
                if (comp.Fetch == args.Pointed)
                    continue;

                Fetch(uid, comp, args.Pointed);
                changed = true;
            }
            else if (comp.Target.IsValid() || comp.Fetch.IsValid())
            {
                Stop(uid, comp);
                changed = true;
            }
        }

        if (!any || !changed)
            return;

        var text = args.Pointed == ent.Owner
            ? "cf-companion-follow"
            : attack
                ? "cf-companion-attack"
                : IsFetchable(args.Pointed)
                    ? "cf-companion-fetch"
                    : "cf-companion-stop";
        _popup.PopupEntity(Loc.GetString(text), ent.Owner, ent.Owner);
    }

    /// <summary>Spawns an ally beside <paramref name="summoner"/> and gives it that creature's company.</summary>
    public EntityUid Summon(EntityUid summoner, string prototype)
    {
        var uid = SpawnAttachedTo(prototype, Transform(summoner).Coordinates);
        Bind(summoner, uid);
        return uid;
    }

    /// <summary>The companion walks with its summoner until it is given another order.</summary>
    public void ComeAlong(EntityUid companion)
    {
        if (TryComp(companion, out CFCompanionComponent? comp))
            Follow(companion, comp);
    }

    /// <summary>
    /// Brings the companions of <paramref name="owner"/> up to its level, from their <c>cfPet</c> tables. Wounds stay as they are:
    /// a companion gains the new Hit Points on top of what it has left, and one that has fallen gains none until it is back up.
    /// </summary>
    public void MatchOwnerLevel(EntityUid owner, CFCombatantComponent ownerCombat)
    {
        var query = EntityQueryEnumerator<CFCompanionComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out var companion, out var combat))
        {
            if (companion.Summoner != owner)
                continue;

            // A companion that is a character (the cleric) takes each level by the same level up a player does, from
            // the picks its build already holds. It never loses one.
            if (string.IsNullOrEmpty(companion.PetId) && TryComp(uid, out CFExperienceComponent? experience) && experience.Build != null)
            {
                while (combat.Level < ownerCombat.Level)
                {
                    var before = combat.Level;
                    _experience.AddXpAndLevelUp(uid, CFExperienceComponent.XpPerLevel);
                    if (combat.Level == before)
                        break;
                }

                continue;
            }

            if (!_prototypes.TryIndex<CFPetPrototype>(companion.PetId, out var pet))
                continue;

            var build = CompOrNull<Content.Shared.CF.Character.CFExperienceComponent>(owner)?.Build?.Clone() ?? new CFCharacterBuildData();
            build.Level = ownerCombat.Level;
            build.PetBarding = companion.Barding;
            var block = CFPetMath.Present(pet, build, null);
            var gained = block.HitPoints - combat.MaxHp;

            combat.Level = block.Level;
            combat.MaxHp = block.HitPoints;
            ApplyAnimalStats(uid, combat, block, build);
            combat.ArmorClass = pet.UsesMaster ? ownerCombat.ArmorClass + CFPetMath.BardingOf(companion.Barding).Bonus : block.ArmorClass;
            if (combat.CurrentHp > 0 && gained > 0)
                combat.CurrentHp += gained;

            Dirty(uid, combat);
        }
    }

    /// <summary>Apply the same block as the pet sheet. Rebuild from the young animal after each level or respec.</summary>
    public void ApplyAnimalStats(EntityUid uid, CFCombatantComponent combat, CFPetBlock block, CFCharacterBuildData build)
    {
        var pet = block.Pet;
        if (pet.Kind != CFPetKind.Companion)
            return;

        var size = CFPetMath.BodySize(pet, build);
        EntityManager.System<CFSizeSystem>().SetSize(uid, combat, size, scaleSprite: true);
        var growth = CFCompanionGrowth.For(pet, build);
        if (TryComp(uid, out CFCompanionComponent? companion))
        {
            companion.Loyal = growth.Mature && build.Class?.Id == "Champion";
            companion.Advanced = growth.Advanced;
            if (pet.SupportBenefit != null && Exists(companion.Summoner))
                EntityManager.System<CFCompanionSupportSystem>().Register(companion.Summoner, uid, pet.SupportBenefit);
            if (HasComp<CFGallopComponent>(uid))
                EntityManager.System<CFGallopSystem>().Refresh(uid);
            Dirty(uid, companion);
        }

        var abilities = EnsureComp<CFAbilityScoreComponent>(uid);
        abilities.AbilityModifiers[CFAbility.Strength] = pet.Strength + growth.Strength;
        abilities.AbilityModifiers[CFAbility.Dexterity] = pet.Dexterity + growth.Dexterity;
        abilities.AbilityModifiers[CFAbility.Constitution] = pet.Constitution + growth.Constitution;
        abilities.AbilityModifiers[CFAbility.Wisdom] = pet.Wisdom + growth.Wisdom;
        Dirty(uid, abilities);

        combat.PrintedFortitude = block.Fortitude;
        combat.PrintedReflex = block.Reflex;
        combat.PrintedWill = block.Will;
        combat.PrintedPerception = block.Perception;
        foreach (var skill in new[] { "Intimidation", "Stealth", "Survival" })
            combat.PrintedSkills.Remove(skill);
        foreach (var skill in block.Skills)
            combat.PrintedSkills[skill.Name] = skill.Modifier;

        if (pet.Attacks.Count > 0 && TryComp(uid, out CFCombatOptionsComponent? options))
        {
            combat.PrintedAttack = block.Strikes[0].Attack;
            combat.PrintedDamage = growth.Advanced ? pet.Strength + growth.Strength + growth.ExtraDamage : null;
            options.NaturalDice = Math.Max(growth.Mature ? 2 : 1, pet.Attacks[0].Dice);
            Dirty(uid, options);
        }

        Dirty(uid, combat);
    }

    public void Bind(EntityUid summoner, EntityUid companion)
    {
        if (!TryComp(companion, out CFCompanionComponent? comp))
            comp = EnsureComp<CFCompanionComponent>(companion);

        comp.Summoner = summoner;
        Dirty(companion, comp);
        EnsureComp<CFSummonerComponent>(summoner);

        if (TryComp(summoner, out CFFactionComponent? faction))
            _factions.SetFaction(companion, faction.Faction);
    }

    /// <summary>
    /// The creature becomes the one the companion goes for first. Pointing is an order: it is told where the creature
    /// stands, so it goes there even without seeing it, and the leash does not call it back while that creature lives.
    /// </summary>
    private void Order(EntityUid companion, CFCompanionComponent comp, EntityUid target)
    {
        // A familiar is not sent at anyone.
        if (comp.Peaceful)
            return;

        EndFetch(companion, comp);
        comp.Following = false;
        comp.Recalled = false;
        comp.Target = target;
        Dirty(companion, comp);

        if (TryComp(companion, out CFGOAPLairComponent? lair))
        {
            lair.Returning = false;
            lair.AwaySince = null;
            CFGOAPLairSensorSystem.ClearGiveUp(lair);
        }

        if (TryComp(companion, out CFGOAPComponent? brain))
        {
            brain.Target = target;
            brain.Lkp = _transform.GetMapCoordinates(target);
            brain.LkpReached = false;
            brain.NodesChecked = 0;
        }

        ThinkNow(companion);
    }

    /// <summary>
    /// The companion comes straight back to its summoner. It always keeps close, so this only hurries it: it drops the
    /// creature it was sent at and sets off home at once, fighting only what is in reach on the way.
    /// </summary>
    private void Follow(EntityUid companion, CFCompanionComponent comp)
    {
        EndFetch(companion, comp);
        comp.Following = true;
        comp.Recalled = true;
        comp.Target = EntityUid.Invalid;
        Dirty(companion, comp);

        if (TryComp(companion, out CFGOAPLairComponent? lair))
            lair.Returning = true;

        // It forgets the fight, or it would go looking for it again once back.
        if (TryComp(companion, out CFGOAPComponent? brain))
        {
            brain.Target = null;
            brain.Lkp = null;
        }

        ThinkNow(companion);
    }

    private void Fetch(EntityUid companion, CFCompanionComponent comp, EntityUid item)
    {
        comp.Following = false;
        comp.Recalled = false;
        comp.Target = EntityUid.Invalid;
        comp.Fetch = item;
        comp.FetchWaits = 0;
        Dirty(companion, comp);
        if (TryComp(companion, out CombatModeComponent? mode))
            _combat.SetInCombatMode(companion, false, mode);

        if (HasMind(companion))
            return;

        PauseBrain(companion, comp);
        MakeHandFree(companion, item);
        _steering.Navigate(companion, _transform.GetWorldPosition(item), null, alone: true);
    }

    /// <summary>Fetching walks the companion itself, so its brain pauses for the trip. Thinking would fight the steering.</summary>
    private void PauseBrain(EntityUid companion, CFCompanionComponent comp)
    {
        if (comp.BrainPaused)
            return;

        comp.BrainPaused = true;
        _driver.Pause(companion);
    }

    private void ResumeBrain(EntityUid companion, CFCompanionComponent comp)
    {
        if (!comp.BrainPaused)
            return;

        comp.BrainPaused = false;
        _steering.Stop(companion);
        _driver.Resume(companion);
        ThinkNow(companion);
    }

    /// <summary>Ends a fetch and gives the companion its brain back.</summary>
    private void EndFetch(EntityUid companion, CFCompanionComponent comp)
    {
        comp.Fetch = EntityUid.Invalid;
        comp.FetchWaits = 0;
        ResumeBrain(companion, comp);
    }

    private void ThinkNow(EntityUid companion)
    {
        if (TryComp(companion, out CFGOAPComponent? brain))
            brain.NextThink = TimeSpan.Zero;
    }

    private void UpdateFetch(EntityUid uid, CFCompanionComponent comp)
    {
        var item = comp.Fetch;
        if (!Exists(item) || !HasComp<ItemComponent>(item))
        {
            Follow(uid, comp);
            return;
        }

        if (HasMind(uid))
            return;

        if (_hands.IsHolding(uid, item))
        {
            ReturnFetch(uid, comp, item);
            return;
        }

        if (_containers.IsEntityInContainer(item) || !comp.Summoner.IsValid() || !Exists(comp.Summoner))
        {
            Follow(uid, comp);
            return;
        }

        if (TryComp(uid, out CombatModeComponent? mode) && mode.IsInCombatMode)
            _combat.SetInCombatMode(uid, false, mode);

        MakeHandFree(uid, item);

        // It gave up on the way there and found no other.
        if (TryComp(uid, out CFGOAPSteeringComponent? stuck) && _timing.CurTime < stuck.NoWayUntil)
        {
            Follow(uid, comp);
            return;
        }

        var here = Transform(uid).Coordinates;
        if (!here.TryDistance(EntityManager, Transform(item).Coordinates, out var distance))
        {
            Follow(uid, comp);
            return;
        }

        if (distance <= SharedInteractionSystem.InteractionRange
            && TryComp(item, out ItemComponent? itemComp)
            && _hands.TryPickupAnyHand(uid, item, checkActionBlocker: true, item: itemComp))
        {
            comp.FetchWaits = 0;
            _steering.Stop(uid);
            return;
        }

        _steering.Navigate(uid, _transform.GetWorldPosition(item), null, alone: true);
        if (distance > PickupRange)
        {
            comp.FetchWaits = 0;
            return;
        }

        comp.FetchWaits++;
        if (comp.FetchWaits >= FetchGiveUp)
            Follow(uid, comp);
    }

    private void ReturnFetch(EntityUid uid, CFCompanionComponent comp, EntityUid item)
    {
        if (!comp.Summoner.IsValid() || !Exists(comp.Summoner))
        {
            DropForSummoner(uid, comp, item, comp.Summoner);
            return;
        }

        var here = Transform(uid).Coordinates;
        if (!here.TryDistance(EntityManager, Transform(comp.Summoner).Coordinates, out var distance))
        {
            DropForSummoner(uid, comp, item, EntityUid.Invalid);
            return;
        }

        if (distance > FollowRange)
        {
            _steering.Navigate(uid, _transform.GetWorldPosition(comp.Summoner), comp.Summoner, alone: true);
            return;
        }

        _steering.Stop(uid);
        DropForSummoner(uid, comp, item, comp.Summoner);
    }

    private void DropForSummoner(EntityUid companion, CFCompanionComponent comp, EntityUid item, EntityUid summoner)
    {
        _leaveOnGround.Add(item);
        if (!_hands.TryDrop(companion, item))
        {
            _leaveOnGround.Remove(item);
            return;
        }

        if (summoner.IsValid() && Exists(summoner))
        {
            _transform.PlaceNextTo(item, summoner);
            _popup.PopupEntity(Loc.GetString("cf-companion-fetched"), summoner, summoner);
        }

        Follow(companion, comp);
    }

    private void MakeHandFree(EntityUid companion, EntityUid except)
    {
        if (_hands.TryGetEmptyHand(companion, out _))
            return;

        if (!_hands.TryGetActiveItem(companion, out var held) || held == except)
            return;

        _hands.TryDrop(companion, held.Value);
    }

    private bool IsFetchable(EntityUid uid)
    {
        if (!HasComp<ItemComponent>(uid) || HasComp<MobStateComponent>(uid))
            return false;

        var xform = Transform(uid);
        return !xform.Anchored && !_containers.IsEntityInContainer(uid);
    }

    /// <summary>Forgets the creature it was sent at and any fetch. It still fights by itself.</summary>
    private void Stop(EntityUid companion, CFCompanionComponent comp)
    {
        EndFetch(companion, comp);
        comp.Following = false;
        comp.Recalled = false;
        comp.Target = EntityUid.Invalid;
        Dirty(companion, comp);
    }

    private bool IsOrder(EntityUid summoner, EntityUid pointed)
    {
        if (pointed == summoner || !IsLiving(pointed))
            return false;

        return _factions.CanHarm(summoner, pointed);
    }

    private bool IsLiving(EntityUid uid)
    {
        return TryComp(uid, out MobStateComponent? state) && state.CurrentState != MobState.Dead;
    }

    private bool HasMind(EntityUid uid)
    {
        return TryComp(uid, out MindContainerComponent? mind) && mind.HasMind;
    }

    private EntityUid? FindSummoner(EntityUid companion)
    {
        var origin = Transform(companion).Coordinates;
        EntityUid? best = null;
        var bestDistance = float.MaxValue;

        foreach (var other in _lookup.GetEntitiesInRange<MindContainerComponent>(origin, BindRange))
        {
            if (other.Owner == companion || HasComp<CFCompanionComponent>(other.Owner) || !other.Comp.HasMind)
                continue;

            if (!origin.TryDistance(EntityManager, Transform(other.Owner).Coordinates, out var distance))
                continue;

            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = other.Owner;
        }

        return best;
    }
}
