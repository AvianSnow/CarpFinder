using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Fishing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Client.Input;
using Robust.Client.Timing;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Fishing;

[TestFixture]
[TestOf(typeof(CFFishingSystem))]
public sealed class CFFishingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private CFDevMap _map = default!;
    private EntityUid _user;
    private EntityUid _water;
    private EntityUid _rod;
    private CFFishingRodComponent Rod => SEntMan.GetComponent<CFFishingRodComponent>(_rod);
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private TimeSpan Now => Server.ResolveDependency<IGameTiming>().CurTime;

    private async Task SetupLake()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            _user = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            _water = SEntMan.SpawnAttachedTo("FloorWaterEntity", _map.Local(1, 0));
            _rod = SEntMan.SpawnAttachedTo("CFFishingRod", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(_user, _rod));
            Rod.WaitMin = 10;
            Rod.WaitMax = 10;
        });
    }

    private async Task ClickWater()
    {
        var water = SEntMan.GetNetEntity(_water);
        var spot = SEntMan.GetNetCoordinates(_map.Local(1, 0));
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.WaitPost(() =>
            {
                var key = EngineKeyFunctions.Use;
                var input = Client.ResolveDependency<IInputManager>();
                var timing = Client.ResolveDependency<IClientGameTiming>();
                var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                    input.NetworkBindMap.KeyFunctionID(key))
                {
                    State = state,
                    Coordinates = CEntMan.GetCoordinates(spot),
                    Uid = CEntMan.GetEntity(water),
                };
                CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session!, key, message);
            });
            await Pair.RunTicksSync(5);
        }
    }

    [Test]
    public async Task ConnectedPlayerCastsAndReelsWithNormalClicks()
    {
        await SetupLake();
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Pair.Player!, _user));
        await Pair.RunTicksSync(30);
        await ClickWater();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rod.Fisher, Is.EqualTo(_user));
            Rod.BiteAt = Now;
        });
        await Pair.RunTicksSync(40);
        await ClickWater();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rod.Fisher, Is.Null);
            Assert.That(SEntMan.EntityQuery<CFCaughtFishComponent>().Count(), Is.EqualTo(1));
        });
    }

    private void Cast()
    {
        var ev = new AfterInteractEvent(_user, _rod, _water, _map.Local(1, 0), true);
        SEntMan.EventBus.RaiseLocalEvent(_rod, ev);
        Assert.That(ev.Handled);
    }

    private void Reel(EntityUid user)
    {
        var ev = new UseInHandEvent(user);
        SEntMan.EventBus.RaiseLocalEvent(_rod, ev);
    }

    [Test]
    public async Task APlayerWithoutABuildCanBaitCastAndCatchOnce()
    {
        await SetupLake();
        await Server.WaitAssertion(() =>
        {
            var bread = SEntMan.SpawnAttachedTo("CFFoodBreadSlice", _map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(_user, bread));
            var bait = new InteractUsingEvent(_user, bread, _rod, _map.Local(0, 0));
            SEntMan.EventBus.RaiseLocalEvent(_rod, bait);
            Assert.That(Rod.Baited);
            Cast();
            Assert.That(Rod.Baited, Is.False);
            Assert.That(Rod.BiteAt - Now, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Rod.BiteAt = Now;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rod.EscapeAt, Is.Not.Null);
            var stranger = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 1));
            Reel(stranger);
            Assert.That(Rod.Fisher, Is.EqualTo(_user));
            Assert.That(SEntMan.EntityQuery<CFCaughtFishComponent>(), Is.Empty);
            Reel(_user);
            Reel(_user);
            Assert.That(Rod.Fisher, Is.Null);
            Assert.That(Rod.Float, Is.Null);
            var fish = SEntMan.EntityQuery<CFCaughtFishComponent>().Single();
            Assert.That(fish.Length, Is.InRange(fish.MinLength, fish.MaxLength));
        });
    }

    [Test]
    public async Task EarlyLateDroppedAndCoveredLinesNeverAwardACatch()
    {
        await SetupLake();
        await Server.WaitAssertion(() =>
        {
            Cast();
            Assert.That(Rod.BiteAt - Now, Is.EqualTo(TimeSpan.FromSeconds(10)));
            Reel(_user);
            Assert.That(Rod.Fisher, Is.Null);
            Cast();
            Rod.EscapeAt = Now;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rod.Fisher, Is.Null);
            Cast();
            Assert.That(Hands.TryDrop(_user, _rod, checkActionBlocker: false));
            Assert.That(Rod.Float, Is.Null);
            Assert.That(Hands.TryPickupAnyHand(_user, _rod));
            Cast();
            Rod.EscapeAt = Now + TimeSpan.FromSeconds(1);
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(1, 0));
            Reel(_user);
            Cast();
            Assert.That(Rod.Fisher, Is.Null);
            Assert.That(SEntMan.EntityQuery<CFCaughtFishComponent>(), Is.Empty);
        });
    }
}
