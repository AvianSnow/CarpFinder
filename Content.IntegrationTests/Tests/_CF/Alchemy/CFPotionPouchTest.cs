using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Shop;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>
/// Potion pouches: four sizes that hold potions and elixirs alone, fit in a pocket beside the wallet, and cost more the
/// more they hold. The round pouch, the quiver and the bolt case keep holding their ammunition on their new sprites.
/// </summary>
[TestFixture]
public sealed class CFPotionPouchTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 1);

    private static readonly (string Id, int Slots)[] Pouches =
    {
        ("CFPotionPouchTiny", 4),
        ("CFPotionPouchSmall", 6),
        ("CFPotionPouchMedium", 8),
        ("CFPotionPouchLarge", 10),
    };

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;

    private EntityUid SpawnHere(string id)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
    }

    private SharedStorageSystem Storage => SEntMan.System<SharedStorageSystem>();

    private bool Put(EntityUid pouch, string id)
    {
        var item = SpawnHere(id);
        var put = Storage.Insert(pouch, item, out _, playSound: false);
        if (!put)
            SEntMan.DeleteEntity(item);
        return put;
    }

    [Test]
    public async Task EachSizeHoldsItsCountOfPotionsAndNothingElse()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var held = new Dictionary<string, int>();
        var refused = new List<string>();

        await Server.WaitAssertion(() =>
        {
            foreach (var (id, _) in Pouches)
            {
                var pouch = SpawnHere(id);
                var count = 0;
                while (count < 20 && Put(pouch, "CFHealingPotionMinor"))
                    count++;
                held[id] = count;
            }

            var tiny = SpawnHere("CFPotionPouchTiny");
            foreach (var other in new[] { "CFElixirOfLifeMinor", "CFInvisibilityPotion" })
            {
                if (!Put(tiny, other))
                    refused.Add(other);
            }

            foreach (var other in new[] { "CFAlchemistsFireLesser", "CFLeshyFruit", "CFCopperCoin1", "CFArrow" })
            {
                if (Put(SpawnHere("CFPotionPouchLarge"), other))
                    refused.Add("took " + other);
            }
        });

        Assert.Multiple(() =>
        {
            foreach (var (id, slots) in Pouches)
            {
                Assert.That(held[id], Is.EqualTo(slots), $"{id} holds {slots} healing potions.");
            }

            Assert.That(refused, Is.Empty, "Elixirs and other potions go in; a bomb, fruit, a coin and an arrow do not.");
        });
    }

    [Test]
    public async Task APouchGoesInThePocketBesideTheWalletAndBiggerCostsMore()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var inPocket = false;
        var walletInPocket = false;
        var prices = new List<int>();

        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var hero = SpawnHere("MobHuman");
            inventory.TryEquip(hero, SpawnHere("CFClothingCommonOutfit"), "jumpsuit", silent: true, force: true);
            walletInPocket = inventory.TryEquip(hero, SpawnHere("CFWallet"), "pocket1", silent: true);
            inPocket = inventory.TryEquip(hero, SpawnHere("CFPotionPouchLarge"), "pocket2", silent: true);

            // What the lobby shop charges for each pouch's loadout.
            foreach (var (id, _) in Pouches)
            {
                var loadout = Server.ProtoMan.Index(new ProtoId<LoadoutPrototype>("CFLoadout" + id["CF".Length..]));
                prices.Add(CFCoins.LoadoutPrice(Server.ProtoMan, loadout));
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(walletInPocket, Is.True, "The wallet goes in one pocket.");
            Assert.That(inPocket, Is.True, "Even the largest pouch fits in the other.");
            Assert.That(prices, Is.Ordered.Ascending, "A pouch that holds more costs more.");
            Assert.That(prices, Has.All.GreaterThan(0), "Each pouch is for sale.");
        });
    }

    [Test]
    public async Task ThePouchAndQuiverStillHoldTheirAmmunition()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var rounds = 0;
        var arrows = 0;
        var bolts = 0;

        await Server.WaitAssertion(() =>
        {
            rounds = SEntMan.GetComponent<StorageComponent>(SpawnHere("CFFirearmRoundPouchFilled")).Container.ContainedEntities.Count;
            arrows = SEntMan.GetComponent<StorageComponent>(SpawnHere("CFQuiverFilled")).Container.ContainedEntities.Count;
            bolts = SEntMan.GetComponent<StorageComponent>(SpawnHere("CFBoltCaseFilled")).Container.ContainedEntities.Count;
        });

        Assert.Multiple(() =>
        {
            Assert.That(rounds, Is.EqualTo(10), "The round pouch is filled with ten rounds.");
            Assert.That(arrows, Is.EqualTo(15), "The quiver is filled with fifteen arrows.");
            Assert.That(bolts, Is.EqualTo(10), "The bolt case is filled with ten bolts.");
        });
    }
}
