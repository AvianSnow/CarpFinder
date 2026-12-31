using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Items;
using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Effects;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Profiling;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Carpfinder 2e Strikes via stock SS14 melee and projectile hits.
/// </summary>
public sealed partial class CFStrikeSystem : EntitySystem
{
    [Dependency] private Content.Shared.CF.MonsterGear.CFMonsterGearSystem _gear = default!;
    [Dependency] private CFWarbandSystem _warband = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ProfManager _prof = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private CFObjectBreakSystem _break = default!;
    [Dependency] private Content.Shared.CF.Gathering.CFToolWorkSystem _toolWork = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFCombatBridgeSystem _bridge = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFFlankingSystem _flanking = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private Content.Shared.CF.Cover.CFCoverSystem _cover = default!;
    [Dependency] private Content.Shared.CF.Lighting.CFLightSystem _light = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFStanceSystem _stances = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFTemporaryHpSystem _tempHp = default!;
    [Dependency] private CFAuraSystem _auras = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private CFTomeSystem _tomes = default!;
    [Dependency] private CFInventorSystem _inventor = default!;
    [Dependency] private Content.Shared.CF.Classes.CFPsiSystem _psi = default!;
    [Dependency] private CFIkonSystem _ikons = default!;
    [Dependency] private CFRuneSystem _runes = default!;
    [Dependency] private Content.Shared.CF.Classes.CFEidolonSystem _eidolons = default!;
    [Dependency] private CFTauntSystem _taunts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    /// <summary>One Strike can set off another while a list of the first is still being read.</summary>
    private readonly CFBufferPool<Entity<MobStateComponent>> _creatures = new();
    private readonly CFBufferPool<Entity<CFCombatOptionsComponent>> _optioned = new();
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ThrownItemSystem _thrownItems = default!;
    [Dependency] private CFEmblazonSystem _emblazon = default!;
    [Dependency] private CFFightSystem _fights = default!;
    [Dependency] private CFCriticalSpecializationSystem _criticalSpecialization = default!;

    /// <summary>Unconscious / dying creatures are off-guard (−4 AC status, simplified).</summary>
    private const int DownedAcPenalty = 4;

    /// <summary>How long a hampering weapon's hit slows the target: until the attacker's next turn.</summary>
    private const float HamperedSeconds = 6f;

    private static readonly ProtoId<CFDamageTypePrototype> Bleed = "Bleed";

    /// <summary>Only has to outlast the Strike that gives the attacker away.</summary>
    private const float UnseenOffGuardSeconds = 1f;

    /// <summary>
    /// How much longer a thrown weapon stays in the air than stock's timing. Stock ignores air friction,
    /// so without this a long throw comes down short of a target right under the cursor.
    /// </summary>
    private const float ThrownFlightStretch = 1.2f;

    /// <summary>Stops a reaction Strike from starting another reaction Strike.</summary>
    private int _strikeDepth;

    [SubscribeLocalEvent]
    private void OnCfWeaponHit(Entity<CFMeleeWeaponComponent> weapon, ref MeleeHitEvent args)
    {
        if (!TryGetMeleeAttacker(args, out var combat, out var abilities))
            return;

        if (!_weapons.TryStats(weapon, out var stats))
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        if (args.HitEntities.Count == 0)
        {
            _actions.CountAttack(args.User);
            return;
        }

        if (TryFeatSwing(args, stats, weapon.Owner))
            return;

        BeginMeleeStrikes(args.User, args.HitEntities, combat, abilities, stats, weapon.Owner, melee: true);
    }

    [SubscribeLocalEvent]
    private void OnUnarmedMeleeHit(Entity<MeleeWeaponComponent> weapon, ref MeleeHitEvent args)
    {
        if (HasComp<CFMeleeWeaponComponent>(weapon))
            return;

        if (!IsUnarmedWeapon(args.User, weapon.Owner))
            return;

        if (!TryGetMeleeAttacker(args, out var combat, out var abilities))
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        if (TryComp(args.User, out CFFormationComponent? formation))
        {
            EntityManager.System<CFFormationSystem>().Attack((args.User, formation), paid: true);
            return;
        }

        if (args.HitEntities.Count == 0)
        {
            _actions.CountAttack(args.User);
            return;
        }

        if (HasComp<CFBeastTechniqueComponent>(args.User))
        {
            var swing = new CFBeastSwingEvent(args.HitEntities);
            RaiseLocalEvent(args.User, ref swing);
            if (swing.Handled)
                return;
        }

        var fist = UnarmedStats(args.User);
        if (TryComp(args.User, out CFHydraComponent? hydra)
            && EntityManager.System<CFHydraSystem>().TryAssault(args.User, hydra, args.HitEntities, fist))
            return;

        if (TryFeatSwing(args, fist, weapon.Owner))
            return;

        BeginMeleeStrikes(args.User, args.HitEntities, combat, abilities, fist, weapon.Owner, melee: true);
    }

    /// <summary>
    /// Projectile fired from a <see cref="CFRangedWeaponComponent"/> — replace SS14 damage with a PF2e Strike.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnBeforeProjectileHit(Entity<ProjectileComponent> projectile, ref BeforeProjectileHitEvent args)
    {
        var shooter = args.Shooter ?? projectile.Comp.Shooter;
        if (shooter != null && !_factions.CanHarm(shooter.Value, args.Target))
        {
            args.Damage = new DamageSpecifier();
            return;
        }

        if (projectile.Comp.Weapon is not { } weaponUid
            || !HasComp<CFRangedWeaponComponent>(weaponUid)
            || !_weapons.TryStats(weaponUid, out var stats))
            return;

        if (shooter == null
            || !TryComp(shooter.Value, out CFCombatantComponent? combat)
            || !TryComp(shooter.Value, out CFAbilityScoreComponent? abilities))
            return;

        // Cancel stock projectile damage (CF Strike applies its own mirrored SS14 damage).
        args.Damage = new DamageSpecifier();

        if (!_net.IsServer)
            return;

        var distanceFeet = GetDistanceFeet(shooter.Value, args.Target);
        var map = _actions.MapPenalty(shooter.Value, stats.Agile);
        _actions.CountImpact(shooter.Value);
        ResolveStrike(
            shooter.Value,
            args.Target,
            combat,
            abilities,
            stats,
            distanceFeet,
            weaponUid,
            melee: false,
            map);
        if (_strikeDepth == 0)
            ReactiveStrike(shooter.Value);
    }

    [SubscribeLocalEvent]
    private void OnThrown(Entity<CFWeaponComponent> weapon, ref ThrownEvent args)
    {
        weapon.Comp.FlightLaunchFeet = weapon.Comp.PendingLaunchFeet;
        if (_weapons.ThrownIncrement(weapon) <= 0
            || !TryComp(weapon, out ThrownItemComponent? thrown)
            || thrown.ThrownTime is not { } start
            || thrown.LandTime is not { } land)
            return;

        if (thrown.Thrower is { } thrower)
            _actions.EndAttackCover(thrower);

        thrown.LandTime = start + (land - start) * ThrownFlightStretch;
        Dirty(weapon, thrown);
    }

    /// <summary>
    /// A weapon with the thrown trait that hits a creature makes a ranged Strike with its thrown range increment.
    /// Thrown Strikes add Strength to damage. The action was paid when it left the hand.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnThrownHit(Entity<CFWeaponComponent> weapon, ref ThrowDoHitEvent args)
    {
        if (!_net.IsServer || args.Component.Thrower is not { } thrower || thrower == args.Target
            || CompOrNull<ThrownItemComponent>(weapon) != args.Component)
            return;

        if (!TryComp(thrower, out CFCombatantComponent? combat) || !TryComp(thrower, out CFAbilityScoreComponent? abilities))
            return;

        if (!_weapons.TryStats(weapon, out var stats, thrown: true) || stats.RangeIncrementFeet <= 0)
            return;

        // Far Lobber: a bomb's range increment is 30 feet.
        if (weapon.Comp.Group == CFWeaponGroup.Bomb && CompOrNull<CFCombatOptionsComponent>(thrower)?.FarLobber == true)
            stats = stats with { RangeIncrementFeet = Math.Max(stats.RangeIncrementFeet, 30) };

        if (weapon.Comp.FlightLaunchFeet > 0)
            stats = stats with { RangeIncrementFeet = stats.RangeIncrementFeet + weapon.Comp.FlightLaunchFeet };

        // Only a living enemy stops it. It flies on past an ally or a body.
        if (!TryComp(args.Target, out MobStateComponent? mob)
            || _mobState.IsDead(args.Target, mob)
            || !_factions.CanHarm(thrower, args.Target))
            return;

        var flight = CompOrNull<CFReboundingFlightComponent>(weapon);
        var impact = _transform.GetMapCoordinates(args.Target);
        if (flight != null)
        {
            // Several fixtures can touch in one tick. Only the chosen enemy can finish a rebound.
            if (flight.Thrower != thrower || flight.Resolving || !_mobState.IsAlive(args.Target, mob)
                || flight.Second is { } second && (args.Target != second || !LegalRebound(thrower, second, flight.FirstImpact)))
                return;
            flight.Resolving = true;
        }

        var map = flight?.MapPenalty ?? _actions.MapPenalty(thrower, stats.Agile);
        _actions.CountImpact(thrower);
        var hit = ResolveStrike(thrower, args.Target, combat, abilities, stats, GetDistanceFeet(thrower, args.Target), weapon, melee: false, map);
        if (_strikeDepth == 0)
            ReactiveStrike(thrower);

        if (TerminatingOrDeleted(weapon) || CompOrNull<ThrownItemComponent>(weapon) != args.Component)
            return;
        if (hit && flight != null && TryRebound(weapon, args.Component, flight, args.Target, impact))
            return;

        // Finish the flight once. A miss skids on past the target.
        if (TryComp(weapon, out PhysicsComponent? body))
            _thrownItems.LandComponent(weapon, args.Component, body, playSound: !hit);

        _thrownItems.StopThrow(weapon, args.Component);

        // Stock embeds on any touch, so spears turn that off and stick here, only in what the Strike hit.
        if (hit && !TerminatingOrDeleted(args.Target))
        {
            var stick = new ProjectileHitEvent(new DamageSpecifier(), args.Target, thrower);
            RaiseLocalEvent(weapon, ref stick);
        }
    }

