#nullable enable

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Items;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Terrain;
using Content.Shared.Clothing.Components;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>
/// The magic items under <c>MagicItems/</c>: what one gives starts as it goes on and ends as it comes off, the bags
/// weigh what they weigh, the beads burst where they land, and every item has its art, its price and its actions.
/// </summary>
[TestFixture]
public sealed class CFMagicItemsTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFMagicItemsTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 50
    currentHp: 40
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool

- type: entity
  parent: CFMobBoar
  id: CFMagicItemsTestBoar
  components:
  - type: CFCombatant
    level: 1
    maxHp: 200
    currentHp: 200
    thinkingTimer: 0

# Fails every save as badly as can be, and cannot be missed.
- type: entity
  parent: CFMobBoar
  id: CFMagicItemsTestVictim
  components:
  - type: CFCombatant
    level: 1
    armorClass: -40
    maxHp: 500
    currentHp: 500
    thinkingTimer: 0
    printedFortitude: -60
    printedReflex: -60
    printedWill: -60

- type: entity
  parent: CFBaseMagicItem
  id: CFMagicItemsTestWeight
  components:
  - type: Item
    size: Tiny
  - type: CFBulk
    bulk: 1

- type: entity
  parent: CFBaseMagicItem
  id: CFMagicItemsTestBelt
  components:
  - type: Clothing
    slots: [ belt ]
  - type: CFWornMagic
    hitPoints: 6
    ignoresTerrain: [ Plants ]
    bonuses:
    - { stat: SkillChecks, skill: Athletics, value: 2 }
    - { stat: ArmorClass, value: 1 }
    - { stat: BulkLimit, value: 3 }
    resistances:
    - damageType: Fire
      amount: 5
    actions:
    - CFActJanglingDash
