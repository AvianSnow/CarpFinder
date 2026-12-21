using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Companions;
using Content.Shared.Mobs.Systems;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Hazards;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFTrainedMountTest : GameTest
{
    private static readonly ProtoId<CFFeatPrototype> RoughRiderId = "CFRoughRider";

    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    [TestCase("CFTrainedHorse", 0)]
    [TestCase("CFTrainedWolf", 1)]
    [TestCase("CFTrainedGoblinDog", 1)]
    public async Task RideLetsAPlayerCommandOneStrideDespiteLowNature(string id, int bonus)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(owner).Size = CFSize.Small;
            var animal = SEntMan.SpawnAttachedTo(id, map.Local(1, 0));
            var mount = SEntMan.GetComponent<CFTrainedMountComponent>(animal);
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(animal).Summoner.IsValid(), Is.False);
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(owner).AbilityModifiers[CFAbility.Wisdom] = -100;
            SEntMan.System<CFActionPoolSystem>().Ensure(owner);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(owner);
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(owner, owner, animal));
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(owner).Single(a => a.Owner == mount.Action);
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(animal);
            Assert.That(mount.Waiting);
            Assert.That(move.SprintSpeedModifier, Is.Zero);
            actions.PerformAction(owner, action, new CFActivityInstantEvent());
            Assert.That(mount.Waiting);
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            features.ApplyFeat(owner, Server.ProtoMan.Index(RoughRiderId));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(owner).Ride);
            Assert.That(SEntMan.System<CFTrainedMountSystem>().CommandBonus(owner, mount), Is.EqualTo(bonus));

            actions.PerformAction(owner, action, new CFActivityInstantEvent());
            Assert.That(mount.Waiting, Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(1f));
            Assert.That(move.SprintSpeedModifier, Is.Positive);
            var transform = SEntMan.System<SharedTransformSystem>();
            for (var i = 0; i < 8; i++)
                transform.SetCoordinates(animal, map.Local(2 - i % 2, 0));
            Assert.That(mount.Waiting);
            Assert.That(move.SprintSpeedModifier, Is.Zero);
        });
    }

    [TestCase("CFTrainedHorse")]
    [TestCase("CFTrainedWolf")]
    [TestCase("CFTrainedGoblinDog")]
    public async Task TrainedAnimalsCanLieDownAndStandOnCommand(string id)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, animal = default;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(user).Size = CFSize.Small;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Wisdom] = 100;
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            animal = SEntMan.SpawnAttachedTo(id, map.Local(1, 0));
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.Stand), Is.False);
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.LieDown));
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(animal));
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.LieDown), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, animal), Is.False);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(animal));
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.Stand));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFConditionSystem>().IsProne(animal), Is.False);
            Assert.That(SEntMan.GetComponent<CFTrainedMountComponent>(animal).Waiting, Is.False);
            var fights = SEntMan.System<CFFightSystem>();
            Assert.That(fights.IsFighting(user), Is.False, "Ordering the animal must not provoke it.");
            Assert.That(fights.IsFighting(animal), Is.False);
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(user));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(user).CurrentHp, Is.EqualTo(10));
            // Once it is on its feet again the animal is free to wander. Bring the rider back into reach.
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(user, map.Local(0, 0));
            transform.SetCoordinates(animal, map.Local(1, 0));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, animal));
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.LieDown), Is.False);
        });
    }

    [Test]
    public async Task SeekingAnimalAlertsTheHandlerWithoutRevealingToEveryone()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(user);
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Wisdom] = 100;
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            var animal = SEntMan.SpawnAttachedTo("CFTrainedHorse", map.Local(1, 0));
            var stats = SEntMan.GetComponent<CFCombatantComponent>(animal);
            Assert.That(stats.PrintedPerception, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<CFSensesComponent>(animal).ImpreciseFeet, Is.EqualTo(30));
            stats.PrintedPerception = 100;

            var hider = SEntMan.SpawnAttachedTo("MobHuman", map.Local(2, 0));
            var other = SEntMan.SpawnAttachedTo("MobHuman", map.Local(-1, 0));
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(hider);
            stealth.Active = true;
            foreach (var observer in new[] { user, animal, other })
                stealth.Detection[observer] = CFDetection.Undetected;
            var trap = SEntMan.SpawnAttachedTo("CFSpikeTrap", map.Local(3, 0));
            Assert.That(SEntMan.System<CFTrainedMountSystem>().Order(user, animal, CFAnimalOrder.Seek));
            Assert.That(stealth.Detection[user], Is.EqualTo(CFDetection.Hidden));
            Assert.That(stealth.Detection[other], Is.EqualTo(CFDetection.Undetected));
            var hazard = SEntMan.GetComponent<CFHazardComponent>(trap);
            Assert.That(hazard.DetectedBy, Does.Contain(user));
            Assert.That(hazard.DetectedBy, Does.Not.Contain(other));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ATrainedMountCanLeapWithTheRiderAndLosesTheActionOnDismount()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        EntityUid user = default, horse = default, leap = default;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(user).Size = CFSize.Small;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Wisdom] = -100;
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            horse = SEntMan.SpawnAttachedTo("CFTrainedHorse", map.Local(1, 0));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, horse));
            var actions = SEntMan.System<SharedActionsSystem>();
            var mount = SEntMan.GetComponent<CFTrainedMountComponent>(horse);
            var action = actions.GetActions(user).Single(a => a.Owner == mount.Leap);
            leap = action.Owner;
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(horse, Angle.FromDegrees(90));
            actions.PerformAction(user, action, new CFActivityInstantEvent());
            Assert.That(SEntMan.HasComponent<CFLeapingComponent>(horse), Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(RoughRiderId));
            actions.PerformAction(user, action, new CFActivityInstantEvent());
            Assert.That(SEntMan.HasComponent<CFLeapingComponent>(horse));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(1f));
            Assert.That(mount.Waiting);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFLeapingComponent>(horse), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(horse).Coordinates.Position.X,
                Is.GreaterThan(map.Local(3, 0).Position.X));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryUnbuckle(user, user));
            Assert.That(SEntMan.System<SharedActionsSystem>().GetActions(user).Any(a => a.Owner == leap), Is.False);
        });
    }

    [Test]
    public async Task CommandedStrikeUsesNatureAndTheAnimalsOwnAttackPenalty()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(user).Size = CFSize.Small;
            var scores = SEntMan.EnsureComponent<CFAbilityScoreComponent>(user);
            scores.AbilityModifiers[CFAbility.Wisdom] = -100;
            var pool = SEntMan.System<CFActionPoolSystem>();
            pool.Ensure(user);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(RoughRiderId));

            var horse = SEntMan.SpawnAttachedTo("CFTrainedHorse", map.Local(1, 0));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, horse));
            var mount = SEntMan.GetComponent<CFTrainedMountComponent>(horse);
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(user).Single(a => a.Owner == mount.Strike);
            var target = SEntMan.SpawnAttachedTo("MobHuman", map.Local(5, 0));
            var combat = SEntMan.EnsureComponent<CFCombatantComponent>(target);
            combat.MaxHp = combat.CurrentHp = 500;
            combat.ArmorClass = -100;

            void Strike() => actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Strike();
            Assert.That(pool.ReadyCount(user), Is.EqualTo(3), "Out of reach.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(target, map.Local(2, 0));
            Strike();
            Assert.That(pool.ReadyCount(user), Is.EqualTo(2), "Ride does not bypass the Nature check.");
            Assert.That(combat.CurrentHp, Is.EqualTo(500));
            scores.AbilityModifiers[CFAbility.Wisdom] = 100;
            Strike();
            Assert.That(pool.ReadyCount(user), Is.EqualTo(1));
            Assert.That(combat.CurrentHp, Is.LessThan(500));
            Assert.That(pool.MapPenalty(horse, false), Is.Not.Zero);
            Assert.That(pool.MapPenalty(user, false), Is.Zero);
        });
    }

    [Test]
    public async Task OnlyARoughRiderCanRideABondedWolfOfSufficientSize()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var rider = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(rider).Size = CFSize.Small;
            var wolf = SEntMan.SpawnAttachedTo("CFCompanionWolf", map.Local(1, 0));
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.Bind(rider, wolf);
            var build = new CFCharacterBuildData { Class = "Ranger", Level = 6, PetId = "CFPetWolf", ClassFeat = "CFAnimalCompanionRanger" };
            var pet = Server.ProtoMan.Index<CFPetPrototype>(build.PetId);
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 6, "CFMatureAnimalCompanionRanger");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(wolf);
            companions.ApplyAnimalStats(wolf, combat, CFPetMath.Present(pet, build, null), build);
            Assert.That(combat.Size, Is.EqualTo(CFSize.Medium));
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(CFPetMath.IsSteed(pet, CFSize.Small, build), Is.False);
            Assert.That(buckle.TryBuckle(rider, rider, wolf), Is.False);
            build.AncestryFeat = "CFRoughRider";
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(rider, Server.ProtoMan.Index(RoughRiderId));
            Assert.That(CFPetMath.IsSteed(pet, CFSize.Small, build));
            Assert.That(buckle.TryBuckle(rider, rider, wolf));
        });
    }
}