    private bool TryGetMeleeAttacker(
        MeleeHitEvent args,
        out CFCombatantComponent combat,
        out CFAbilityScoreComponent abilities)
    {
        combat = default!;
        abilities = default!;

        if (!args.IsHit)
            return false;

        return TryComp(args.User, out combat!) && TryComp(args.User, out abilities!);
    }

    private bool IsUnarmedWeapon(EntityUid user, EntityUid weapon)
    {
        if (weapon == user)
            return true;

        if (_inventory.TryGetSlotEntity(user, "gloves", out var gloves) && gloves == weapon)
            return true;

        if (_hands.IsHolding(user, weapon))
            return false;

        return false;
    }

    private void BeginMeleeStrikes(
        EntityUid user,
        IReadOnlySet<EntityUid> targets,
        CFCombatantComponent combat,
        CFAbilityScoreComponent abilities,
        CFStrikeWeaponStats stats,
        EntityUid weaponUid,
        bool melee)
    {
        // One swing is one attack, even when the arc touches more than one creature.
        var map = _actions.MapPenalty(user, stats.Agile);
        var counted = false;
        var exacting = targets.Count == 1;
        var struck = new HashSet<EntityUid>();
        var mirrors = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>();
        foreach (var target in targets)
        {
            // An axe on a tree or a pick on rock is work, not an attack: no roll, and no multiple attack penalty.
            if (melee && _toolWork.TryWork(user, weaponUid, target))
                continue;

            // Party members never reach AC, the d20, or damage.
            if (!_factions.CanHarm(user, target))
                continue;

            // A swing through a creature and its mirror image is one Strike on it.
            if (!struck.Add(mirrors.Real(target)))
                continue;

            if (!counted)
            {
                _actions.CountAttack(user);
                counted = true;
            }

            ResolveStrike(user, target, combat, abilities, stats, distanceFeet: 0f, weaponUid, melee, map, riders: true, exacting: exacting);
        }
    }

    /// <summary>
    /// One Strike from an activity or a reaction. The radial action already paid its action cost.
    /// </summary>
    public bool PerformStrike(
        EntityUid user,
        EntityUid target,
        CFStrikeWeaponStats weapon,
        EntityUid weaponUid,
        bool melee,
        int attackPenalty = 0,
        int extraDice = 0,
        bool finisher = false,
        int bonusDamage = 0,
        bool countMap = true,
        int? fixedMap = null,
        bool skipPrecision = false,
        Action<CFDegree, int>? resolved = null,
        bool ignoreConcealed = false,
        Action<EntityUid>? onSneakHit = null)
    {
        if (_strikeDepth > 2 || CompOrNull<CFBattleFormComponent>(user)?.NoStrikes == true)
            return false;

        if (!TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return false;

        var map = fixedMap ?? _actions.MapPenalty(user, weapon.Agile);
        if (countMap)
            _actions.CountAttack(user);

        // A Forbidden Thought against Striking goes off now. The Strike still happens.
        _psi.CheckLock(user, Content.Shared.CF.Classes.CFForbiddenAction.Strike);

        _strikeDepth++;
        try
        {
            return ResolveStrike(
                user,
                target,
                combat,
                abilities,
                weapon,
                distanceFeet: melee ? 0f : GetDistanceFeet(user, target),
                weaponUid,
                melee,
                map,
                attackPenalty,
                extraDice,
                finisher,
                bonusDamage,
                skipPrecision: skipPrecision,
                resolved: resolved,
                ignoreConcealed: ignoreConcealed,
                onSneakHit: onSneakHit);
        }
        finally
        {
            _strikeDepth--;
        }
    }

    /// <summary>
    /// The whole modifier of an attack roll with this ranged weapon against something that is not a creature, such as a
    /// lock, with the multiple attack penalty in it. The attack is counted.
    /// </summary>
    public int RangedAttackModifier(EntityUid user, EntityUid target, CFStrikeWeaponStats weapon)
    {
        if (!TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return 0;

        var map = _actions.MapPenalty(user, weapon.Agile);
        _actions.CountAttack(user);
        return map + StandingAttackBonus(user, target, combat, abilities, weapon, GetDistanceFeet(user, target), false);
    }

    /// <summary>A ranged unarmed attack that applies an effect in place of damage.</summary>
    public bool RangedUnarmedHit(EntityUid user, EntityUid target, int feet)
    {
        if (!TryComp(target, out CFCombatantComponent? defender))
            return false;

        var weapon = UnarmedStats(user) with { Ranged = true, RangeIncrementFeet = feet };
        var modifier = RangedAttackModifier(user, target, weapon);
        var ac = ArmorClassAgainst(user, target, defender, melee: false, unseen: false, isObject: false, alreadyDown: false);
        modifier += _conditions.NoteAttackRoll(user, target, false);
        var roll = _random.Next(1, 21);
        var degree = AdjustDefense(target, user, true, roll, modifier, ref ac, CFDegrees.DegreeOfSuccess(roll, modifier, ac));
        _rolls.Attack(user, target, null, roll, modifier, ac, degree);
        return degree.IsSuccess();
    }

    /// <summary>
    /// A creature with Reactive Strike answers a manipulate action or a ranged Strike made in its reach.
    /// </summary>
    public void ReactiveStrike(EntityUid actor)
    {
        if (!_net.IsServer || _strikeDepth > 0 || _conditions.IsScreened(actor))
            return;

        var origin = _transform.GetMapCoordinates(actor);
        // Include a Huge creature with ten-foot natural reach. InReach still checks each candidate.
        using var near = _optioned.Rent();
        _space.GetEntitiesInRadius(origin, 6f, near.List);
        foreach (var (uid, opt) in near.List)
        {
            if (uid == actor || !opt.ReactiveStrike)
                continue;

            if (!_factions.CanHarm(uid, actor))
                continue;

            if (!EntityManager.System<CFSizeSystem>().InReach(uid, actor))
                continue;

            if (!_conditions.TrySpendReaction(uid, CFReactions.Strike))
                continue;

            ReactionStrike(uid, actor);
            return;
        }
    }

    /// <summary>A melee Strike made as a reaction. It neither takes nor adds to the multiple attack penalty.</summary>
    public bool ReactionStrike(EntityUid user, EntityUid target, int attackPenalty = 0, bool adeptInterruption = false)
    {
        if (!TryMeleeWeapon(user, out var stats, out var weapon))
            return false;

        if (!adeptInterruption)
            return PerformStrike(user, target, stats, weapon, melee: true, attackPenalty: attackPenalty, countMap: false, fixedMap: 0);

        return PerformStrike(user, target, stats, weapon, melee: true, attackPenalty: attackPenalty,
            countMap: false, fixedMap: 0, resolved: (degree, _) =>
            {
                if (degree == CFDegree.Failure)
                    _effects.DealDamage(user, target, 1, stats.DamageType, critical: false);
            });
    }

    /// <summary>
    /// Fists (1d4 bludgeoning: agile, finesse, nonlethal, unarmed), or the creature's natural attack
    /// from <see cref="CFCombatOptionsComponent"/>, which is lethal and has only the traits it lists.
    /// </summary>
    public CFStrikeWeaponStats UnarmedStats(EntityUid user, EntityUid? target = null)
    {
        var proficiency = CFWeaponCategory.Unarmed.Proficiency();

        // A monster with a list of attacks Strikes with the one it has chosen.
        if (EntityManager.System<CFMonsterAttackSystem>().TryStats(user, proficiency, out var monster))
            return monster;

        TryComp(user, out CFCombatOptionsComponent? opt);
        if (_stances.Current(user)?.Attack is { } stance)
        {
            var traits = CFWeaponTraits.From(_prototypes, stance.Traits) with { Unarmed = true };
            if (stance.TripWhileFlanking && target is { } foe && _flanking.IsOffGuardTo(foe, user))
                traits = traits with { Trip = true };

            if (_water.Submerged(user) && CompOrNull<CFActiveStanceComponent>(user)?.InFloodStance == true)
                traits = traits with { Forceful = true };

            // Powerful Fist makes every unarmed attack lethal here, stances included.
            if (opt is { PowerfulFist: true })
                traits = traits with { Nonlethal = false };

            return new CFStrikeWeaponStats(stance.Dice, stance.Die, stance.DamageType, proficiency, traits);
        }

        if (opt is { Raging: true, RageAttackDie: > 0 })
        {
            var traits = CFWeaponTraits.Fist with { Agile = false, Finesse = false, Nonlethal = false };
            return new CFStrikeWeaponStats(1, opt.RageAttackDie, opt.RageAttackType, proficiency, traits);
        }

        if (opt is { NaturalDie: > 0 })
        {
            var die = opt.PowerfulFist ? Math.Max(opt.NaturalDie, 6) : opt.NaturalDie;
            var dice = Math.Max(1, opt.NaturalDice);
            var type = string.IsNullOrEmpty(opt.NaturalType) ? CFMelee.UnarmedDamageType : opt.NaturalType;
            var traits = new CFWeaponTraits
            {
                Agile = opt.NaturalAgile,
                Finesse = opt.NaturalFinesse,
                Trip = opt.NaturalTrip,
                Disarm = opt.NaturalDisarm,
                Unarmed = true,
                Deadly = opt.NaturalDeadly,
                Versatile = opt.NaturalVersatile.Length > 0 ? new[] { opt.NaturalVersatile } : Array.Empty<string>(),
            };
            return new CFStrikeWeaponStats(dice, die, type, proficiency, traits);
        }

        // Powerful fist: d6 fists that are not nonlethal.
        if (opt is { PowerfulFist: true })
        {
            var traits = CFWeaponTraits.Fist with { Nonlethal = false };
            return new CFStrikeWeaponStats(CFMelee.UnarmedDamageDice, 6, CFMelee.UnarmedDamageType, proficiency, traits);
        }

        return new CFStrikeWeaponStats(
            CFMelee.UnarmedDamageDice,
            CFMelee.UnarmedDamageDie,
            CFMelee.UnarmedDamageType,
            proficiency,
            CFWeaponTraits.Fist);
    }

    /// <summary>
    /// The attack bonus before Multiple Attack Penalty and anything spent by rolling, such as Aid.
    /// </summary>
    private int StandingAttackBonus(
        EntityUid user,
        EntityUid target,
        CFCombatantComponent combat,
        CFAbilityScoreComponent abilities,
        CFStrikeWeaponStats weapon,
        float distanceFeet,
        bool ignoreVolley)
    {
        if (weapon.Ranged)
            weapon = weapon with { RangeIncrementFeet = _water.RangeIncrement(user, target, weapon.RangeIncrementFeet) };

        var bonus = CFMelee.AttackBonus(abilities, combat, weapon, _weapons.Rank(combat, weapon), distanceFeet, ignoreVolley);

        // A battle form's attacks use its own modifier, unless the creature's is higher.
        if (weapon.Item == null && TryComp(user, out CFBattleFormComponent? form))
        {
            // Untamed Form's bonus to the creature's own modifier is a status bonus, so another one takes its place.
            var own = bonus + Math.Max(0, form.OwnAttackBonus - Math.Max(0, _bonuses.TotalOfType(user, CFBonusStat.AttackRoll, CFBonusType.Status)));
            bonus = Math.Max(own, form.AttackModifier);
        }
        bonus -= _conditions.Frightened(user);
        if (!weapon.Ranged)
            bonus -= _conditions.Value(user, CFConditionKind.Enfeebled);

        var type = weapon.Traits.Versatile.Count == 0 ? weapon.DamageType : ChooseDamageType(target, weapon);
        var waterPenalty = _water.AttackPenalty(user, target, type, weapon.Ranged, weapon.Traits.Unarmed);
        bonus += _conditions.CircumstanceAttackPenalty(user, target, weapon.Ranged, waterPenalty, weapon.Item);
        // Guiding Shot: the first ally to follow the shot has the way shown.
        bonus += _conditions.TakeGuidance(target, user);
        if (weapon.Ranged)
            bonus += _bonuses.Total(user, CFBonusStat.RangedAttackRoll) - _conditions.Clumsy(user);

        // Item bonuses do not stack: weapon potency or a spell's item bonus, whichever is higher.
        var otherItem = _bonuses.TotalOfType(user, CFBonusStat.AttackRoll, CFBonusType.Item);
        var potency = weapon.Traits.Unarmed ? Math.Max(weapon.Potency, _bonuses.Total(user, CFBonusStat.UnarmedPotency)) : weapon.Potency;
        return bonus + _bonuses.Total(user, CFBonusStat.AttackRoll) - otherItem + Math.Max(otherItem, potency)
               + _bonuses.AgainstSource(user, CFBonusStat.AttackRoll, target);
    }

    /// <summary>The AC this attacker has to beat right now.</summary>
    private int ArmorClassAgainst(
        EntityUid user,
        EntityUid target,
        CFCombatantComponent defender,
        bool melee,
        bool unseen,
        bool isObject,
        bool alreadyDown,
        bool ignoreLesserCover = false,
        bool consumeWard = true)
    {
        if (_conditions.Petrified(target))
            return CFConditionSystem.StoneAc + _cover.AcBonus(target, user, !melee, ignoreLesserCover);

        // Downed creatures already take a larger AC penalty. Off-guard does not stack with itself.
        var acPenalty = 0;
        if (alreadyDown)
            acPenalty = DownedAcPenalty;
        else if (!isObject && _conditions.IsProne(target))
            acPenalty = EntityManager.System<CFWoodlandMonsterSystem>().Flipped(target)
                ? 4 : CFFlanking.OffGuardAcPenalty;
        else if (!isObject && IsOffGuardForStrike(user, target, melee, unseen))
            acPenalty = CFFlanking.OffGuardAcPenalty;

        // Cover: a wall's corner, or another creature in the way.
        var cover = alreadyDown ? 0 : _cover.AcBonus(target, user, !melee, ignoreLesserCover);

        var outwit = OutwitBonus(user, target);
        var ward = _bonuses.TakeArmorWard(target, user, cover + outwit, consumeWard);
        return defender.ArmorClass - acPenalty + cover + _conditions.ArmorClassModifier(target) + outwit + ward
               + _bonuses.AgainstSource(target, CFBonusStat.ArmorClass, user);
    }

    /// <summary>Whether this target is off-guard to this attacker, for a Strike made this way.</summary>
    private bool IsOffGuardForStrike(EntityUid user, EntityUid target, bool melee, bool unseen)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.DreadStriker == true && _conditions.Frightened(target) > 0)
            return true;

        if (_conditions.IsOffGuardTo(target, user, melee))
            return true;

        // A creature is off-guard to an attacker hidden from it, unless it has Deny Advantage against one of its level or lower.
        if (unseen && !DeniesFlanking(user, target))
            return true;

        // Flanking only helps an attack made from up close, or by someone the target cannot see.
        return (melee || unseen) && _flanking.IsOffGuardTo(target, user) && !DeniesFlanking(user, target);
    }