";

    private CFDevMap _map = default!;

    private async Task Load()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().SetPaused(_map.MapId, false));
    }

    private EntityUid Put(string prototype, int x = 0)
    {
        return SEntMan.SpawnAttachedTo(prototype, _map.Local(x, 0));
    }

    private bool Knows(EntityUid mob, string action)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(mob)
            .Any(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action);
    }

    [Test]
    public async Task AWornItemWorksWhileItIsWornAndNotInAHand()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var hero = Put("CFMagicItemsTestHero");
            var belt = Put("CFMagicItemsTestBelt");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, belt, checkActionBlocker: false));
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.Zero, "in the hand it does nothing");
            Assert.That(Knows(hero, "CFActJanglingDash"), Is.False);

            // On and off again and again: nothing adds up, and no Hit Points come of it.
            for (var i = 0; i < 3; i++)
            {
                Assert.That(inventory.TryEquip(hero, belt, "belt", silent: true, force: true));
                Assert.That(bonuses.TotalOfType(hero, CFBonusStat.ArmorClass, CFBonusType.Item), Is.EqualTo(1));
                Assert.That(bonuses.Total(hero, CFBonusStat.BulkLimit), Is.EqualTo(3));
                Assert.That(combat.MaxHp, Is.EqualTo(56));
                Assert.That(combat.CurrentHp, Is.EqualTo(46));
                Assert.That(bonuses.ModifyDamage(hero, "Fire", 12), Is.EqualTo(7));
                Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).GearIgnores, Does.Contain(CFTerrainCause.Plants));
                Assert.That(Knows(hero, "CFActJanglingDash"));

                Assert.That(inventory.TryUnequip(hero, "belt", silent: true, force: true));
                Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.Zero);
                Assert.That(combat.MaxHp, Is.EqualTo(50));
                Assert.That(combat.CurrentHp, Is.EqualTo(40));
                Assert.That(bonuses.ModifyDamage(hero, "Fire", 12), Is.EqualTo(12));
                Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).GearIgnores, Is.Empty);
                Assert.That(Knows(hero, "CFActJanglingDash"), Is.False);
            }

            // Taking it off a badly hurt wearer leaves 1 Hit Point.
            inventory.TryEquip(hero, belt, "belt", silent: true, force: true);
            combat.CurrentHp = 3;
            inventory.TryUnequip(hero, "belt", silent: true, force: true);
            Assert.That(combat.CurrentHp, Is.EqualTo(1));

            // An item that goes away takes what it gave with it.
            inventory.TryEquip(hero, belt, "belt", silent: true, force: true);
            SEntMan.DeleteEntity(belt);
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.Zero);
            Assert.That(combat.MaxHp, Is.EqualTo(50));
        });
    }

    [Test]
    public async Task AHeldItemWorksInHandAndADailyActionStaysSpentWithIt()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var hero = Put("CFMagicItemsTestHero");
            var pouch = Put("CFCloudPouch");
            Assert.That(hands.TryPickupAnyHand(hero, pouch, checkActionBlocker: false));
            Assert.That(Knows(hero, "CFActDisperseCloud"));
            Assert.That(hands.TryDrop(hero, pouch, checkActionBlocker: false));
            Assert.That(Knows(hero, "CFActDisperseCloud"), Is.False);

            var bracelet = Put("CFBraceletOfDashing");
            Assert.That(inventory.TryEquip(hero, bracelet, "gloves", silent: true, force: true));
            var dash = actions.GetActions(hero)
                .Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActJanglingDash");
            actions.PerformAction(hero, dash);
            Assert.That(bonuses.Total(hero, CFBonusStat.Speed), Is.EqualTo(10));

            // Handing it over does not make it ready again.
            inventory.TryUnequip(hero, "gloves", silent: true, force: true);
            var other = Put("CFMagicItemsTestHero", 1);
            Assert.That(inventory.TryEquip(other, bracelet, "gloves", silent: true, force: true));
            var attempt = new ActionAttemptEvent(other, null);
            SEntMan.EventBus.RaiseLocalEvent(dash, ref attempt);
            Assert.That(attempt.Cancelled);

            // Whoever wears it as they sleep has it ready in the morning.
            SEntMan.System<CFDailyUseSystem>().Restore(other);
            attempt = new ActionAttemptEvent(other, null);
            SEntMan.EventBus.RaiseLocalEvent(dash, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);
        });
    }

    [Test]
    public async Task ASpaciousPouchNeverGetsHeavierAndHasALimit()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            var hero = Put("CFMagicItemsTestHero");
            var pouch = Put("CFSpaciousPouchI");
            SEntMan.System<InventorySystem>().TryEquip(hero, pouch, "back", silent: true, force: true);
            var before = encumbrance.CarriedTenths(hero);
            var inside = containers.GetContainer(pouch, StorageComponent.ContainerId);

            for (var i = 0; i < 25; i++)
            {
                Assert.That(containers.Insert(Put("CFMagicItemsTestWeight"), inside), $"Bulk {i + 1} fits");
            }

            Assert.That(encumbrance.CarriedTenths(hero), Is.EqualTo(before));
            Assert.That(containers.CanInsert(Put("CFMagicItemsTestWeight"), inside), Is.False, "26 Bulk is too much");

            var other = Put("CFSpaciousPouchII");
            Assert.That(containers.CanInsert(pouch, containers.GetContainer(other, StorageComponent.ContainerId)), Is.False,
                "no such space goes in another");
        });
    }

    [Test]
    public async Task ABeadBurstsWhereItLandsAndTheNecklaceIsGoneWithItsLast()
    {
        await Load();
        EntityUid hero = default, boar = default, bead = default, necklace = default;
        await Server.WaitAssertion(() =>
        {
            hero = Put("CFMagicItemsTestHero");
            boar = Put("CFMagicItemsTestVictim", 3);
            necklace = Put("CFNecklaceOfFireballs");
            var beads = SEntMan.GetComponent<StorageComponent>(necklace).Container.ContainedEntities.ToList();
            Assert.That(beads, Is.Not.Empty);
            var hands = SEntMan.System<SharedHandsSystem>();
            foreach (var each in beads)
            {
                Assert.That(SEntMan.EntityExists(necklace));
                bead = each;
                Assert.That(SEntMan.System<SharedContainerSystem>().Remove(each, SEntMan.GetComponent<StorageComponent>(necklace).Container));
            }

            Assert.That(hands.TryPickupAnyHand(hero, bead, checkActionBlocker: false));
            Assert.That(hands.TryDrop(hero, bead, checkActionBlocker: false));
            Assert.That(SEntMan.GetComponent<CFThrownBlastComponent>(bead).Spent, Is.False, "putting it down is safe");
            SEntMan.System<ThrowingSystem>().TryThrow(bead, _map.Local(2, 0), 10f, hero);
        });
        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(necklace), Is.False);
            Assert.That(SEntMan.EntityExists(bead), Is.False);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(boar).CurrentHp, Is.LessThan(500));
        });
    }

    [Test]
    public async Task TheRodStaysPutUntilItIsTakenAndTheCoinDoesAsItIsTold()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var hero = Put("CFMagicItemsTestHero");
            var rod = Put("CFImmovableRod");
            Assert.That(hands.TryPickupAnyHand(hero, rod, checkActionBlocker: false));
            hands.TryUseItemInHand(hero);
            var comp = SEntMan.GetComponent<CFImmovableRodComponent>(rod);
            Assert.That(comp.Locked);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(rod).BodyType, Is.EqualTo(BodyType.Static));
            Assert.That(SEntMan.GetComponent<FixturesComponent>(rod).Fixtures.ContainsKey("cf-immovable"));
            var press = new InteractHandEvent(hero, rod);
            SEntMan.EventBus.RaiseLocalEvent(rod, press);
            Assert.That(hands.IsHolding(hero, rod), "a press frees it");
            Assert.That(comp.Locked, Is.False);
            Assert.That(SEntMan.GetComponent<FixturesComponent>(rod).Fixtures.ContainsKey("cf-immovable"), Is.False);

            var toys = SEntMan.System<CFMagicToySystem>();
            var coin = new CFTrickCoinComponent { Side = CFCoinSide.Heads };
            Assert.That(Enumerable.Range(0, 20).All(_ => toys.Lands(coin)));
            coin.Side = CFCoinSide.Tails;
            Assert.That(Enumerable.Range(0, 20).Any(_ => toys.Lands(coin)), Is.False);
        });
    }

    /// <summary>What an item's action does to an enemy it cannot fail against. The least is without a critical: a natural 1 or 20 moves the result a step.</summary>
    [TestCase("CFRingOfTheRam", "CFActRingOfTheRam", 2, 6, 72)]
    [TestCase("CFRingOfTheRam", "CFActRingOfTheRam", 3, 6, 72)]
    [TestCase("CFDecanterOfEndlessWater", "CFActGeyser", 2, 3, 36)]
    [TestCase("CFLionsShield", "CFActLionsBite", 1, 2, 30)]
    public async Task AnItemsActionHurtsAnEnemy(string item, string id, int distance, int least, int most)
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var (hero, action) = Give(item, id);
            var victim = Put("CFMagicItemsTestVictim", distance);
            if (SEntMan.TryGetComponent(action, out CFModeChoiceComponent? mode))
                mode.Chosen = 3;
            if (SEntMan.TryGetComponent(SEntMan.System<SharedHandsSystem>().GetActiveItem(hero), out CFShieldComponent? shield))
                shield.Raised = true;

            SEntMan.System<SharedActionsSystem>().PerformAction(hero, action, new CFActivityTargetEvent { Target = victim });
            Assert.That(500 - SEntMan.GetComponent<CFCombatantComponent>(victim).CurrentHp, Is.InRange(least, most));
        });
    }

    [TestCase("CFDemonMask", "CFActLeeringMask", CFConditionKind.Frightened)]
    [TestCase("CFDemonMaskGreater", "CFActLeeringMaskGreater", CFConditionKind.Frightened)]
    [TestCase("CFMaestrosLuteLesser", "CFActCharmingPerformanceLesser", CFConditionKind.Charmed)]
    public async Task AnItemsActionLeavesACondition(string item, string id, CFConditionKind condition)
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var (hero, action) = Give(item, id);
            var victim = Put("CFMagicItemsTestVictim", 2);
            var actions = SEntMan.System<SharedActionsSystem>();
            if (SEntMan.HasComponent<CFAreaEffectComponent>(action))
                actions.PerformAction(hero, action);
            else
                actions.PerformAction(hero, action, new CFActivityTargetEvent { Target = victim });

            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(condition == CFConditionKind.Charmed ? conditions.IsCharmedAgainst(victim, hero) : conditions.Has(victim, condition));
        });
    }

    [Test]
    public async Task TheSerpentDaggerWetsItsOwnBladeAndGlovesHealAFriend()
    {
        await Load();
        EntityUid knife = default;
        await Server.WaitAssertion(() =>
        {
            var actions = SEntMan.System<SharedActionsSystem>();
            var (holder, drip) = Give("CFSerpentDagger", "CFActDripPoison");
            actions.PerformAction(holder, drip);
            var dagger = SEntMan.System<SharedHandsSystem>().GetActiveItem(holder);
            Assert.That(SEntMan.GetComponent<CFWeaponCoatingComponent>(dagger!.Value).Affliction.Id, Is.EqualTo("SerpentDaggerVenom"));

            var (healer, touch) = Give("CFHealersGloves", "CFActHealersTouch");
            var hurt = SEntMan.GetComponent<CFCombatantComponent>(healer);
            hurt.CurrentHp = 10;
            actions.PerformAction(healer, touch, new CFActivityTargetEvent { Target = healer });
            Assert.That(hurt.CurrentHp, Is.InRange(19, 29));

            var (thrower, pluck) = Give("CFNecklaceOfKnives", "CFActPluckKnife");
            var hands = SEntMan.System<SharedHandsSystem>();
            actions.PerformAction(thrower, pluck);
            knife = hands.EnumerateHeld(thrower).Single();
            hands.TryDrop(thrower, knife, checkActionBlocker: false);

            var (cook, unwrap) = Give("CFKnapsackOfHalflingkind", "CFActBerryTart");
            actions.PerformAction(cook, unwrap);
            Assert.That(SEntMan.System<SharedHandsSystem>().EnumerateHeld(cook)
                .Any(h => SEntMan.GetComponent<MetaDataComponent>(h).EntityPrototype?.ID == "CFBerryTart"));
        });
        Assert.That(SEntMan.EntityExists(knife));
        await Pair.RunSeconds(7);
        Assert.That(SEntMan.EntityExists(knife), Is.False, "a plucked knife fades once it is let go");
    }

    /// <summary>A new hero with the item worn or in hand, and its action.</summary>
    private (EntityUid Hero, Entity<Content.Shared.Actions.Components.ActionComponent> Action) Give(string prototype, string id)
    {
        var hero = Put("CFMagicItemsTestHero");
        var item = Put(prototype);
        if (SEntMan.GetComponent<CFWornMagicComponent>(item).Held)
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false));
        }
        else
        {
            var inventory = SEntMan.System<InventorySystem>();
            var slots = new[] { "gloves", "mask", "eyes", "head", "neck", "back", "belt", "shoes" };
            Assert.That(slots.Any(slot => inventory.TryEquip(hero, item, slot, silent: true)), $"{prototype} goes on");
        }

        return (hero, SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id));
    }

    [Test]
    public async Task ACampfireUnfoldsAndAFigurineFightsForItsOwner()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var hero = Put("CFMagicItemsTestHero");
            var figurine = Put("CFFigurineOnyxDog");
            hands.TryPickupAnyHand(hero, figurine, checkActionBlocker: false);
            actions.PerformAction(hero, actions.GetActions(hero)
                .Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActFigurineOnyxDog"));
            Assert.That(Count("CFSummonedOnyxDog"), Is.EqualTo(1));
            hands.TryDrop(hero, figurine, checkActionBlocker: false);
        });
        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var hero = Put("CFMagicItemsTestHero");
            hands.TryPickupAnyHand(hero, Put("CFMarvelousMiniatureCampfire"), checkActionBlocker: false);
            hands.TryUseItemInHand(hero);
            Assert.That(Count("CFBonfireLit"), Is.EqualTo(1));
        });
    }

    private int Count(string prototype)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                count++;
        }

        return count;
    }

    /// <summary>Every item made from the magic item base, and the shields and dagger with powers of their own.</summary>
    private static List<EntityPrototype> Items(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && !p.ID.Contains("Test")
                && (prototypes.EnumerateAllParents<EntityPrototype>(p.ID).Any(parent => parent.id == "CFBaseMagicItem")
                    || p.Components.ContainsKey("CFWornMagic") && !p.Components.ContainsKey("CFDraught")))
            .ToList();
    }

    [Test]
    public async Task EveryMagicItemHasItsNumbersAndItsActions()
    {
        var problems = new List<string>();
        var count = 0;
        await Server.WaitPost(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();
            var loot = SEntMan.System<EntityTableSystem>().ListSpawns(SProtoMan.Index<EntityTablePrototype>("CFLootMagicItems").Table)
                .Select(entry => entry.spawn.Id).ToHashSet();
            foreach (var item in Items(SProtoMan))
            {
                count++;
                if (!item.TryComp<CFItemComponent>(out var level, factory) || level.Level is < 1 or > 10)
                    problems.Add($"{item.ID} has no level");

                // A tart is what a knapsack makes and a bead comes on its necklace: neither is worth anything alone.
                if (item.ID is "CFBerryTart" or "CFMarvelousChestKey" || item.ID.StartsWith("CFFireballBead"))
                    continue;

                if (!item.TryComp<CFItemPriceComponent>(out _, factory))
                    problems.Add($"{item.ID} has no price");
                if (!loot.Contains(item.ID))
                    problems.Add($"{item.ID} is in no treasure");
                if (!item.TryComp<CFWornMagicComponent>(out var magic, factory))
                    continue;

                if (!magic.Held && !item.TryComp<ClothingComponent>(out _, factory))
                    problems.Add($"{item.ID} cannot be worn");
                foreach (var action in magic.Actions)
                {
                    if (!SProtoMan.HasIndex(action))
                        problems.Add($"{item.ID}: no {action}");
                }
            }
        });
        Assert.That(count, Is.GreaterThan(70));
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    [Test]
    public async Task EveryMagicItemHasItsArt()
    {
        var problems = new List<string>();
        await Client.WaitPost(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            var factory = Client.ResolveDependency<IComponentFactory>();
            var shown = Items(CProtoMan).Select(p => p.ID).ToList();
            foreach (var id in shown.ToList())
            {
                if (CProtoMan.Index(id).TryComp<CFWornMagicComponent>(out var magic, factory))
                    shown.AddRange(magic.Actions.Select(a => a.Id));
            }

            foreach (var id in shown.Distinct())
            {
                var uid = CEntMan.Spawn(id, MapCoordinates.Nullspace);
                if (!CEntMan.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.AllLayers.Any())
                {
                    problems.Add($"{id} has no sprite");
                    continue;
                }

                foreach (var layer in sprite.AllLayers)
                {
                    if (layer.RsiState.IsValid && layer.ActualRsi?.TryGetState(layer.RsiState, out _) != true)
                        problems.Add($"{id}: no state {layer.RsiState}");
                }

                if (CEntMan.TryGetComponent(uid, out ClothingComponent? clothing) && clothing.RsiPath is { } path
                    && !cache.TryGetResource<RSIResource>("/Textures/" + path, out _))
                {
                    problems.Add($"{id}: no {path}");
                }

                foreach (var (slot, layers) in clothing?.ClothingVisuals ?? new())
                {
                    foreach (var layer in layers)
                    {
                        if (layer.State is { } state
                            && (!cache.TryGetResource<RSIResource>("/Textures/" + (layer.RsiPath ?? clothing!.RsiPath), out var rsi)
                                || !rsi.RSI.TryGetState(state, out _)))
                        {
                            problems.Add($"{id}: worn on {slot}, no state {state}");
                        }
                    }
                }

                CEntMan.DeleteEntity(uid);
            }
        });
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }
}
