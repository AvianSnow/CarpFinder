using System;
using System.Numerics;
using Content.Server.CF.Actions;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.Inventory;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Shields in the hand, right-click maneuvers, Grapple by pulling, Escape, marks, and prone.</summary>
[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFManeuverTest : GameTest
{
    private static readonly ProtoId<CFFeatPrototype> TitanWrestlerId = "CFTitanWrestler";
    private static readonly ProtoId<CFFeatPrototype> LargerThanLifeGuardianId = "CFLargerThanLifeGuardian";
    private static readonly ProtoId<CFFeatPrototype> TangleofLimbsId = "CFTangleofLimbs";
    private static readonly ProtoId<CFFeatPrototype> PowerfulShoveId = "CFPowerfulShove";

    private const int Extreme = 60;

    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFManeuverHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFManeuverHero
  id: CFManeuverFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFShieldSystem Shields => SEntMan.System<CFShieldSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private EntityUid Mob(string id, int x, int strength = 0)
    {
        var mob = SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
        SEntMan.GetComponent<CFAbilityScoreComponent>(mob).AbilityModifiers[CFAbility.Strength] = strength;
        return mob;
    }

    private void Rest(EntityUid mob)
    {
        if (SEntMan.TryGetComponent(mob, out CFActionPoolComponent pool))
            pool.Stamina = 100f;
    }

    private EntityUid Give(EntityUid mob, string item)
    {
        var uid = SEntMan.SpawnAttachedTo(item, _map.Local(0, 0));
        Assert.That(Hands.TryPickupAnyHand(mob, uid, checkActionBlocker: false));
        return uid;
    }

    [Test]
    public async Task OversizedTargetsCostNothingUntilTheWrestlerQualifies()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, 40);
            var foe = Mob("CFManeuverFoe", 1);
            var actor = SEntMan.GetComponent<CFCombatantComponent>(hero);
            actor.Size = CFSize.Small;
            var target = SEntMan.GetComponent<CFCombatantComponent>(foe);
            target.Size = CFSize.Large;
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 3;
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Grapple, foe), Is.False);
            Assert.That(Maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.None));
            Give(foe, "CFSteelShield");
            Assert.That(Maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.None));
            Assert.That(Maneuvers.TryGrapple(hero, foe), Is.False);
            Assert.That(Maneuvers.TryTrip(hero, foe), Is.False);
            Assert.That(Maneuvers.TryReposition(hero, foe), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(3f));
            var feat = Server.ProtoMan.Index(TitanWrestlerId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFTitanWrestler");
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Grapple, foe));
            Assert.That(Maneuvers.CanTrip(hero, foe));
            actor.Size = CFSize.Tiny;
            Assert.That(Maneuvers.CanTrip(hero, foe), Is.False);
            target.Size = CFSize.Medium;
            Assert.That(Maneuvers.CanTrip(hero, foe), Is.False, "A Tiny wrestler must share the target's space.");
            actor.Size = CFSize.Small;
            Assert.That(Maneuvers.TryTrip(hero, foe));
            Assert.That(pool.Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task LargerThanLifeCountsOnlyWornHeavyArmor()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var foe = Mob("CFManeuverFoe", 1);
            var sizes = SEntMan.System<CFSizeSystem>();
            SEntMan.GetComponent<CFCombatantComponent>(hero).Size = CFSize.Tiny;
            var feat = Server.ProtoMan.Index(LargerThanLifeGuardianId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFLargerThanLifeGuardian");
            Assert.That(sizes.CanManeuver(hero, foe), Is.False);
            var plate = SEntMan.SpawnAttachedTo("CFHalfPlate", _map.Local(0, 0));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(hero, plate, "outerClothing", silent: true, force: true));
            Assert.That(sizes.CanManeuver(hero, foe));
            Assert.That(sizes.Size(hero), Is.EqualTo(CFSize.Tiny));
            SEntMan.GetComponent<CFCombatantComponent>(foe).Size = CFSize.Large;
            Assert.That(sizes.CanManeuver(hero, foe), Is.False);
            var limbs = Server.ProtoMan.Index(TangleofLimbsId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, limbs.Grants, "feat:CFTangleofLimbs");
            Assert.That(sizes.CanManeuver(hero, foe));
        });
    }

    [TestCase(true, true, true, 4, 4)]
    [TestCase(true, true, true, -1, 1)]
    [TestCase(true, true, false, 4, 0)]
    [TestCase(false, true, true, 4, 0)]
    [TestCase(true, false, true, 4, 0)]
    public async Task PowerfulShoveHurtsOnlyOnImpact(bool feat, bool shove, bool wall, int strength, int expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid foe = default;
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength);
            foe = Mob("CFManeuverFoe", 1);
            if (feat)
            {
                var grants = Server.ProtoMan.Index(PowerfulShoveId).Grants;
                SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, grants, "feat:CFPowerfulShove");
            }

            if (wall)
                SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(2, 0));

            Conditions.Push(hero, foe, 5, shove: shove);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp, Is.EqualTo(200 - expected));
            Assert.That(SEntMan.HasComponent<CFShoveImpactComponent>(foe), Is.False);
        });
    }

    [Test]
    public async Task ShieldStaysRaisedInEitherHandAndLowersWhenDropped()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var shield = Give(hero, "CFSteelShield");
            var comp = SEntMan.GetComponent<CFShieldComponent>(shield);

            Assert.That(Shields.RaisedBonus(hero), Is.Zero);
            Shields.SetRaised((shield, comp), true);
            Assert.That(Shields.RaisedBonus(hero), Is.EqualTo(2));

            Give(hero, "CFHoodedLantern");
            Assert.That(Shields.RaisedBonus(hero), Is.EqualTo(2), "It counts in either hand.");

            Assert.That(Hands.TryDrop(hero, shield, checkActionBlocker: false));
            Assert.That(comp.Raised, Is.False);
            Assert.That(Shields.RaisedBonus(hero), Is.Zero);
        });
    }

    [Test]
    public async Task RightClickChoosesTheManeuver()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var foe = Mob("CFManeuverFoe", 1);

            Assert.That(Maneuvers.Decide(hero, foe), Is.EqualTo(CFManeuver.Shove), "An empty-handed target can only be shoved.");

            Give(foe, "CFHoodedLantern");
            Assert.That(Maneuvers.Decide(hero, foe), Is.EqualTo(CFManeuver.Disarm));

            Give(hero, "CFSteelShield");
            Assert.That(Maneuvers.Decide(hero, foe), Is.EqualTo(CFManeuver.Shove), "A shield always shoves.");
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ShoveOffersOneFreeStrideOnlyAfterTheTargetMoves(bool npcEntry)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, Extreme);
            var foe = Mob("CFManeuverFoe", 1);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 3f;

            if (npcEntry)
                Assert.That(Maneuvers.TryUse(hero, CFBasicAction.Maneuver, foe));
            else
                Assert.That(Maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.Shove));

            var stride = SEntMan.GetComponent<CFShoveStrideComponent>(hero);
            Assert.That(pool.Stamina, Is.EqualTo(3f - pool.StaminaPerAction));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Maneuvers.TryShoveStride(hero, stride), Is.False, "No room to follow a blocked push.");

            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(foe, _map.Local(2, 0));
            var body = SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(hero);
            Assert.That(body.LinearVelocity.LengthSquared(), Is.Zero, "Declining leaves the user in place.");
            Assert.That(Maneuvers.TryShoveStride(hero, stride), Is.True);
            Assert.That(body.LinearVelocity.Length(), Is.EqualTo(6f).Within(0.01f));
            Assert.That(Maneuvers.TryShoveStride(hero, stride), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(3f - pool.StaminaPerAction));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));

            // Simulate the last fraction of a tile with no friction between updates.
            transform.SetCoordinates(hero, _map.Local(0, 0).Offset(new Vector2(0.95f, 0)));
            Maneuvers.Update(1f / 30);
            Assert.That(body.LinearVelocity.Length(), Is.EqualTo(1.5f).Within(0.01f));
            transform.SetCoordinates(hero, _map.Local(1, 0));
            Maneuvers.Update(1f / 30);
            Assert.That(body.LinearVelocity.Length(), Is.LessThan(0.01f));
        });
    }

    [Test]
    public async Task CriticalFailureOnAShoveDropsTheShover()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength: -Extreme);
            var foe = Mob("CFManeuverFoe", 1);

            // A natural 20 lifts this to a plain failure, so allow a few tries.
            for (var i = 0; i < 20 && !Conditions.IsProne(hero); i++)
            {
                Rest(hero);
                Maneuvers.TryManeuver(hero, foe);
                Assert.That(SEntMan.HasComponent<CFShoveStrideComponent>(hero), Is.False);
            }

            Assert.That(Conditions.IsProne(hero));
            Assert.That(Conditions.IsProne(foe), Is.False);
        });
    }

    [Test]
    public void RepositionLimitsTheRequestedPathFromTheVictim()
    {
        var start = new Vector2(10, 4);
        var end = start + new Vector2(3, 4);
        Assert.That(Vector2.Distance(start, CFRepositionSystem.Limit(start, end, 5)), Is.EqualTo(1f).Within(0.001f));
        Assert.That(Vector2.Distance(start, CFRepositionSystem.Limit(start, end, 10)), Is.EqualTo(2f).Within(0.001f));
        Assert.That(CFRepositionSystem.Limit(start, start, 5), Is.EqualTo(start));
        Assert.That(CFRepositionSystem.Limit(start, start + Vector2.UnitX, 10), Is.EqualTo(start + Vector2.UnitX));
    }

    [Test]
    public async Task HorsechopperNeedsBothHandsForReachAndRightClickTrip()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, Extreme);
            var near = Mob("CFManeuverFoe", 1);
            var far = Mob("CFManeuverFoe", 2);
            var weapon = Give(hero, "CFHorsechopper");
            var wield = SEntMan.GetComponent<WieldableComponent>(weapon);
            var grips = SEntMan.System<SharedWieldableSystem>();
            if (wield.Wielded)
                Assert.That(grips.TryUnwield((weapon, wield), hero, force: true));

            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            var before = pool.Stamina;
            Assert.That(Maneuvers.CanTrip(hero, near), Is.True, "The free hand still works.");
            Assert.That(Maneuvers.TryTrip(hero, far), Is.False);
            Assert.That(Maneuvers.TryManeuver(hero, near), Is.EqualTo(CFManeuver.None));
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(Maneuvers.TripBonus(hero, near, out var item, out _), Is.Zero);
            Assert.That(item, Is.Null);

            Assert.That(grips.TryWield((weapon, wield), hero));
            Assert.That(Maneuvers.CanTrip(hero, far));
            Assert.That(Maneuvers.TryManeuver(hero, far), Is.EqualTo(CFManeuver.Trip));
            Assert.That(Conditions.IsProne(far));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task TripUsesTheHighestItemBonusAndKeepsTheLooseGripPenalty()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var foe = Mob("CFManeuverFoe", 1);
            var sickle = Give(hero, "CFSickle");
            SEntMan.EnsureComponent<CFWeaponRunesComponent>(sickle).Potency = 2;
            var bonuses = SEntMan.System<CFBonusSystem>();
            int Bonus() => Maneuvers.TripBonus(hero, foe, out _, out _);
            Assert.That(Bonus(), Is.EqualTo(2));
            bonuses.AddBonus(hero, CFBonusStat.SkillChecks, CFBonusType.Item, 3, 60f, skill: "Stealth");
            Assert.That(Bonus(), Is.EqualTo(2));
            bonuses.AddBonus(hero, CFBonusStat.SkillChecks, CFBonusType.Item, 1, 60f, skill: "Athletics");
            Assert.That(Bonus(), Is.EqualTo(1));
            bonuses.AddBonus(hero, CFBonusStat.Maneuvers, CFBonusType.Item, 3, 60f);
            Assert.That(Bonus(), Is.Zero);
            Assert.That(Conditions.SkillBonus(hero, "Athletics", CFBonusStat.Maneuvers), Is.EqualTo(3));
            SEntMan.EnsureComponent<CFConditionComponent>(hero).LoosenedItems.Add(sickle);
            Assert.That(Bonus(), Is.EqualTo(-2));
        });
    }

    [Test]
    public async Task SickleCanBeSacrificedOnAFailedTrip()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength: -Extreme);
            var foe = Mob("CFManeuverFoe", 1);
            var sickle = Give(hero, "CFSickle");
            var condition = SEntMan.EnsureComponent<CFConditionComponent>(hero);
            condition.DropOnManeuverFailure = sickle;
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            var actions = SEntMan.System<CFActionPoolSystem>();
            var activities = SEntMan.System<CFActivitySystem>();
            activities.ManeuverBonus(hero, t => t.Trip, out var item, out var agile);
            Assert.That(item, Is.EqualTo(sickle));
            Assert.That(agile);
            pool.MapAttacks = 1;
            Assert.That(actions.TakeAttackMap(hero, CFAttackMap.Count, agile), Is.EqualTo(-4));
            Assert.That(actions.TakeAttackMap(hero, CFAttackMap.Count, agile), Is.EqualTo(-8));
            activities.ManeuverBonus(hero, t => t.Disarm, out _, out var disarmAgile);
            Assert.That(disarmAgile, Is.False);

            for (var i = 0; i < 15 && Hands.IsHolding(hero, sickle); i++)
            {
                Rest(hero);
                Assert.That(Maneuvers.TryTrip(hero, foe), Is.False);
            }

            Assert.That(Hands.IsHolding(hero, sickle), Is.False);
            Assert.That(Conditions.IsProne(hero), Is.False);
            Assert.That(condition.DropOnManeuverFailure, Is.Null);
        });
    }

    [Test]
    public async Task LooseGripAffectsOnlyTheDisarmedItem()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var foe = Mob("CFManeuverFoe", 1);
            var sickle = Give(hero, "CFSickle");
            var grip = SEntMan.EnsureComponent<CFConditionComponent>(hero);
            grip.LoosenedItems.Add(sickle);
            Assert.That(Conditions.CircumstanceAttackPenalty(hero, foe, item: sickle), Is.EqualTo(-2));
            Assert.That(Conditions.CircumstanceAttackPenalty(hero, foe), Is.Zero);
            Assert.That(Conditions.CircumstanceAttackPenalty(hero, foe, item: foe), Is.Zero);
            Assert.That(Conditions.CircumstanceAttackPenalty(hero, foe, terrainPenalty: -2, item: sickle), Is.EqualTo(-2));
            grip.LoosenedItems.Remove(sickle);
            Assert.That(Conditions.CircumstanceAttackPenalty(hero, foe, item: sickle), Is.Zero);
        });
    }

    [Test]
    public async Task CriticalDisarmDropsTheItem()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength: Extreme);
            var foe = Mob("CFManeuverFoe", 1);
            var item = Give(foe, "CFHoodedLantern");
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Athletics");

            // A natural 1 lowers this to a plain success, so allow a few tries.
            for (var i = 0; i < 20 && Hands.IsHolding(foe, item); i++)
            {
                Rest(hero);
                Assert.That(Maneuvers.TryManeuver(hero, foe), Is.EqualTo(CFManeuver.Disarm));
            }

            Assert.That(Hands.IsHolding(foe, item), Is.False);
        });
    }

    [Test]
    public async Task PullingAnEnemyGrapplesAndAFriendIsFree()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength: Extreme);
            var foe = Mob("CFManeuverFoe", 1, strength: -Extreme);
            var friend = Mob("CFManeuverHero", 2);
            var pulling = SEntMan.System<PullingSystem>();

            Assert.That(pulling.TryStartPull(hero, foe));
            var cond = SEntMan.GetComponent<CFConditionComponent>(foe);
            Assert.That(cond.Grabbed);
            Assert.That(cond.Grabber, Is.EqualTo(hero));

            var pullable = SEntMan.GetComponent<PullableComponent>(foe);
            Assert.That(pulling.TryStopPull(foe, pullable, foe), Is.False, "A grabbed creature cannot walk out of the pull.");

            Assert.That(pulling.TryStopPull(foe, pullable, hero));
            Assert.That(cond.Grabbed, Is.False, "Letting go ends the grab.");

            var other = Mob("CFManeuverHero", 3, strength: Extreme);
            Assert.That(pulling.TryStartPull(other, friend));
            Assert.That(SEntMan.HasComponent<CFConditionComponent>(friend) && SEntMan.GetComponent<CFConditionComponent>(friend).Grabbed, Is.False);
        });
    }

    [Test]
    public async Task EscapeCountsAsAnAttackOnlyForThePaidAttempt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var holder = Mob("CFManeuverHero", 0, strength: Extreme);
            var held = Mob("CFManeuverFoe", 1, strength: -Extreme);
            var actions = SEntMan.System<CFActionPoolSystem>();
            actions.Ensure(held);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(held);
            Conditions.ApplyGrabbed(held, holder);
            var cond = SEntMan.GetComponent<CFConditionComponent>(held);
            actions.CountAttack(held);
            Assert.That(actions.MapPenalty(held, agile: false), Is.EqualTo(-5));
            Assert.That(Maneuvers.TryEscape((held, cond)), Is.False);
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(actions.MapPenalty(held, agile: false), Is.EqualTo(-10));
            var paid = pool.Stamina;
            Assert.That(Maneuvers.TryEscape((held, cond)), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(paid));
            SEntMan.GetComponent<CFAbilityScoreComponent>(held).AbilityModifiers[CFAbility.Dexterity] = 150;
            Assert.That(Maneuvers.TryEscape((held, cond), free: true));
            Assert.That(pool.Stamina, Is.EqualTo(paid));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task RestrainedBlocksManeuversButEscapeIsStillAvailable()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var holder = Mob("CFManeuverHero", 0, strength: -Extreme);
            var held = Mob("CFManeuverFoe", 1, strength: Extreme);
            var actions = SEntMan.System<CFActionPoolSystem>();
            actions.Ensure(held);
            var before = actions.ReadyCount(held);
            Conditions.ApplyGrabbed(held, holder);
            Conditions.ApplyCondition(held, CFConditionKind.Restrained, 1, 60f, holder, 15);
            var cond = SEntMan.GetComponent<CFConditionComponent>(held);
            Assert.That(Maneuvers.CanUse(held, CFBasicAction.Seek));
            Assert.That(Maneuvers.CanUse(held, CFBasicAction.Grapple, holder), Is.False);
            Assert.That(Maneuvers.CanUse(held, CFBasicAction.Reposition, holder), Is.False);
            Assert.That(Maneuvers.CanUse(held, CFBasicAction.Maneuver, holder), Is.False);
            Assert.That(Maneuvers.CanUse(held, CFBasicAction.Trip, holder), Is.False);
            Assert.That(Maneuvers.TryManeuver(held, holder), Is.EqualTo(CFManeuver.None));
            Assert.That(Maneuvers.TryGrapple(held, holder), Is.False);
            Assert.That(Maneuvers.TryReposition(held, holder), Is.False);
            Assert.That(Maneuvers.TryTrip(held, holder), Is.False);
            var trick = SEntMan.SpawnAttachedTo("CFActDirtyTrick", _map.Local(0, 0));
            Assert.That(Conditions.DisruptsAction(held, trick));
            Assert.That(actions.ReadyCount(held), Is.EqualTo(before));
            Assert.That(Maneuvers.TryEscape((held, cond)));
            Assert.That(Conditions.Has(held, CFConditionKind.Restrained), Is.False);
            Assert.That(Conditions.DisruptsAction(held, trick), Is.False);
            Assert.That(actions.ReadyCount(held), Is.EqualTo(before - 1));
        });
    }

    [Test]
    public async Task EscapeBreaksTheGrabAndThePull()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, strength: -Extreme);
            var foe = Mob("CFManeuverFoe", 1, strength: Extreme);
            Conditions.ApplyGrabbed(foe, hero);
            var cond = SEntMan.GetComponent<CFConditionComponent>(foe);

            Assert.That(Maneuvers.TryEscape((foe, cond)));
            Assert.That(cond.Grabbed, Is.False);
        });
    }

    [Test]
    public async Task PointingMarksALivingEnemyOnce()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            var foe = Mob("CFManeuverFoe", 3);
            var friend = Mob("CFManeuverHero", 1);
            var opt = SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero);

            Assert.That(Maneuvers.TryMark((hero, opt), foe), Is.False, "Only marking classes mark.");

            opt.PointMark = CFPointMark.Prey;
            Assert.That(Maneuvers.TryMark((hero, opt), friend), Is.False);
            Assert.That(Maneuvers.TryMark((hero, opt), foe));
            Assert.That(opt.Prey, Is.EqualTo(foe));
            Assert.That(Maneuvers.TryMark((hero, opt), foe), Is.False, "Re-pointing at the mark costs nothing.");
        });
    }

    [Test]
    public async Task ProneMeansOffGuardAndWorseAttacks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            Assert.That(Conditions.ProneAttackPenalty(hero), Is.Zero);

            Conditions.KnockProne(hero);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hero));
            Assert.That(Conditions.ProneAttackPenalty(hero), Is.EqualTo(-2));

            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.AttackRoll, CFBonusType.Circumstance, -2, 6f);
            Assert.That(Conditions.ProneAttackPenalty(hero), Is.Zero, "Circumstance penalties do not stack.");
        });
    }

    [Test]
    public async Task StandingCostsOneActionAndWaitsForIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid rested = default;
        EntityUid spent = default;
        await Server.WaitAssertion(() =>
        {
            rested = ProneWith(0, 3f);
            spent = ProneWith(4, 0f);
        });

        // KnockProne locks a creature down for 3 seconds, and stock takes 2 more to get up.
        await Pair.RunSeconds(7);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.IsProne(rested), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(rested).Stamina, Is.EqualTo(2f));
            Assert.That(Conditions.IsProne(spent), "With no action left, the stand waits.");
        });
    }

    [Test]
    public async Task DeletingAProneCreatureLogsNoError()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0);
            Conditions.KnockProne(hero);
            SEntMan.DeleteEntity(hero);
        });
    }

    private EntityUid ProneWith(int x, float stamina)
    {
        var mob = Mob("CFManeuverHero", x);
        var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(mob);
        pool.Stamina = stamina;
        pool.NpcRegenSeconds = 1000f;
        Conditions.KnockProne(mob);
        return mob;
    }

    /// <summary>Trip is Athletics against Reflex: with +60 it always lands, and with -60 the tripper falls instead.</summary>
    [Test]
    public async Task TripKnocksProneAndACriticalFailureDropsTheTripper()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, Extreme);
            var foe = Mob("CFManeuverFoe", 1);
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Trip, foe));
            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.Trip, foe));
            Assert.That(Conditions.IsProne(foe));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(2f), "Trip is 1 action.");
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Trip, foe), Is.False, "It is already down.");

            var weak = Mob("CFManeuverHero", 3, -Extreme);
            var other = Mob("CFManeuverFoe", 4);
            Assert.That(Maneuvers.TryUse(weak, CFBasicAction.Trip, other), Is.False);
            Assert.That(Conditions.IsProne(weak), "A critical failure puts the tripper on the ground.");
            Assert.That(Conditions.IsProne(other), Is.False);
        });
    }

    [Test]
    public async Task AShoveNoLongerKnocksProne()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Mob("CFManeuverHero", 0, Extreme);
            var foe = Mob("CFManeuverFoe", 1);
            for (var i = 0; i < 4; i++)
            {
                Rest(hero);
                Maneuvers.TryManeuver(hero, foe);
            }

            Assert.That(Conditions.IsProne(foe), Is.False, "Prone comes from Trip now, not from three Shoves.");
        });
    }

    /// <summary>A Long Jump goes as far as the roll, up to Speed, and costs 2 actions, or 1 with Quick Jump.</summary>
    [Test]
    public async Task ALongJumpCarriesFartherThanALeap()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var hero = default(EntityUid);
        var start = 0f;
        await Server.WaitAssertion(() =>
        {
            hero = Mob("CFManeuverHero", 0, Extreme);
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(hero, Angle.FromDegrees(90));
            start = SEntMan.System<SharedTransformSystem>().GetWorldPosition(hero).X;
            Assert.That(Maneuvers.JumpActions(hero), Is.EqualTo(2));
            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.LongJump));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(1f));

            SEntMan.System<Content.Shared.CF.Character.CFCharacterFeatureSystem>().SetOption(hero, CFCombatOption.QuickJump);
            Assert.That(Maneuvers.JumpActions(hero), Is.EqualTo(1));
        });

        await Pair.RunTicksSync(90);
        await Server.WaitAssertion(() =>
        {
            // Speed 25 by default: a Leap is 10 feet (2 tiles), and a Long Jump with +60 reaches the full 25 (5 tiles).
            var moved = MathF.Abs(SEntMan.System<SharedTransformSystem>().GetWorldPosition(hero).X - start);
            Assert.That(moved, Is.GreaterThan(3.5f));
        });
    }
}
