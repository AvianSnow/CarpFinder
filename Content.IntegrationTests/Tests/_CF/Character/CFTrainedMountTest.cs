using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Companions;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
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
