using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Companions;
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

    [TestCase(true)]
    [TestCase(false)]
    public async Task GoingDownEndsTheRide(bool riderFalls)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(0, 0));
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
