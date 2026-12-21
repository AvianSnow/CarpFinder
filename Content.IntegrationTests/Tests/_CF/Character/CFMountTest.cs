using Content.IntegrationTests.Fixtures;
using System.Linq;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Server.CF.Companions;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Server.CF.GOAP;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Companions;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Client.Input;
using Robust.Client.Timing;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFMountSystem))]
public sealed class CFMountTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private async Task MoveRight(BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var key = EngineKeyFunctions.MoveRight;
            var input = Client.ResolveDependency<IInputManager>();
            var timing = Client.ResolveDependency<IClientGameTiming>();
            var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                input.NetworkBindMap.KeyFunctionID(key)) { State = state };
            CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session!, key, message);
        });
    }

    [TestCase(CFSize.Small, "CFPetGoblinDog", "CFPetGoblinDog")]
    [TestCase(CFSize.Medium, "CFPetGoblinDog", "CFPetHorse")]
    [TestCase(CFSize.Medium, "CFPetCat", "CFPetHorse")]
    [TestCase(CFSize.Medium, "", "CFPetHorse")]
    public async Task FaithfulSteedGrantsOnlyAMountThatCanCarryTheChampion(CFSize size, string pick, string expected)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(owner).Size = size;
            SEntMan.EnsureComponent<CFTraitComponent>(owner).Traits.Add("Holy");
            var build = new CFCharacterBuildData { Class = "Champion", ClassFeat = "CFFaithfulSteed", PetId = pick };
            Assert.That(CFPetMath.ClassHasCompanion(Server.ProtoMan, "Champion"));
            Assert.That(CFPetMath.GrantsSteed(Server.ProtoMan, build));
            SEntMan.System<CFCharacterSpawnSystem>().EnsureCompanion(owner, build, 1);
            var companions = SEntMan.EntityQueryEnumerator<CFCompanionComponent>();
            var count = 0;
            while (companions.MoveNext(out var uid, out var companion))
            {
                if (companion.Summoner != owner)
                    continue;

                count++;
                Assert.That(companion.PetId, Is.EqualTo(expected));
                Assert.That(SEntMan.HasComponent<CFMountComponent>(uid));
                Assert.That(SEntMan.GetComponent<CFTraitComponent>(uid).HasTrait("Holy"));
                Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(owner, owner, uid));
            }

            Assert.That(count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EqualSizedRiderCannotBuckleEvenAsOwner()
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            var mount = SEntMan.SpawnAttachedTo("CFCompanionGoblinDog", arena.Local(1, 0));
            SEntMan.System<CFCompanionSystem>().Bind(owner, mount);
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(owner, owner, mount, popup: false), Is.False);
            Assert.That(SEntMan.System<VehicleSystem>().HasOperator(mount), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GoingDownEndsTheRide(bool riderFalls)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(owner).Size = CFSize.Small;
            var mount = SEntMan.SpawnAttachedTo("CFCompanionGoblinDog", arena.Local(1, 0));
            SEntMan.System<CFCompanionSystem>().Bind(owner, mount);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(owner, owner, mount));
            SEntMan.System<MobStateSystem>().ChangeMobState(riderFalls ? owner : mount, MobState.Dead);
            Assert.That(SEntMan.GetComponent<BuckleComponent>(owner).Buckled, Is.False);
            Assert.That(SEntMan.System<VehicleSystem>().HasOperator(mount), Is.False);
            Assert.That(buckle.TryBuckle(owner, owner, mount, popup: false), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GallopEndsOnDismountOrAfterTwoStrides(bool dismount)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        EntityUid owner = default, horse = default;
        await Server.WaitAssertion(() =>
        {
            owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            horse = SEntMan.SpawnAttachedTo("CFCompanionHorse", arena.Local(1, 0));
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.Bind(owner, horse);
            var pet = SEntMan.GetComponent<CFCompanionComponent>(horse);
            pet.PetId = "CFPetHorse";
            var combat = SEntMan.GetComponent<CFCombatantComponent>(horse);
            combat.SpeedFeet = 40;
            var gallop = SEntMan.GetComponent<CFGallopComponent>(horse);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(owner, owner, horse));
            Assert.That(gallop.Action, Is.Null, "A young horse cannot gallop.");
            var build = new CFCharacterBuildData { Class = "Ranger", Level = 10, PetId = pet.PetId, ClassFeat = "CFAnimalCompanionRanger" };
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 6, "CFMatureAnimalCompanionRanger");
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 10, "CFIncredibleCompanionRanger");
            build.OptionPicks.Add(new CFOptionPick { Source = "CFIncredibleCompanionRanger", Value = "pick:CompanionNimble" });
            companions.ApplyAnimalStats(horse, combat, CFPetMath.Present(Server.ProtoMan.Index<CFPetPrototype>(pet.PetId), build, null), build);
        });

        // Buckling has a short delay before the rider can dismount.
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var buckle = SEntMan.System<SharedBuckleSystem>();
            var gallop = SEntMan.GetComponent<CFGallopComponent>(horse);
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(horse);
            var baseline = movement.SprintSpeedModifier;
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(owner).Single(a => a.Owner == gallop.Action);
            actions.PerformAction(owner, action, new CFActivityInstantEvent());
            Assert.That(gallop.Active);
            Assert.That(gallop.RemainingFeet, Is.EqualTo(100));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(baseline * 1.25f).Within(0.001f));
            var transform = SEntMan.System<SharedTransformSystem>();
            for (var i = 0; i < 19; i++)
                transform.SetCoordinates(horse, arena.Local(2 - i % 2, 0));

            Assert.That(gallop.Active);
            Assert.That(gallop.RemainingFeet, Is.EqualTo(5));
            if (dismount)
            {
                Assert.That(buckle.TryUnbuckle(owner, owner));
                Assert.That(gallop.Action, Is.Null);
            }
            else
            {
                transform.SetCoordinates(horse, arena.Local(1, 0));
                Assert.That(gallop.Action, Is.Not.Null);
            }
            Assert.That(gallop.Active, Is.False);
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(baseline).Within(0.001f));
        });
    }

    [Test]
    public async Task HorseTakesOnlyItsRiderAndReturnsControlAfterDismount()
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        EntityUid owner = default, horse = default;
        await Server.WaitAssertion(() =>
        {
            owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, owner);
            horse = SEntMan.SpawnAttachedTo("CFCompanionHorse", arena.Local(1, 0));
            SEntMan.System<CFCompanionSystem>().Bind(owner, horse);
            var stranger = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(1, 1));
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(stranger, stranger, horse, popup: false), Is.False);
            Assert.That(buckle.TryBuckle(owner, owner, horse));
            Assert.That(SEntMan.System<VehicleSystem>().HasOperator(horse));
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(horse).Paused);
        });

        await Pair.RunTicksSync(30);
        await Client.WaitAssertion(() =>
        {
            var rider = CEntMan.GetEntity(SEntMan.GetNetEntity(owner));
            Assert.That(CEntMan.HasComponent<RelayInputMoverComponent>(rider));
        });
        var start = SEntMan.GetComponent<TransformComponent>(horse).LocalPosition;
        await MoveRight(BoundKeyState.Down);
        await Pair.RunTicksSync(12);
        await MoveRight(BoundKeyState.Up);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.GetComponent<TransformComponent>(horse);
            Assert.That(transform.LocalPosition.X, Is.GreaterThan(start.X + 0.1f));
            Assert.That(SEntMan.GetComponent<TransformComponent>(owner).ParentUid, Is.EqualTo(horse));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryUnbuckle(owner, owner));
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(owner), Is.False);
            Assert.That(SEntMan.GetComponent<BuckleComponent>(owner).Buckled, Is.False);
            Assert.That(SEntMan.System<VehicleSystem>().HasOperator(horse), Is.False);
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(horse).Paused, Is.False);
        });
    }
}
