using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Shop;
using Content.Server.Station.Systems;
using Content.Shared.Maps;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Shop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Shop;

/// <summary>
/// Urist ShopKeeper, who stands in for a merchant: he sells at double the price, nobody can harm him, he talks at most
/// once a minute, and he leaves in a puff of smoke.
/// </summary>
[TestFixture]
[TestOf(typeof(CFShopkeeperServerSystem))]
public sealed class CFShopkeeperTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFShopkeeperTestHuman
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore

- type: entity
  parent: BaseItem
  id: CFShopkeeperTestGoods
  components:
  - type: CFItemPrice
    copper: 100
";

    private CFDevMap _map = default!;

    private CFCoinSystem Coins => SEntMan.System<CFCoinSystem>();

    /// <summary>A human holding a wallet with 10 gp in it.</summary>
    private EntityUid Human()
    {
        var mob = SEntMan.SpawnAttachedTo("CFShopkeeperTestHuman", _map.Local(1, 0));
        var wallet = SEntMan.SpawnAttachedTo("CFWallet", _map.Local(1, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(mob, wallet));
        Coins.PayInto(wallet, mob, 1000);
        return mob;
    }

    private Entity<CFShopkeeperComponent> Keeper()
    {
        var uid = SEntMan.SpawnAttachedTo("CFMobUristShopkeeper", _map.Local(0, 0));
        return (uid, SEntMan.GetComponent<CFShopkeeperComponent>(uid));
    }

    [Test]
    public async Task HeSellsAtDoubleThePrice()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var keeper = Keeper();
            var buyer = Human();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(keeper).EntityName, Is.EqualTo("Urist ShopKeeper"));
            Assert.That(keeper.Comp.Markup, Is.EqualTo(200));

            var lines = new List<CFShopPurchaseLine> { new() { Prototype = "CFShopkeeperTestGoods", Quantity = 2 } };
            var bought = SEntMan.System<CFShopSystem>().Buy(buyer, lines, keeper.Comp.Markup);
            Assert.That(bought, Is.EqualTo(2));
            Assert.That(Coins.Total(buyer), Is.EqualTo(1000 - 2 * 200), "Two goods of 1 gp cost 4 gp from him.");
        });
    }

    [Test]
    public async Task NobodyCanHarmHim()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var keeper = Keeper();
            var attacker = Human();
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(attacker, keeper), Is.False);
        });
    }

    [Test]
    public async Task ClickingHimOpensTheShopAndHeTalksAtMostOnceAMinute()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        Entity<CFShopkeeperComponent> keeper = default;
        await Server.WaitAssertion(() =>
        {
            keeper = Keeper();
            var buyer = Human();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var timing = Server.ResolveDependency<IGameTiming>();

            interaction.InteractHand(buyer, keeper);
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().IsUiOpen(keeper.Owner, CFShopkeeperUiKey.Key, buyer));

            var next = keeper.Comp.NextLine;
            Assert.That(next, Is.GreaterThan(timing.CurTime), "He greeted the buyer, and waits a minute for his next line.");

            var other = Human();
            interaction.InteractHand(other, keeper);
            Assert.That(keeper.Comp.NextLine, Is.EqualTo(next), "A second customer within the minute gets no line.");
        });
    }

    /// <summary>
    /// On a station's merchant spawn point he stands while no merchant plays, goes when one joins, and comes back when
    /// the merchant leaves the game.
    /// </summary>
    [Test]
    public async Task HeStandsInWhileNoMerchantPlays()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        Entity<CFShopkeeperSpawnComponent> spawn = default;
        await Server.WaitPost(() =>
        {
            var empty = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>("Empty"));
            SEntMan.System<ServerStationSystem>()
                .InitializeNewStation(empty.Stations["Empty"], new[] { _map.Grid }, "Shop test", empty);

            var uid = SEntMan.SpawnAttachedTo("CFSpawnPointMerchant", _map.Local(0, 0));
            spawn = (uid, SEntMan.GetComponent<CFShopkeeperSpawnComponent>(uid));
            spawn.Comp.ReturnDelay = TimeSpan.FromSeconds(1);
        });

        await RunSeconds(6f);

        EntityUid first = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(spawn.Comp.Current, Is.Not.Null, "With no merchant playing, he is there.");
            first = spawn.Comp.Current!.Value;
            Assert.That(SEntMan.HasComponent<CFShopkeeperComponent>(first));
        });

        var session = await Server.AddDummySession();
        EntityUid merchant = default;
        await Server.WaitPost(() =>
        {
            merchant = Human();
            SEntMan.EnsureComponent<CFShopAccessComponent>(merchant);
            Server.PlayerMan.SetAttachedEntity(session, merchant);
        });

        await RunSeconds(10f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(first), "A merchant joined, so he took his leave.");
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, null));

        await RunSeconds(12f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(spawn.Comp.Current, Is.Not.Null, "The merchant left the game, so he came back.");
            Assert.That(spawn.Comp.Current, Is.Not.EqualTo(first));
            Assert.That(SEntMan.Deleted(spawn.Comp.Current!.Value), Is.False);
        });
    }

    [Test]
    public async Task HeLeavesInAPuffOfSmoke()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        Entity<CFShopkeeperComponent> keeper = default;
        await Server.WaitAssertion(() =>
        {
            keeper = Keeper();
            SEntMan.System<CFShopkeeperServerSystem>().StartLeaving(keeper);
            Assert.That(keeper.Comp.LeaveAt, Is.Not.Null);
        });

        await RunSeconds(3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(keeper.Owner), "He vanished after saying goodbye.");
        });
    }
}