    /// <summary>Deny Advantage: flankers and hidden attackers of the target's level or lower get nothing from it.</summary>
    private bool DeniesFlanking(EntityUid user, EntityUid target)
    {
        return CompOrNull<CFCombatOptionsComponent>(target)?.DenyAdvantage == true
               && TryComp(user, out CFCombatantComponent? attacker)
               && TryComp(target, out CFCombatantComponent? defender)
               && attacker.Level <= defender.Level;
    }

    /// <summary>The Outwit edge: +1 circumstance AC against the ranger's prey, if nothing already gives as much.</summary>
    private int OutwitBonus(EntityUid user, EntityUid target)
    {
        if (!TryComp(target, out CFCombatOptionsComponent? style) || !style.PreyOutwit || style.Prey != user)
            return 0;

        return Math.Max(0, 1 - Math.Max(_shields.RaisedBonus(target), _bonuses.TotalOfType(target, CFBonusStat.ArmorClass, CFBonusType.Circumstance)));
    }

    /// <summary>
    /// What a melee Strike at this target would roll with right now. Nothing is rolled, spent or changed, so code with
    /// no player can weigh a Strike up before making it.
    /// </summary>
    public bool TryPreviewMelee(EntityUid user, EntityUid target, out CFStrikePreview preview)
    {
        preview = default;
        if (!TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out CFAbilityScoreComponent? abilities)
            || !TryComp(target, out CFCombatantComponent? defender)
            || !TryMeleeWeapon(user, out var weapon, out _))
            return false;

