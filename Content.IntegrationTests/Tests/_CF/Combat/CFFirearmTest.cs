using System;
using Robust.Shared.Prototypes;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Firearms and reloading, on the real items.</summary>
[TestFixture]
[TestOf(typeof(CFReloadSystem))]
public sealed class CFFirearmTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);
    private static readonly string[] Guns = { "CFFlintlockPistol", "CFFlintlockMusket", "CFArquebus", "CFBlunderbuss", "CFHandCannon" };

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFirearmHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFDevMap _map = default!;

    private EntityUid SpawnHere(string id) => SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));

    private ItemSlot Slot(EntityUid gun)
    {
        SEntMan.System<ItemSlotsSystem>().TryGetSlot(gun, "projectiles", out var slot);
        return slot!;
    }

    private Entity<ActionComponent> Action(EntityUid hero, string id)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .First(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == id);
    }

    [Test]
    public async Task EveryFirearmIsAFirearmAndStartsLoaded()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var weapons = SEntMan.System<CFWeaponSystem>();
            foreach (var id in Guns)
            {
                var gun = SpawnHere(id);
                Assert.That(SEntMan.GetComponent<CFWeaponComponent>(gun).Group, Is.EqualTo(CFWeaponGroup.Firearm), id);
                Assert.That(weapons.TryStats(gun, out var stats), Is.True, id);
                Assert.That(stats.Ranged, Is.True, id);
                Assert.That(stats.Reload, Is.EqualTo(1), id);
                Assert.That(Slot(gun).HasItem, Is.True, id);
            }
        });
    }

    [Test]
    public async Task TraitsAreRead()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var weapons = SEntMan.System<CFWeaponSystem>();
            weapons.TryStats(SpawnHere("CFArquebus"), out var arquebus);
            weapons.TryStats(SpawnHere("CFBlunderbuss"), out var blunderbuss);
            weapons.TryStats(SpawnHere("CFFlintlockPistol"), out var pistol);
            Assert.That(arquebus.Traits.Kickback, Is.True);
            Assert.That(arquebus.Traits.Concussive, Is.True);
            Assert.That(arquebus.Traits.Fatal, Is.EqualTo(12));
            Assert.That(blunderbuss.Traits.Scatter, Is.EqualTo(10));
            Assert.That(pistol.Traits.Fatal, Is.EqualTo(8));
            Assert.That(pistol.Traits.Scatter, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ReloadTakesARoundFromTheOtherHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool empty = true, loaded = false, roundGone = false, noAmmo = true;
        await Server.WaitPost(() =>
        {
            var hero = SpawnHere("CFFirearmHero");
            var hands = SEntMan.System<SharedHandsSystem>();
            var reload = SEntMan.System<CFReloadSystem>();
            var slots = SEntMan.System<ItemSlotsSystem>();
            var gun = SpawnHere("CFFlintlockPistol");
            slots.TryEject(gun, "projectiles", null, out var ejected);
            SEntMan.DeleteEntity(ejected);
            hands.TryPickupAnyHand(hero, gun);

            empty = Slot(gun).HasItem;
            noAmmo = reload.TryReload(hero, free: true);

            var round = SpawnHere("CFFirearmRound");
            hands.TryPickupAnyHand(hero, round);
            loaded = reload.TryReload(hero, free: true);
            roundGone = Slot(gun).Item == round;
        });

        Assert.Multiple(() =>
        {
            Assert.That(empty, Is.False);
            Assert.That(noAmmo, Is.False, "Nothing to load with.");
            Assert.That(loaded, Is.True);
            Assert.That(roundGone, Is.True);
        });
    }

    [Test]
    public async Task AReloadCostsTheWeaponsReloadAndAFreeOneNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int paid = -1, free = -1, heavy = -1;
        bool freeLoaded = false, heavyLoaded = false;
        await Server.WaitPost(() =>
        {
            var hero = SpawnHere("CFFirearmHero");
            var reload = SEntMan.System<CFReloadSystem>();
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var gun = HoldEmpty(hero, "CFFlintlockPistol");

            var before = pool.Stamina;
            reload.TryReload(hero, free: false);
            paid = (int) Math.Round(before - pool.Stamina);

            Empty(gun);
            Hand(hero, "CFFirearmRound");
            before = pool.Stamina;
            reload.TryReload(hero, free: true);
            freeLoaded = Slot(gun).HasItem;
            free = (int) Math.Round(before - pool.Stamina);

            SEntMan.DeleteEntity(gun);
            var crossbow = HoldEmpty(hero, "CFHeavyCrossbow", "CFBolt");
            before = pool.Stamina;
            reload.TryReload(hero, free: false);
            heavy = (int) Math.Round(before - pool.Stamina);
            heavyLoaded = Slot(crossbow).HasItem;
        });

        Assert.Multiple(() =>
        {
            Assert.That(paid, Is.EqualTo(1), "A flintlock pistol's reload is 1.");
            Assert.That(freeLoaded, Is.True);
            Assert.That(free, Is.Zero, "A reload inside another action is free.");
            Assert.That(heavyLoaded, Is.True);
            Assert.That(heavy, Is.EqualTo(2), "A heavy crossbow's reload is 2.");
        });
    }

    [Test]
    public async Task UseInHandLoadsAnEmptyCrossbowAndStockInsertIsRefused()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool stockInsert = true, used = false, clicked = false;
        int spent = -1;
        await Server.WaitPost(() =>
        {
            var hero = SpawnHere("CFFirearmHero");
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var crossbow = HoldEmpty(hero, "CFCrossbow", "CFBolt");
            var bolt = SpawnHere("CFBolt");

            stockInsert = SEntMan.System<ItemSlotsSystem>().TryInsert(crossbow, Slot(crossbow), bolt, hero);

            var before = pool.Stamina;
            interaction.UseInHandInteraction(hero, crossbow, checkUseDelay: false);
            used = Slot(crossbow).HasItem;
            spent = (int) Math.Round(before - pool.Stamina);

            Empty(crossbow);
            var another = Hand(hero, "CFBolt");
            interaction.InteractUsing(hero, another, crossbow, SEntMan.GetComponent<TransformComponent>(crossbow).Coordinates);
            clicked = Slot(crossbow).Item == another;
        });

        Assert.Multiple(() =>
        {
            Assert.That(stockInsert, Is.False, "A player's own insert would load it for free.");
            Assert.That(used, Is.True, "Z loads it from the bolt in the other hand.");
            Assert.That(spent, Is.EqualTo(1), "A crossbow's reload is 1 action.");
            Assert.That(clicked, Is.True, "Clicking it with a bolt loads that bolt.");
        });
    }

    [Test]
    public async Task ABowNocksItsNextArrowByItself()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid bow = default, hero = default;
        float before = 0;
        await Server.WaitPost(() =>
        {
            hero = SpawnHere("CFFirearmHero");
            bow = HoldEmpty(hero, "CFLongbow", "CFArrow");
            before = SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina;
            SEntMan.System<CFReloadSystem>().ScheduleNock(bow, hero);
        });

        await Pair.RunTicksSync(10);

        bool nocked = false;
        float after = 0;
        await Server.WaitPost(() =>
        {
            nocked = Slot(bow).HasItem;
            after = SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina;
        });

        Assert.Multiple(() =>
        {
            Assert.That(nocked, Is.True, "The arrow in the other hand went on the bow.");
            Assert.That(after, Is.GreaterThanOrEqualTo(before), "Nocking a bow is free.");
        });
    }

    /// <summary>Puts the weapon in the hero's hand with nothing loaded, and a round of <paramref name="round"/> in the other.</summary>
    private EntityUid HoldEmpty(EntityUid hero, string id, string round = "CFFirearmRound")
    {
        var gun = SpawnHere(id);
        Empty(gun);
        SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, gun);
        Hand(hero, round);
        return gun;
    }

    private EntityUid Hand(EntityUid hero, string id)
    {
        var item = SpawnHere(id);
        SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item);
        return item;
    }

    private void Empty(EntityUid gun)
    {
        if (SEntMan.System<ItemSlotsSystem>().TryEject(gun, "projectiles", null, out var ejected))
            SEntMan.DeleteEntity(ejected);
    }

    [Test]
    public async Task GunslingersAreExpertWithFirearms()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFProficiencyRank plain = default, trained = default;
        await Server.WaitPost(() =>
        {
            var weapons = SEntMan.System<CFWeaponSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var hero = SpawnHere("CFFirearmHero");
            var gun = SpawnHere("CFFlintlockPistol");
            weapons.TryStats(gun, out var stats);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            plain = weapons.Rank(combat, stats);
            var feature = Server.ProtoMan.Index(new ProtoId<CFClassPrototype>("Gunslinger")).Features.First(f => f.Name == "Slinger's Precision");
            features.Apply(hero, feature.Grants, "feature");
            trained = weapons.Rank(combat, stats);
        });

        Assert.Multiple(() =>
        {
            Assert.That(plain, Is.Not.EqualTo(CFProficiencyRank.Expert));
            Assert.That(trained, Is.EqualTo(CFProficiencyRank.Expert));
        });
    }

    [Test]
    public async Task EveryWayCanBeApplied()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var granted = false;
        await Server.WaitPost(() =>
        {
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            foreach (var choice in Server.ProtoMan.EnumeratePrototypes<CFClassChoicePrototype>().Where(c => c.Class.Id == "Gunslinger"))
            {
                features.Apply(SpawnHere("CFFirearmHero"), choice.Grants, choice.ID);
            }

            var hero = SpawnHere("CFFirearmHero");
            features.Apply(hero, Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>("WaySniper")).Grants, "sniper");
            granted = Action(hero, "CFActCoveredReload") != default;
        });

        Assert.That(granted, Is.True);
    }
}
