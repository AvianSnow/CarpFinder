using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Traits;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>
/// The four sizes of potion pouch carry drinks and bombs and fit in a pocket beside the wallet.
/// The round pouch, the quiver and the bolt case keep holding their ammunition on their new sprites.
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
    public async Task EachSizeHoldsItsAdvertisedCountOfMixedVials()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var held = new Dictionary<string, int>();
        var vials = new[] { "CFHealingPotionMinor", "CFElixirOfLifeMinor", "CFAlchemistsFireLesser", "CFVersatileVialHealing" };

        await Server.WaitPost(() =>
        {
            foreach (var (id, _) in Pouches)
            {
                var pouch = SpawnHere(id);
                var count = 0;
                while (count < 20 && Put(pouch, vials[count % vials.Length]))
                    count++;
                held[id] = count;
            }
        });

        foreach (var (id, slots) in Pouches)
            Assert.That(held[id], Is.EqualTo(slots), $"{id} holds {slots} mixed vials.");
    }

    [Test]
    public async Task PouchesAcceptAllPotionsElixirsAndBombsButRejectOtherItems()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var refused = new List<string>();
        var accepted = new List<string>();
        await Server.WaitPost(() =>
        {
            // Check the rules traits independently of the storage tags, including every Quick Vial variant.
            foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.ID.StartsWith("CF") ||
                    !proto.TryComp<ItemComponent>(out _, SEntMan.ComponentFactory) ||
                    !proto.TryComp<CFTraitComponent>(out var traits, SEntMan.ComponentFactory))
                    continue;

                if ((traits.HasTrait("Potion") || traits.HasTrait("Elixir") || traits.HasTrait("Bomb")) &&
                    !Put(SpawnHere("CFPotionPouchTiny"), proto.ID))
                    refused.Add(proto.ID);
            }

            foreach (var other in new[] { "CFLeshyFruit", "CFGiantCentipedeVenom", "CFCopperCoin1", "CFArrow" })
            {
                if (Put(SpawnHere("CFPotionPouchLarge"), other))
                    accepted.Add(other);
            }
        });

        Assert.That(refused, Is.Empty, "Pouches should accept every potion, elixir and bomb.");
        Assert.That(accepted, Is.Empty, "Food, weapon coatings, coins and ammunition stay out.");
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