        preview = new CFStrikePreview(
            StandingAttackBonus(user, target, combat, abilities, weapon, 0f, false),
            _actions.MapPenalty(user, weapon.Agile),
            ArmorClassAgainst(user, target, defender, melee: true, unseen: false, isObject: _bridge.IsObjectTarget(target), alreadyDown: false, consumeWard: false),
            weapon.DamageDice * (weapon.DamageDie + 1) / 2f
            + CFMelee.DamageBonus(abilities, weapon, combat, CompOrNull<CFCombatOptionsComponent>(user)?.FinesseDexterity == true));
        return true;
    }

    /// <summary>
    /// The same numbers for a shot with the ranged weapon in hand, from where the two stand. False with no ranged
    /// weapon in the active hand.
    /// </summary>
    public bool TryPreviewRanged(EntityUid user, EntityUid target, out CFStrikePreview preview)
    {
        preview = default;
        if (!TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out CFAbilityScoreComponent? abilities)
            || !TryComp(target, out CFCombatantComponent? defender)
            || !_hands.TryGetActiveItem(user, out var held)
            || held is not { } gun
            || !HasComp<CFRangedWeaponComponent>(gun)
            || !_weapons.TryStats(gun, out var weapon))
            return false;

        var feet = (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(user)).Length() * CFMelee.FeetPerTile;
        preview = new CFStrikePreview(
            StandingAttackBonus(user, target, combat, abilities, weapon, feet, false),
            _actions.MapPenalty(user, weapon.Agile),
            ArmorClassAgainst(user, target, defender, melee: false, unseen: false, isObject: _bridge.IsObjectTarget(target), alreadyDown: false, consumeWard: false),
            weapon.DamageDice * (weapon.DamageDie + 1) / 2f + CFMelee.DamageBonus(abilities, weapon, combat));
        return true;
    }

    public bool TryMeleeWeapon(EntityUid user, out CFStrikeWeaponStats stats, out EntityUid weaponUid)
    {
        if (_hands.TryGetActiveItem(user, out var held)
            && held != null
            && HasComp<CFMeleeWeaponComponent>(held.Value)
            && _weapons.TryStats(held.Value, out stats))
        {
            weaponUid = held.Value;
            return true;
        }

        if (HasComp<CFMeleeWeaponComponent>(user) && _weapons.TryStats(user, out stats))
        {
            weaponUid = user;
            return true;
        }

        stats = UnarmedStats(user);
        weaponUid = user;
        return true;
    }

    /// <summary>
    /// Multiple Attack Penalty on the next Strike with what is in hand. A held bow counts here,
    /// where <see cref="TryMeleeWeapon"/> passes over it for fists.
    /// </summary>
    public int NextStrikeMapPenalty(EntityUid user)
    {
        if (_hands.TryGetActiveItem(user, out var held) && _weapons.TryStats(held.Value, out var stats))
            return _actions.MapPenalty(user, stats.Agile);

        TryMeleeWeapon(user, out stats, out _);
        return _actions.MapPenalty(user, stats.Agile);
    }

    /// <summary>
    /// Versatile: the type the target is weakest to, or the weapon's own type when nothing is better.
    /// </summary>
    private string ChooseDamageType(EntityUid target, CFStrikeWeaponStats weapon)
    {
        var best = weapon.DamageType;
        var bestDamage = _bonuses.ModifyDamage(target, best, 10);
        foreach (var type in weapon.Traits.Versatile)
        {
            var damage = _bonuses.ModifyDamage(target, type, 10);
            if (damage <= bestDamage)
                continue;

            best = type;
            bestDamage = damage;
        }

        return best;
    }

    /// <summary>Attacks this creature had already made this turn, from its multiple attack penalty.</summary>
    private static int AttacksBefore(int mapPenalty)
    {
        return mapPenalty switch
        {
            0 => 0,
            >= -5 => 1,
            _ => 2,
        };
    }

    /// <summary>The weapon is the favored weapon of the attacker's deity, and a simple weapon whatever it counts as for them.</summary>
    private bool IsFavoredSimple(CFCombatantComponent attacker, EntityUid weapon)
    {
        return attacker.FavoredWeapons.Count > 0
               && TryComp(weapon, out CFWeaponComponent? data)
               && data.Category == CFWeaponCategory.Simple
               && MetaData(weapon).EntityPrototype is { } proto
               && attacker.FavoredWeapons.Contains(proto.ID);
    }

    private bool ResolveStrike(
        EntityUid user,
        EntityUid target,
        CFCombatantComponent attackerCombat,
        CFAbilityScoreComponent attackerAbilities,
        CFStrikeWeaponStats weapon,
        float distanceFeet,
        EntityUid weaponUid,
        bool melee,
        int mapPenalty = 0,
        int attackPenalty = 0,
        int extraDice = 0,
        bool finisher = false,
        int bonusDamage = 0,
        bool riders = false,
        bool exacting = false,
        bool skipPrecision = false,
        Action<CFDegree, int>? resolved = null,
        bool ignoreConcealed = false,
        Action<EntityUid>? onSneakHit = null)
    {
        using var zone = _prof.Group("CF.Strike");
        target = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(target);
        if (weaponUid != user && CompOrNull<CFWerewolfComponent>(user)?.Shape == CFWerewolfShape.Wolf)
            return false;

        // A confused creature's melee Strike lands on whoever is in reach, friend or foe.
        if (melee && _net.IsServer && _conditions.IsConfused(user))
            target = ConfusedTarget(user, target, weapon.Traits.Reach);

        if (weapon.NeedsGrabbed && (!TryComp(target, out CFConditionComponent? held)
            || !held.Grabbed || held.Grabber != user))
            return false;

        if (!_factions.CanHarm(user, target))
            return false;

        if (weaponUid != user && _stances.Current(user) is { OnlyStanceStrikes: true })
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("cf-stance-only-strikes"), user, user);

            return false;
        }

        _fights.NoteAttack(user, target);

        if (_conditions.CannotActHostile(user) || _conditions.IsCharmedAgainst(user, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-cond-cannot-harm"), user, user);
            return false;
        }

        if (!_bridge.TryEnsureCombatTarget(target, out var defender, out var hardness, out var isObject))
        {
            _popup.PopupEntity(Loc.GetString("cf-combat-strike-no-combatant"), user, user);
            return false;
        }

        // Objects at 0 HP are already destroyed; creatures at 0 HP are dying / unconscious and can be finished.
        var alreadyDown = !isObject && _dying.IsDown(defender);
        if (isObject && defender.CurrentHp <= 0)
            return false;

        if (!isObject && TryComp(target, out MobStateComponent? mobState) && _mobState.IsDead(target, mobState))
            return false;

        _conditions.NoteAttack(user);

        // A creature that cannot see its attacker is off-guard to this attack. Then everyone sees the attacker.
        var unseen = !isObject && (_stealth.IsUnseenBy(user, target) || _light.Obscured(user, target) == Content.Shared.CF.Lighting.CFObscured.Hidden);
        if (unseen)
            _conditions.SetOffGuardTo(target, user, UnseenOffGuardSeconds);

        _stealth.Reveal(user);

        if (!isObject && TryComp(target, out CFConditionComponent? wardCond) && wardCond.Sanctuary)
        {
            var save = _conditions.RollDefense(user, CFDefenseType.Will, wardCond.SanctuaryDc, out _);
            if (save is CFDegree.Failure or CFDegree.CriticalFailure)
            {
                _popup.PopupEntity(Loc.GetString("cf-cond-sanctuary-held"), user, user);
                return false;
            }

            wardCond.Sanctuary = false;
            Dirty(target, wardCond);
        }

        if (!isObject && !_conditions.PassFlatCheck(user, target, ignoreConcealed))
        {
            RaiseNetworkEvent(
                new CFCombatNumberEvent(GetNetEntity(target), CFDegree.Failure, 0, weapon.DamageType),
                Filter.Pvs(target));
            return false;
        }

        var ignoreVolley = false;
        var pointBlank = 0;
        TryComp(user, out CFCombatOptionsComponent? style);
        if (style is { PreyFlurry: true } && style.Prey == target)
            mapPenalty = CFMelee.PreyFlurryPenalty(mapPenalty);

        if (weapon.Ranged && style is { FarShot: true })
            weapon = weapon with { RangeIncrementFeet = weapon.RangeIncrementFeet * 2 };

        if (weapon.ThrownStrike && style is { StrongArm: true })
            weapon = weapon with { RangeIncrementFeet = weapon.RangeIncrementFeet + 10 };

        // Crossbow Crack Shot: every shot here follows a reload, so the longer increment always counts.
        if (weapon.Ranged && style is { CrossbowCrackShot: true } && CompOrNull<CFWeaponComponent>(weaponUid)?.Group == CFWeaponGroup.Crossbow)
            weapon = weapon with { RangeIncrementFeet = weapon.RangeIncrementFeet + 10 };
        if (weapon.Ranged && _stances.Current(user) is { PointBlank: true })
        {
            var first = _water.RangeIncrement(user, target, weapon.RangeIncrementFeet > 0 ? weapon.RangeIncrementFeet : 30);
            if (distanceFeet <= first)
            {
                ignoreVolley = true;
                pointBlank = 2;
            }
        }

        var support = EntityManager.System<CFCompanionSupportSystem>();
        var aid = _conditions.TakeAid(user);
        var circumstanceFloor = Math.Max(0, aid);
        var supported = isObject ? 0 : support.AttackBonus(user, target);
        var taunted = isObject ? 0 : _taunts.NoteAttack(user, target);

        // What passing bonuses and penalties are in this roll, for the Log. Null when no player is part of it.
        var factors = _rolls.Collect(user, target);
        if (factors != null)
        {
            AddStandingFactors(factors, user, target, weapon);
            _conditions.AddFactor(factors, "cf-factor-support", supported);
            _conditions.AddFactor(factors, "cf-factor-taunted", taunted);
            _conditions.AddFactor(factors, "cf-log-aid", Math.Min(0, aid));
        }

        var attackBonus = mapPenalty + attackPenalty + supported + Math.Min(0, aid) + taunted
                          + StandingAttackBonus(user, target, attackerCombat, attackerAbilities, weapon, distanceFeet, ignoreVolley);

        // Sweep: +1 circumstance when this turn's earlier attack went at a different creature.
        var attacksBefore = AttacksBefore(mapPenalty);
        TryComp(user, out CFActionPoolComponent? pool);
        var swept = weapon.Traits.Sweep && attacksBefore > 0 && pool?.LastStrikeTarget is { } last && last != target;
        if (swept)
            circumstanceFloor = Math.Max(circumstanceFloor, 1);

        if (pool != null)
            pool.LastStrikeTarget = target;

        // Beyond sixth range increment: automatic miss.
        if (weapon.Ranged && attackBonus <= -900)
        {
            RaiseNetworkEvent(
                new CFCombatNumberEvent(GetNetEntity(target), CFDegree.Failure, 0, weapon.DamageType),
                Filter.Pvs(target));
            return false;
        }

        if (factors != null)
            AddArmorFactors(factors, user, target, melee, unseen, isObject, alreadyDown, ignoreConcealed);

        var targetAc = ArmorClassAgainst(user, target, defender, melee, unseen, isObject, alreadyDown, ignoreConcealed);
        var scuttled = !isObject && !alreadyDown && HasComp<CFCrabShellComponent>(target)
                       && EntityManager.System<CFWoodlandMonsterSystem>().TryScuttle(target, user);
        if (scuttled)
        {
            var circumstance = Math.Max(_bonuses.TotalOfType(target, CFBonusStat.ArmorClass, CFBonusType.Circumstance),
                _cover.AcBonus(target, user, !melee, ignoreConcealed));
            var tucked = Math.Max(0, 2 - circumstance);
            targetAc += tucked;
            if (factors != null)
                _conditions.AddFactor(factors, "cf-factor-reaction", tucked, onDc: true);
        }
        if (_tomes.TakeInsight(user, target))
            circumstanceFloor = Math.Max(circumstanceFloor, 1);
        var noted = _conditions.NoteAttackRoll(user, target, melee, circumstanceFloor);
        attackBonus += noted;
        if (factors != null)
            _conditions.AddFactor(factors, aid > 0 && aid >= circumstanceFloor ? "cf-log-aid" : swept ? "cf-factor-sweep" : "cf-factor-support", noted);

        var rolled = weapon with { DamageType = ChooseDamageType(target, weapon) };
        // Die size goes up one step at most, however many things would raise it.
        if (style is { HumbleStrikes: true } && weapon.Proficiency == CFWeaponCategory.Simple.Proficiency()
            || style is { DeadlySimplicity: true } && IsFavoredSimple(attackerCombat, weaponUid)
            || style is { ShieldWarfare: true } && HasComp<CFShieldComponent>(weaponUid))
        {
            rolled = rolled with { DamageDie = Math.Min(12, rolled.DamageDie + 2) };
        }

        extraDice += _runes.NextStrikeDice(user, weapon);
        if (extraDice > 0)
            rolled = rolled with { DamageDice = rolled.DamageDice + extraDice };

        // Runic weapon (a spell) and a striking rune do not stack: the higher number of extra dice applies.
        var spellDice = _bonuses.Total(user, CFBonusStat.WeaponDice);
        if (weapon.Traits.Unarmed)
            spellDice = Math.Max(spellDice, _bonuses.Total(user, CFBonusStat.UnarmedDice));
        if (spellDice > weapon.Striking)
            rolled = rolled with { DamageDice = rolled.DamageDice + spellDice - weapon.Striking, Striking = spellDice };

        var damageMod = CFMelee.DamageBonus(attackerAbilities, rolled, attackerCombat, style?.FinesseDexterity == true) + pointBlank;
        damageMod += CFMelee.ForcefulBonus(rolled, attacksBefore);
        if (!isObject && melee)
            damageMod += support.ChargeDamage(user, target, rolled.DamageDice);
        if (melee)
            damageMod -= _conditions.Value(user, CFConditionKind.Enfeebled);

        // Rage's extra damage. An instinct can make it larger against some targets, or deal it as a type of its own.
        var typedRage = 0;
        if (style is { Raging: true } && (melee || style.RagingThrower && weapon.ThrownStrike))
        {
            var rage = style.RageDamage;
            if (style.RageOversizedDamage > 0 && rolled.Item is { } wielded && HasComp<CFOversizedWeaponComponent>(wielded))
                rage = style.RageOversizedDamage;

            if (style.RageCasterDamage > rage && _conditions.CastRecently(target))
                rage = style.RageCasterDamage;

            if (rolled.Agile)
                rage /= 2;

            if (style.RageDamageType.Length > 0)
                typedRage = rage;
            else
                damageMod += rage;
        }

        var mauler = TryComp(user, out CFMaulerComponent? maul)
            && TryComp(target, out CFConditionComponent? heldTarget) && heldTarget.Grabbed && heldTarget.Grabber == user
            ? maul.Bonus : 0;
        // A Retribution Axe remembers who hurt its wielder.
        var grudge = weaponUid != user && TryComp(weaponUid, out CFRetributionComponent? retribution) ? retribution.BonusAgainst(target, _timing.CurTime) : 0;
        damageMod += _bonuses.Total(user, CFBonusStat.Damage, melee ? CFBonusStat.MeleeDamage : null,
            circumstanceFloor: Math.Max(mauler, grudge));

        // An emblazoned weapon's +1 is a status bonus, so it adds nothing on top of another one.
        if (_emblazon.Bonus(user, weaponUid) > 0
            && _bonuses.TotalOfType(user, CFBonusStat.Damage, CFBonusType.Status) < 1
            && (!melee || _bonuses.TotalOfType(user, CFBonusStat.MeleeDamage, CFBonusType.Status) < 1))
        {
            damageMod += 1;
        }

        if (style != null && style.MarkedTarget == target && _timing.CurTime < style.MarkedUntil)
        {
            damageMod += style.MarkedDamage;
            if (style.MarkedDamageDie > 0)
                damageMod += _random.Next(1, style.MarkedDamageDie + 1);
        }

        damageMod += _inventor.OverdriveDamage(user);

        // A thrall attacks with its Necromancer's spell attack.
        if (TryComp(user, out CFThrallComponent? thrall) && TryComp(thrall.Necromancer, out CFCombatantComponent? masterCombat))
        {
            // Nothing on the thrall itself counts any more, only what is on its target.
            factors?.RemoveAll(factor => !factor.OnDc);
            attackBonus = CFCasting.Spellcasting(_prototypes, masterCombat, CompOrNull<CFAbilityScoreComponent>(thrall.Necromancer)).AttackBonus;
            for (var i = 0; i < thrall.ChargeDice; i++)
            {
                damageMod += _random.Next(1, 7);
            }

            // The Hallowed Dead and The Unholy Dead: 1 more spirit damage, folded into the hit.
            damageMod += CompOrNull<Content.Shared.CF.Classes.CFNecromancerComponent>(thrall.Necromancer)?.SpiritDamage ?? 0;
        }

        if (style is { ImplementEmpowerment: true } && _implements.Empowers(user))
            damageMod += 2 * rolled.DamageDice;

        if (rolled.Traits.Kickback)
        {
            damageMod += 1;
            if (attackerAbilities.GetModifier(CFAbility.Strength) < 2)
                attackBonus -= 2;
        }

        var d20 = _random.Next(1, 21);
        var usedStratagem = false;

        // Whether the stratagem's Strike is one that can use Intelligence, which Strategic Strike's damage also asks for.
        var cleverStratagem = false;
        var alteredRoll = false;

        if (style != null && style.StratagemTarget == target && style.StratagemRoll > 0)
        {
            usedStratagem = true;
            d20 = style.StratagemRoll;
            style.StratagemRoll = 0;
            style.StratagemTarget = null;
            Dirty(user, style);

            cleverStratagem = StratagemFits(style, rolled);
            if (cleverStratagem && attackerCombat.PrintedAttack == null)
            {
                var used = rolled.Ranged
                    ? attackerAbilities.GetModifier(CFAbility.Dexterity)
                    : rolled.Finesse
                        ? Math.Max(attackerAbilities.GetModifier(CFAbility.Strength), attackerAbilities.GetModifier(CFAbility.Dexterity))
                        : attackerAbilities.GetModifier(CFAbility.Strength);
                attackBonus += Math.Max(0, attackerAbilities.GetModifier(CFAbility.Intelligence) - used);
            }
        }
        else
        {
            d20 = _bonuses.RollWithFortune(user, _random, d20, _bonuses.TryConsumeFortune(user), out alteredRoll);
        }

        if (!usedStratagem && !alteredRoll && !HasComp<CFThrallComponent>(target))
            EntityManager.System<CFHeroPointSystem>().TryReroll(user, ref d20, attackBonus, targetAc);

        var degree = CFDegrees.DegreeOfSuccess(d20, attackBonus, targetAc);
        if (!isObject)
        {
            var before = targetAc;
            degree = AdjustDefense(target, user, !melee, d20, attackBonus, ref targetAc, degree);
            if (factors != null)
                _conditions.AddFactor(factors, "cf-factor-reaction", targetAc - before, onDc: true);
        }

        var damage = 0;
        var sneakHit = false;
        // Any check against a thrall succeeds.
        if (degree is CFDegree.Failure or CFDegree.CriticalFailure && !isObject && HasComp<CFThrallComponent>(target))
            degree = CFDegree.Success;

        _rolls.Attack(user, target, weaponUid, d20, attackBonus, targetAc, degree, factors);
        var criticalHit = degree == CFDegree.CriticalSuccess;
        var hit = degree is CFDegree.Success or CFDegree.CriticalSuccess;

        var sparking = style != null && weapon.Item == null && _timing.CurTime < style.SparkFistUntil;
        var immune = weapon.Traits.Nonlethal && !sparking && _conditions.ImmuneToNonlethal(target);
        if (hit && !immune)
        {
            if (alreadyDown)
            {
                // A downed hydra can still lose a head. Damage that stops regeneration does so before dying increases.
                if (HasComp<CFHydraComponent>(target) && CompOrNull<CFHydraAimComponent>(user)?.Target == target)
                {
                    damage = CFMelee.RollStrikeDamage(_random, rolled, damageMod, criticalHit, bonusDamage);
                    _effects.DealDamage(user, target, damage, rolled.DamageType, criticalHit, attackRoll: true);
                }
                else
                {
                    EntityManager.System<CFFastHealingSystem>().Deactivate(target, rolled.DamageType);
                    _dying.ApplyDamageWhileDown(target, defender, criticalHit, user);
                }
            }
            else
            {
                var extra = bonusDamage;
                var firstCrossbowHit = _warband.FirstCrossbowHit(user, weapon);
                if (!skipPrecision && !_conditions.ImmuneToPrecision(target))
                {
                    if (firstCrossbowHit)
                        extra += _random.Next(1, 9);
                    extra += Precision(user, target, style, weapon, melee, unseen, isObject, finisher, cleverStratagem, out sneakHit);
                }

                if (weapon.Traits.Backstabber && !isObject
                    && (_flanking.IsOffGuardTo(target, user) || _conditions.IsOffGuardTo(target, user)))
                    extra += weapon.Potency >= 3 ? 2 : 1;

                if (style is { PackAttackDie: > 0 } && !isObject && _flanking.AlliesThreatening(target, user) >= 2)
                    extra += _random.Next(1, style.PackAttackDie + 1);

                // A creature immune to critical hits takes a hit's damage. The rest of the critical hit still happens.
                var doubled = criticalHit && !_conditions.ImmuneToCriticalHits(target);
                var specialization = _weapons.SpecializationDamage(attackerCombat, style, weapon);
                damage = CFMelee.RollStrikeDamage(_random, rolled, damageMod + specialization.Weapon, doubled, extra);
                var rolledDamage = damage;
                var weakness = isObject ? 0 : _bonuses.ExploitedWeakness(style, target);
                if (HasComp<CFWerewolfComponent>(target))
                    weakness = Math.Max(weakness, EntityManager.System<CFWoodlandMonsterSystem>().SilverWeakness(target, weaponUid));
                var magical = rolled.Potency > 0 || rolled.Striking > 0 || style?.Exploited == target
                    || _bonuses.LightMakesStrikeMagical(target, user, weaponUid)
                    || rolled.Traits.Unarmed && CompOrNull<CFCompanionComponent>(user)?.Advanced == true;
                var ghostTouch = rolled.Item is { } etched && _weapons.GhostTouch(etched);
                damage = rolled.Traits.Concussive
                    ? Math.Max(_bonuses.ModifyDamage(target, "Piercing", damage, magical, weakness, ghostTouch), _bonuses.ModifyDamage(target, "Bludgeoning", damage, magical, weakness, ghostTouch))
                    : _bonuses.ModifyDamage(target, rolled.DamageType, damage, magical, weakness, ghostTouch);
                damage = ApplyShieldBlock(target, user, damage, rolled.DamageType, criticalHit && !isObject);
                if (criticalHit && !isObject)
                    damage = _reactions.AnswerCriticalHit(target, user, damage, rolled.DamageType);

                if (!isObject)
                    damage = _reactions.AnswerDamage(target, user, damage, rolled.DamageType);

                // Razing: an object takes twice the weapon's dice on top, before its Hardness.
                if (isObject && rolled.Traits.Razing)
                    damage += 2 * rolled.DamageDice;

                if (isObject && hardness > 0)
                    damage = Math.Max(0, damage - hardness);

                if (!isObject)
                    damage = _tempHp.Absorb(target, defender, damage);

                if (TryComp(target, out CFFormationComponent? formation))
                    damage = CFFormationSystem.LimitDamage(formation, defender, damage);

                _rolls.Damage(user, target, damage, rolledDamage, rolled.DamageType);
                if (damage > 0)
                {
                    if (!HasComp<CFHydraComponent>(target)
                        || !EntityManager.System<CFHydraSystem>().RouteDamage(user, target, damage, rolled.DamageType))
                    {
                        defender.CurrentHp = Math.Max(0, defender.CurrentHp - damage);
                        Dirty(target, defender);
                        MirrorToSs14(user, target, defender, damage, rolled.DamageType, isObject);
                        RaiseDamaged(target, user, damage, rolled.DamageType, doubled);
                    }
                    ApplyTailToxin(user, target, style, rolled.DamageType, rolled.Traits.Unarmed, isObject, rolled.Item != null);
                    ApplySparkFist(user, target, style, rolled, isObject);
                    ApplyBespell(user, target, style, criticalHit, isObject);
                    if (melee)
                        ApplyInfusion(user, target, style, criticalHit, isObject);

                    if (!isObject)
                    {
                        if (rolled.Traits.Tearing)
                            _bonuses.AddPersistent(target, Bleed, 0, 6, 1, user);

                        // Hampering: the rules take an Interact after the hit for this. Here the hit does it.
                        if (rolled.Traits.Hampering)
                            _bonuses.AddBonus(target, CFBonusStat.Speed, CFBonusType.Circumstance, -10, HamperedSeconds);
                    }

                    if (typedRage > 0 && style != null && !isObject)
                        _effects.DealDamage(user, target, criticalHit ? typedRage * 2 : typedRage, style.RageDamageType, critical: false);
                }

                if (specialization.Spirit > 0 && !isObject && defender.CurrentHp > 0)
                    _effects.DealDamage(user, target, doubled ? specialization.Spirit * 2 : specialization.Spirit, "Spirit", critical: false);

                if (!isObject && defender.CurrentHp <= 0 && !_mobState.IsDead(target))
                {
                    if (_dying.KnockOut(target, defender, criticalHit, user))
                    {
                        _popup.PopupEntity(Loc.GetString("cf-combat-strike-defeated"), target, user);
                        // Spark Fist makes the fist lethal while it lasts.
                        if (weapon.Traits.Nonlethal && !sparking)
                            _dying.KnockOutNonlethal(target, defender);

                        YoureNext(user, target);
                    }
                }
                else if (isObject && defender.CurrentHp <= 0)
                {
                    _popup.PopupEntity(Loc.GetString("cf-combat-strike-defeated"), target, user);
                    if (_conditions.Petrified(target))
                        _conditions.BreakStatue(target, user);
                    else
                        DestroyObject(user, target);
                }
            }
        }
        else if (!immune && finisher && style is { PanacheStyle: true })
        {
            damage = 2;
            if (!isObject && !alreadyDown)
            {
                damage = _tempHp.Absorb(target, defender, damage);
                if (TryComp(target, out CFFormationComponent? formation))
                    damage = CFFormationSystem.LimitDamage(formation, defender, damage);
                _rolls.Damage(user, target, damage, 2, "precision");
                defender.CurrentHp = Math.Max(0, defender.CurrentHp - damage);
                Dirty(target, defender);
                MirrorToSs14(user, target, defender, damage, "precision", isObject);
                RaiseDamaged(target, user, damage);
                if (defender.CurrentHp <= 0 && _dying.KnockOut(target, defender, fromCriticalHit: false, user))
                    YoureNext(user, target);
            }
        }

        if (hit && !immune && !alreadyDown && !isObject)
        {
            _ikons.NoteHit(user, target, rolled, weaponUid, criticalHit, damage);
            _runes.NoteHit(user, target, rolled, weaponUid);
            _eidolons.NoteHit(user, target, rolled, criticalHit, damage);
            support.NoteHit(user, target, damage);
        }

        if (hit && !immune && !alreadyDown)
            ApplyPropertyRunes(user, target, weaponUid, degree);

        if (hit && melee && !isObject && HasComp<CFUnnervingComponent>(target))
            _conditions.Unnerve(user, target);

        if (hit && melee && !isObject && TryComp(target, out Content.Shared.CF.Alchemy.CFRetaliationComponent? aura))
            Retaliate(user, target, aura, rolled.Traits.Unarmed);

        if (criticalHit && !isObject)
        {
            if (!alreadyDown)
                _criticalSpecialization.TryApply(user, target, rolled, melee, d20 + attackBonus);

            var landed = new CFLandedCriticalEvent(target);
            RaiseLocalEvent(user, ref landed);
        }

        if (criticalHit && damage > 0 && !isObject)
        {
            // A stance's own attack may bleed, as a tiger's claws do.
            if (weapon.Item == null && _stances.Current(user)?.Attack is { CriticalBleedDie: > 0 } claws)
                _bonuses.AddPersistent(target, "Bleed", 1, claws.CriticalBleedDie, 0, user);

            if (usedStratagem && style is { ScalpelsPoint: true } && rolled.DamageType is "Piercing" or "Slashing")
                _bonuses.AddPersistent(target, "Bleed", 1, 6, 0, user);
        }

        if (usedStratagem && hit && !isObject && style is { SharedStratagem: true })
            ShareStratagem(user, target);

        if (criticalHit && damage > 0 && !isObject && style != null)
        {
            if (style.BrutalBeating)
                _conditions.ApplyFrightened(target, 1);

            if (style.UnbalancingBlow)
                _conditions.SetOffGuardTo(target, user, 6f);
        }

        if (riders)
            ApplyRiders(user, target, style, degree, mapPenalty, weaponUid, isObject, exacting);

        if (finisher && style is { FinishingFollowThrough: true } && !isObject && !alreadyDown && defender.CurrentHp <= 0)
            _conditions.GainPanache(user);

        if (hit && rolled.Traits.Scatter > 0 && !isObject)
            Scatter(user, target, rolled);

        if (degree == CFDegree.CriticalFailure && !isObject)
            _reactions.AnswerCriticalMiss(target, user, !melee);

        if (!degree.IsSuccess() && melee && !isObject)
            _reactions.AnswerMiss(target, user);

        if (!isObject)
            _auras.NoteAttacked(target, user);

        PlayStrikeImpact(weaponUid, target, degree, rolled.DamageType, melee || weapon.ThrownStrike);

        RaiseNetworkEvent(
            new CFCombatNumberEvent(GetNetEntity(target), degree, damage, rolled.DamageType),
            Filter.Pvs(target));
        // What a creature's Strike carries besides damage: a spider's venom, a rat's plague.
        if (hit && damage > 0 && !isObject && TryComp(user, out CFStrikeRiderComponent? rider) && (melee || !rider.MeleeOnly))
            _effects.Run(rider.OnHit, new CFEffectArgs { User = user, Source = user, Target = target, Position = Transform(target).Coordinates });

        var resolvedEvent = new CFStrikeResolvedEvent(user, target, degree, damage, melee, rolled.DamageType);
        RaiseLocalEvent(weaponUid, ref resolvedEvent);
        if (scuttled && !TerminatingOrDeleted(target))
            EntityManager.System<CFWoodlandMonsterSystem>().FinishScuttle(target, user);
        resolved?.Invoke(degree, damage);
        if (sneakHit && damage > 0)
            onSneakHit?.Invoke(target);
        return hit;
    }

    /// <summary>A random living creature in reach of a confused attacker, the one it meant included.</summary>
    private EntityUid ConfusedTarget(EntityUid user, EntityUid meant, int reachFeet)
    {
        var inReach = new List<EntityUid>();
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(user), reachFeet / CFMelee.FeetPerTile + 4f, near.List);
        foreach (var mob in near.List)
        {
            if (mob.Owner != user
                && _mobState.IsAlive(mob)
                && EntityManager.System<CFSizeSystem>().InReach(user, mob, Math.Max(reachFeet, CFFlanking.DefaultReachFeet)))
            {
                inReach.Add(mob);
            }
        }

        return inReach.Count == 0 ? meant : inReach[_random.Next(inReach.Count)];
    }

    /// <summary>
    /// Raises a shield, or dodges, when that would answer an attack that is about to land.
    /// Each spends the creature's one reaction.
    /// </summary>
    private CFDegree AdjustDefense(
        EntityUid target,
        EntityUid user,
        bool ranged,
        int d20,
        int attackBonus,
        ref int targetAc,
        CFDegree degree)
    {
        // Reactive Shield is one of the target's reactions, so it takes its turn in their order.
        return _reactions.AnswerAttack(target, user, ranged, d20, attackBonus, ref targetAc, degree);
    }

    /// <summary>Whether the target is off-guard to this attacker, by flanking or by a condition.</summary>
    public bool IsOffGuardTo(EntityUid target, EntityUid user)
    {
        return _flanking.IsOffGuardTo(target, user) || _conditions.IsOffGuardTo(target, user);
    }

    private int Precision(
        EntityUid user,
        EntityUid target,
        CFCombatOptionsComponent? style,
        CFStrikeWeaponStats weapon,
        bool melee,
        bool unseen,
        bool isObject,
        bool finisher,
        bool usedStratagem,
        out bool sneakHit)
    {
        sneakHit = false;
        if (style == null || isObject)
            return 0;

        var total = 0;
        if (style.SneakAttack && SneakAttackFits(style, weapon) && (IsOffGuardForStrike(user, target, melee, unseen) || _conditions.IsProne(target)))
        {
            var level = TryComp(user, out CFCombatantComponent? combat) ? combat.Level : 1;
            sneakHit = true;
            var sneak = Math.Max(1, (level + 3) / 4);
            for (var i = 0; i < sneak; i++)
                total += _random.Next(1, 7);
        }

        if (style.PreyPrecision && style.Prey == target && !style.PreyHitThisTurn)
        {
            total += _random.Next(1, 9);
            style.PreyHitThisTurn = true;
            Dirty(user, style);
        }

        // Precise Strike. A finisher has already spent the panache by the time it gets here.
        if ((melee || style.FlyingBlade && weapon.ThrownStrike) && style.PanacheStyle && (weapon.Agile || weapon.Finesse))
            total += finisher ? _random.Next(1, 7) + _random.Next(1, 7) : 2;

        if (style.SlingerPrecision && !melee && CompOrNull<CFWeaponComponent>(weapon.Item) is { } gun)
        {
            if (gun.Group == CFWeaponGroup.Crossbow)
                total += 2;
            else if (gun.Group == CFWeaponGroup.Firearm)
                total += _random.Next(1, 5);
        }

        if (TryComp(target, out CFGlimpsedComponent? glimpsed)
            && _timing.CurTime < glimpsed.Until
            && glimpsed.Caster != user
            && !_factions.CanHarm(glimpsed.Caster, user))
        {
            total += glimpsed.Bonus;
            RemCompDeferred(target, glimpsed);
        }

        if (usedStratagem && style.StrategicStrike)
        {
            var dice = Math.Max(1, ((CompOrNull<CFCombatantComponent>(user)?.Level ?? 1) + 3) / 4);
            for (var i = 0; i < dice; i++)
                total += _random.Next(1, 7);
        }

        return Math.Max(0, total);
    }

    /// <summary>
    /// A Strike with a stored Devise a Stratagem roll can use Intelligence when it is ranged, or agile or finesse in melee
    /// or thrown. Takedown Expert adds a one-handed weapon of the club group.
    /// </summary>
    public bool StratagemFits(CFCombatOptionsComponent style, CFStrikeWeaponStats weapon)
    {
        if (weapon.Agile || weapon.Finesse || weapon.Ranged && !weapon.ThrownStrike)
            return true;

        return style.TakedownExpert
               && CompOrNull<CFWeaponComponent>(weapon.Item) is { Group: CFWeaponGroup.Club } club
               && club.Hands != CFWeaponHands.Two;
    }

    /// <summary>Shared Stratagem: the target is off-guard to the user's nearest ally within 30 feet of it, for 6 seconds.</summary>
    private void ShareStratagem(EntityUid user, EntityUid target)
    {
        var origin = _transform.GetMapCoordinates(target);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var ally in _lookup.GetEntitiesInRange<CFCombatantComponent>(origin, 6f))
        {
            if (ally.Owner == user || ally.Owner == target || _factions.CanHarm(user, ally) || !_factions.CanHarm(ally, target))
                continue;

            var distance = (_transform.GetMapCoordinates(ally).Position - origin.Position).Length();
            if (distance >= best)
                continue;

            best = distance;
            nearest = ally;
        }

        if (nearest is { } friend)
            _conditions.SetOffGuardTo(target, friend, 6f);
    }

    /// <summary>
    /// Sneak Attack needs an agile or finesse attack, or a ranged weapon. A thrown weapon counts only if agile or finesse. A
    /// Ruffian can also use a simple weapon up to d8, or a martial or advanced one up to d6.
    /// </summary>
    public static bool SneakAttackFits(CFCombatOptionsComponent style, CFStrikeWeaponStats weapon)
    {
        if (weapon.Agile || weapon.Finesse || weapon.Ranged && !weapon.ThrownStrike)
            return true;

        if (!style.AnyWeaponSneak || weapon.Traits.Unarmed)
            return false;

        return weapon.DamageDie <= (weapon.Proficiency == CFWeaponCategory.Simple.Proficiency() ? 8 : 6);
    }

    private int ApplyShieldBlock(EntityUid target, EntityUid attacker, int damage, string damageType, bool critical)
    {
        var spellShield = TryComp(target, out CFConditionComponent? cond) && cond.ShieldHardness > 0;
        damage = _conditions.BlockWithSpell(target, damage);
        if (damage <= 0 || spellShield)
            return Math.Max(0, damage);

        if (!_shields.TryGetRaisedShield(target, out var shield) || shield.Comp.Broken)
            return damage;

        // A reaction ranked above Shield Block gets this damage first.
        if (_reactions.OutranksShieldBlock(target, attacker, damageType, critical))
            return damage;

        if (!_conditions.TrySpendReaction(target, CFReactions.Block))
            return damage;

        // Aggressive Block: the blocker's free action pushes an attacker that is close enough to be pushed.
        if (CompOrNull<CFCombatOptionsComponent>(target)?.AggressiveBlock == true
            && EntityManager.System<CFSizeSystem>().CanShoveOnStrike(target, attacker)
            && EntityManager.System<CFSizeSystem>().InReach(target, attacker))
        {
            _conditions.Push(target, attacker, 5, shove: true);
        }

        return _shields.Block(target, shield, damage, attacker);
    }

    /// <summary>
    /// Property runes on the weapon run their effects on the target, with this Strike's degree,
    /// so a damage effect doubles on a critical hit.
    /// </summary>
    private void ApplyPropertyRunes(EntityUid user, EntityUid target, EntityUid weaponUid, CFDegree degree)
    {
        if (!Exists(target) || weaponUid == user)
            return;

        var args = new CFEffectArgs
        {
            User = user,
            Source = weaponUid,
            Target = target,
            Position = Transform(target).Coordinates,
            Degree = degree,
            Defense = CFDefenseType.ArmorClass,
        };

        foreach (var rune in _weapons.PropertyRunes(weaponUid))
        {
            if (!RuneWorks(weaponUid, target, rune, degree))
                continue;

            var runeArgs = rune.EffectTraits.Count > 0 ? args with { Traits = rune.EffectTraits } : args;
            _effects.Run(rune.OnHit, runeArgs);
            if (degree == CFDegree.CriticalSuccess)
                _effects.Run(rune.OnCriticalHit, runeArgs);
        }

        _gear.RunPowers(user, target, weaponUid, degree);
    }

    /// <summary>A potion of retaliation's aura burns whoever touched its drinker.</summary>
    private void Retaliate(EntityUid user, EntityUid target, Content.Shared.CF.Alchemy.CFRetaliationComponent aura, bool unarmed)
    {
        if (!unarmed && (!aura.Weapons || !_effects.Adjacent(user, target)))
            return;

        if (aura.Fill is { } fill && _net.IsServer)
            SpawnAtPosition(fill, Transform(user).Coordinates);

        _effects.DealDamage(target, user, _effects.Roll(aura.Dice, aura.Die, aura.Flat), aura.DamageType, critical: false);
    }

    /// <summary>Whether a rune has anything to do to this creature now. Starts its cooldown if so.</summary>
    private bool RuneWorks(EntityUid weapon, EntityUid target, CFPropertyRunePrototype rune, CFDegree degree)
    {
        if (rune.OnHit.Count == 0 && (degree != CFDegree.CriticalSuccess || rune.OnCriticalHit.Count == 0))
            return false;

        if (rune.Against.Count > 0
            && (!TryComp(target, out Content.Shared.CF.Traits.CFTraitComponent? traits) || !rune.Against.Exists(trait => traits.HasTrait(trait))))
        {
            return false;
        }

        if (rune.EffectTraits.Count > 0 && _conditions.IsImmuneToTraits(target, rune.EffectTraits))
            return false;

        if (rune.CooldownSeconds <= 0f)
            return true;

        var cooldowns = EnsureComp<CFRuneCooldownsComponent>(weapon);
        if (cooldowns.ReadyAt.TryGetValue(rune.ID, out var ready) && _timing.CurTime < ready)
            return false;

        cooldowns.ReadyAt[rune.ID] = _timing.CurTime + TimeSpan.FromSeconds(rune.CooldownSeconds);
        return true;
    }

    /// <summary>Splash from a scatter weapon: 1 per damage die to enemies around the target, and the target itself.</summary>
    private void Scatter(EntityUid user, EntityUid target, CFStrikeWeaponStats weapon)
    {
        var center = _transform.GetMapCoordinates(target);
        foreach (var uid in _effects.CollectArea(
                     user,
                     CFAreaShape.Burst,
                     weapon.Traits.Scatter,
                     center,
                     center,
                     atPoint: true,
                     includeCenter: true,
                     selfAllowed: false,
                     CFTargetFilter.Enemies))
        {
            _effects.DealDamage(user, uid, weapon.DamageDice, weapon.DamageType, critical: false);
        }
    }

    /// <summary>Tail Toxin: the next piercing or slashing hit after the action deals persistent poison equal to the level.</summary>
    /// <summary>Bespell Strikes and the like: the first hit after a spell deals one more die, doubled on a critical hit.</summary>
    private void ApplyBespell(EntityUid user, EntityUid target, CFCombatOptionsComponent? style, bool critical, bool isObject)
    {
        if (style == null || isObject || style.BespellDie <= 0)
            return;

        // Psi Strikes: while the Psyche is Unleashed, every Strike has it, not only the next.
        var unleashed = style.BespellCantrips && HasComp<Content.Shared.CF.Classes.CFUnleashedComponent>(user);
        if (!unleashed && _timing.CurTime >= style.BespellUntil)
            return;

        if (!unleashed)
            style.BespellUntil = TimeSpan.Zero;

        var amount = _random.Next(1, style.BespellDie + 1);
        _effects.DealDamage(user, target, critical ? amount * 2 : amount, style.BespellType, critical: false);
    }

    /// <summary>Divine Infusion: while it lasts, every melee hit deals its extra dice of vitality or void, doubled on a critical hit.</summary>
    private void ApplyInfusion(EntityUid user, EntityUid target, CFCombatOptionsComponent? style, bool critical, bool isObject)
    {
        if (style == null || isObject || style.InfusionDice <= 0 || _timing.CurTime >= style.InfusionUntil)
            return;

        var amount = _effects.Roll(style.InfusionDice, style.InfusionDie, 0);
        _effects.DealDamage(user, target, critical ? amount * 2 : amount, style.InfusionType, critical: false);
    }

    /// <summary>Spark Fist: a fist hit burns the target and the attacker alike, 1 fire damage per weapon die.</summary>
    private void ApplySparkFist(EntityUid user, EntityUid target, CFCombatOptionsComponent? style, CFStrikeWeaponStats weapon, bool isObject)
    {
        if (style == null || isObject || weapon.Item != null || !weapon.Traits.Unarmed || _timing.CurTime >= style.SparkFistUntil)
            return;

        var fire = Math.Max(1, weapon.DamageDice);
        _effects.DealDamage(user, target, fire, "Fire", critical: false);
        _effects.DealDamage(user, user, fire, "Fire", critical: false);
    }

    private void ApplyTailToxin(
        EntityUid user,
        EntityUid target,
        CFCombatOptionsComponent? style,
        string damageType,
        bool unarmed,
        bool isObject,
        bool heldWeapon)
    {
        if (style == null || isObject || _timing.CurTime >= style.TailToxinUntil)
            return;

        if (style.ToxinAnyWeapon)
        {
            if (!heldWeapon)
                return;
        }
        else if (style.ToxinUnarmedOnly)
        {
            if (!unarmed)
                return;
        }
        else if (!string.Equals(damageType, "Piercing", StringComparison.OrdinalIgnoreCase)
                 && !string.Equals(damageType, "Slashing", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        style.TailToxinUntil = TimeSpan.Zero;
        Dirty(user, style);
        var level = CompOrNull<CFCombatantComponent>(user)?.Level ?? 1;
        if (style.ToxinDice > 0)
            _bonuses.AddPersistent(target, "Poison", style.ToxinDice, style.ToxinDie, 0, user);
        else
            _bonuses.AddPersistent(target, "Poison", 0, 0, Math.Max(1, level), user);
        _popup.PopupEntity(Loc.GetString("cf-act-tail-toxin-hit"), target);
    }

    private void YoureNext(EntityUid user, EntityUid downed)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? opt) || !opt.YoureNext || opt.ReactionSpent != 0)
            return;

        var here = _transform.GetMapCoordinates(user);
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(here, 6f + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var (uid, _) in near.List)
        {
            if (uid == user || uid == downed || !_factions.CanHarm(user, uid))
                continue;

            if (!_conditions.TrySpendReaction(user, CFReactions.Next))
                return;

            _conditions.TryDemoralize(user, uid, 2);
            return;
        }
    }

    /// <summary>
    /// A miss plays the weapon swing at the target, so it does not use the hit noise.
    /// A hit plays <c>soundHit</c>, or a slash/smash default when the weapon has none.
    /// </summary>
    private void PlayStrikeImpact(EntityUid weaponUid, EntityUid target, CFDegree degree, string cfDamageType, bool melee)
    {
        if (!melee || !TryComp(weaponUid, out MeleeWeaponComponent? weapon))
            return;

        var sound = degree is CFDegree.Failure or CFDegree.CriticalFailure
            ? weapon.SwingSound
            : weapon.HitSound ?? CFMeleeAudio.HitSound(_prototypes, cfDamageType);

        _audio.PlayPvs(sound, Transform(target).Coordinates, sound.Params.WithVariation(0.05f));
    }

    private float GetDistanceFeet(EntityUid from, EntityUid to)
    {
        var a = _transform.GetWorldPosition(from);
        var b = _transform.GetWorldPosition(to);
        var tiles = Vector2.Distance(a, b);
        return CFMelee.TilesToFeet(tiles);
    }

    private void RaiseDamaged(EntityUid target, EntityUid source, int amount, string? damageType = null, bool criticalHit = false)
    {
        var ev = new CFDamagedEvent(source, amount, damageType, criticalHit, Attack: true);
        RaiseLocalEvent(target, ref ev);
    }

    private void MirrorToSs14(
        EntityUid user,
        EntityUid target,
        CFCombatantComponent defender,
        int cfDamage,
        string damageType,
        bool isObject)
    {
        if (!isObject || _conditions.Petrified(target))
        {
            // CF HP is the source of truth. The SS14 bar is rewritten from it, under the Critical threshold.
            _dying.SyncHealthBar(target, defender);
            return;
        }

        var ss14Type = ToSs14DamageType(damageType);
        var amount = (FixedPoint2) cfDamage;

        if (amount <= 0)
            return;

        var spec = new DamageSpecifier();
        spec.DamageDict[ss14Type] = amount;
        _damageable.TryChangeDamage(target, spec, ignoreResistances: true, origin: user);
    }

    private void DestroyObject(EntityUid user, EntityUid target)
    {
        _break.Break(user, target);
    }

    private string ToSs14DamageType(string pf2eType)
    {
        return CFDamageTypes.TryResolve(_prototypes, pf2eType, out var type) ? type.Ss14Type.Id : "Blunt";
    }
}
