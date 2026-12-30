using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Alchemy;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Locks;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lock;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>Potions that go on working once drunk (CFDraughtSystem), and oils on items and skin (CFOilSystem).</summary>
[TestFixture]
[TestOf(typeof(CFDraughtSystem))]
[TestOf(typeof(CFOilSystem))]
public sealed class CFDraughtTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFDraughtTestHero
  components:
  - type: CFCombatant
    level: 5
    armorClass: 10
    maxHp: 500
    currentHp: 500
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool

- type: entity
  parent: CFDraughtTestHero
  id: CFDraughtTestStrong
  components:
  - type: CFCombatant
    printedWill: 100
    printedFortitude: 100

- type: entity
  parent: CFDraughtTestHero
  id: CFDraughtTestWeak
  components:
  - type: CFCombatant
    printedWill: -100
    printedFortitude: -100

- type: entity
  parent: [ CFLockSimple, BaseItem ]
  id: CFDraughtTestLock

- type: cfAffliction
  id: CFDraughtTestPoison
  traits: [ Poison ]
  defense: Fortitude
  dc: 15
  maxSeconds: 600
  stages:
  - seconds: 600
  - seconds: 600
  - seconds: 600
";

    private CFDevMap _map = default!;

    private T Sys<T>() where T : IEntitySystem => SEntMan.System<T>();
    private T Get<T>(EntityUid uid) where T : IComponent => SEntMan.GetComponent<T>(uid);
    private bool Carries<T>(EntityUid uid) where T : IComponent => SEntMan.HasComponent<T>(uid);
    private int Hp(EntityUid uid) => Get<CFCombatantComponent>(uid).CurrentHp;
    private CFDraughtSystem Draughts => Sys<CFDraughtSystem>();
    private CFOilSystem Oils => Sys<CFOilSystem>();
    private EntityUid Spawn(string id, int x = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));

    private Task Seconds(float seconds) =>
        Pair.RunTicksSync((int) (Server.ResolveDependency<IGameTiming>().TickRate * seconds));

    private void Drink(EntityUid drinker, string id)
    {
        var bottle = Spawn(id);
        Sys<CFAlchemicalItemSystem>().Inject((bottle, Get<CFAlchemicalItemComponent>(bottle)), drinker);
    }

    private bool Oil(EntityUid user, string id, EntityUid? on, int kind = 0)
    {
        // Plenty of actions, so that only the oil's own rules can refuse it.
        Get<CFActionPoolComponent>(user).Stamina = 3f;
        var bottle = Spawn(id);
        var oil = Get<CFOilComponent>(bottle);
        oil.Kind = kind;
        return Oils.TryApply(user, (bottle, oil), on);
    }

    private bool Knows(EntityUid mob, string action) => ActionOf(mob, action) != null;

    private EntityUid? ActionOf(EntityUid mob, string action)
    {
        foreach (var known in Sys<SharedActionsSystem>().GetActions(mob))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(known).EntityPrototype?.ID == action)
                return known;
        }

        return null;
    }

    private void Use(EntityUid mob, string action)
    {
        var known = ActionOf(mob, action);
        Assert.That(known, Is.Not.Null, action);
        Sys<SharedActionsSystem>().PerformAction(mob, (known!.Value, Get<Content.Shared.Actions.Components.ActionComponent>(known.Value)), predicted: false);
    }

    [Test]
    public async Task EveryDraughtBeginsAndEndsCleanly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var ids = Server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.TryComp<CFDraughtComponent>(out _, SEntMan.ComponentFactory))
                .Select(p => p.ID).ToList();
            Assert.That(ids, Has.Count.GreaterThan(25));
            var hero = Spawn("CFDraughtTestHero");
            var before = Sys<SharedActionsSystem>().GetActions(hero).Count();
            Assert.Multiple(() =>
            {
                foreach (var id in ids)
                {
                    var draught = Draughts.Give(hero, id);
                    Assert.That(draught, Is.Not.Null, id);
                    var magic = Get<CFWornMagicComponent>(draught!.Value);
                    Assert.That(magic.Wearer, Is.EqualTo(hero), id);
                    foreach (var action in magic.Actions)
                    {
                        Assert.That(Knows(hero, action), $"{id} gives {action}.");
                    }

                    Draughts.End(draught.Value);
                    SEntMan.DeleteEntity(draught.Value);
                    Assert.That(Sys<SharedActionsSystem>().GetActions(hero).Count(), Is.EqualTo(before), $"{id} takes its actions back.");
                    Assert.That(Carries<CFRetaliationComponent>(hero) || Carries<CFImmovableComponent>(hero) || Carries<CFTruthfulComponent>(hero)
                                || Carries<CFLifeBoostComponent>(hero), Is.False, $"{id} takes its components back.");
                }
            });
        });
    }

    [Test]
    public async Task OakSkinResistsBluntBlowsAndBurnsMore()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var foe = Spawn("CFDraughtTestHero", 1);
            Drink(hero, "CFOakPotion");
            var effects = Sys<CFEffectSystem>();
            effects.DealDamage(foe, hero, 10, "Bludgeoning", critical: false);
            Assert.That(Hp(hero), Is.EqualTo(492));
            effects.DealDamage(foe, hero, 10, "Fire", critical: false);
            Assert.That(Hp(hero), Is.EqualTo(479));

            Use(hero, "CFActShedBark");
            effects.DealDamage(foe, hero, 10, "Bludgeoning", critical: false);
            Assert.That(Hp(hero), Is.EqualTo(469), "Shed Bark ends the potion.");
        });
    }

    [Test]
    public async Task ShrinkingMakesTinyAndGoesBack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var combat = Get<CFCombatantComponent>(hero);
            Assert.That(combat.Size, Is.EqualTo(CFSize.Medium));
            Drink(hero, "CFShrinkingPotion");
            Assert.That(combat.Size, Is.EqualTo(CFSize.Tiny));

            // The second takes the first's place and still remembers the real size.
            Drink(hero, "CFShrinkingPotionGreater");
            Assert.That(combat.Size, Is.EqualTo(CFSize.Tiny));
            Use(hero, "CFActGrowBack");
            Assert.That(combat.Size, Is.EqualTo(CFSize.Medium));
            Assert.That(Get<CFBodySizeComponent>(hero).Height, Is.EqualTo(1f).Within(0.01f));
        });
    }

    [Test]
    public async Task ADraughtRunsOut()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var hero = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn("CFDraughtTestHero");
            Drink(hero, "CFPotionOfSwimming");
            Drink(hero, "CFSureStepPotion");
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearSwims);
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearFeatherStep);
            Get<CFDraughtComponent>(Draughts.Find(hero, "CFDraughtSwimming")!.Value).Until = Server.ResolveDependency<IGameTiming>().CurTime;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Draughts.Find(hero, "CFDraughtSwimming"), Is.Null);
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearSwims, Is.False);
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearFeatherStep, "The other potion goes on.");
        });
    }

    [Test]
    public async Task FlyingPotionLiftsTheDrinkerAndNotTheFeeder()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            Drink(hero, "CFPotionOfFlying");
            Assert.That(Sys<CFCreatureFlightSystem>().CanFly(hero));

            var feeder = Spawn("CFDraughtTestHero");
            var friend = Spawn("CFDraughtTestHero", 1);
            var effects = Sys<CFEffectSystem>();
            var bottle = Spawn("CFPotionOfFlying");
            effects.Run(Get<CFDrinkEffectsComponent>(bottle).Effects, effects.BuildArgs(bottle, feeder, friend, null, null, out _));
            Assert.That(Sys<CFCreatureFlightSystem>().CanFly(friend));
            Assert.That(Sys<CFCreatureFlightSystem>().CanFly(feeder), Is.False);
        });
    }

    [Test]
    public async Task RetaliationBurnsBareHands()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var foe = Spawn("CFDraughtTestHero", 1);
            Drink(hero, "CFPotionOfFireRetaliationModerate");
            var aura = Get<CFRetaliationComponent>(hero);
            Assert.That((aura.Dice, aura.Weapons, aura.DamageType.Id), Is.EqualTo((2, true, "Fire")));

            // Only a natural 1 misses.
            Get<CFCombatantComponent>(hero).ArmorClass = -50;
            var strikes = Sys<CFStrikeSystem>();
            for (var i = 0; i < 20 && Hp(hero) == 500; i++)
            {
                strikes.PerformStrike(foe, hero, strikes.UnarmedStats(foe), foe, melee: true, countMap: false, fixedMap: 0);
            }

            Assert.That(Hp(hero), Is.LessThan(500), "The fist lands.");
            Assert.That(Hp(foe), Is.InRange(492, 498), "2d4 fire comes back.");
        });
    }

    [Test]
    public async Task TruthIsASave()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var strong = Spawn("CFDraughtTestStrong");
            var weak = Spawn("CFDraughtTestWeak", 1);
            Drink(strong, "CFTruthPotion");
            Drink(weak, "CFTruthPotion");
            Assert.That(Carries<CFTruthfulComponent>(strong), Is.False);
            Assert.That(Carries<CFTruthfulComponent>(weak));
        });
    }

    [Test]
    public async Task ImmovableHoldsFast()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var foe = Spawn("CFDraughtTestHero", 1);
            var conditions = Sys<CFConditionSystem>();
            Assert.That(conditions.HoldsFast(hero, 12), Is.EqualTo(12));
            Drink(hero, "CFImmovablePotion");
            Assert.That(conditions.HoldsFast(hero, 12), Is.EqualTo(40));
            Assert.That(conditions.Push(foe, hero, 10), Is.Zero);
            Assert.That(conditions.Has(hero, CFConditionKind.Immobilized));
            Use(hero, "CFActWeighAnchor");
            Assert.That(conditions.Has(hero, CFConditionKind.Immobilized), Is.False);
            Assert.That(conditions.HoldsFast(hero, 12), Is.EqualTo(12));
        });
    }

    [Test]
    public async Task LivingLightBlindsAsItGoes()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var hero = EntityUid.Invalid;
        var foe = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn("CFDraughtTestHero");
            foe = Spawn("CFDraughtTestWeak", 1);
            Drink(hero, "CFPotionOfLivingLight");
            Assert.That(Sys<SharedPointLightSystem>().TryGetLight(hero, out _));
            Use(hero, "CFActLivingFlash");
            Assert.That(Draughts.Find(hero, "CFDraughtLivingLight"), Is.Null);
        });
        await Seconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sys<CFConditionSystem>().Has(foe, CFConditionKind.Blinded));
            Assert.That(Sys<CFConditionSystem>().Has(hero, CFConditionKind.Blinded), Is.False);
            Assert.That(Sys<SharedPointLightSystem>().TryGetLight(hero, out _), Is.False);
        });
    }

    [Test]
    public async Task QuenchingOnlyHelpsAgainstPoison()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var afflictions = Sys<CFAfflictionSystem>();
            var weak = Spawn("CFDraughtTestWeak");
            afflictions.Expose(weak, "CFDraughtTestPoison");
            var active = Get<CFAfflictionsComponent>(weak).Active;
            Assert.That(active, Has.Count.EqualTo(1));
            var stage = active[0].Stage;
            Drink(weak, "CFQuenchingPotion");
            Assert.That(active[0].Stage, Is.EqualTo(stage), "A failed save makes nothing worse.");

            Get<CFCombatantComponent>(weak).PrintedFortitude = 100;
            active[0].Stage = 1;
            Drink(weak, "CFQuenchingPotion");
            Assert.That(active, Is.Empty);
        });
    }

    [Test]
    public async Task AMemoryNeedsTheBottleInHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var bottle = Spawn("CFPotionOfSharedMemories");
            var memory = (bottle, Get<CFMemoryPotionComponent>(bottle));
            Assert.That(Draughts.TryRemember(hero, memory, "The door was open."), Is.False, "It is on the floor.");
            Assert.That(Sys<SharedHandsSystem>().TryPickupAnyHand(hero, bottle));
            Assert.That(Draughts.TryRemember(hero, memory, new string('a', 2000)));
            Assert.That(memory.Item2.Memory, Has.Length.EqualTo(CFMemoryPotionComponent.MaxLength));
        });
    }

    [Test]
    public async Task APatchWorksItsPotionWithNoHands()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var patch = Spawn("CFPotionPatch");
            var pad = (patch, Get<CFPotionPatchComponent>(patch));
            Assert.That(Draughts.TryFill(hero, pad, Spawn("CFOakPotion")));
            Assert.That(Draughts.TryFill(hero, pad, Spawn("CFOakPotion")), Is.False, "It holds one.");
            Assert.That(Draughts.Put(hero, patch));
            Assert.That(Draughts.Find(hero, "CFDraughtOak"), Is.Null);
            Use(hero, "CFActPotionPatch");
            Assert.That(Draughts.Find(hero, "CFDraughtOak"), Is.Not.Null);
            Assert.That(Draughts.Find(hero, "patch"), Is.Null);
        });
    }

    [Test]
    public async Task OilOnAWeaponWorksUntilItDries()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var weapons = Sys<CFWeaponSystem>();
            var sword = Spawn("CFLongsword");
            Assert.That(Oil(hero, "CFOilOfPotency", sword));
            Assert.That(weapons.TryStats(sword, out var stats));
            Assert.That(stats.Potency, Is.EqualTo(1));

            Assert.That(Oil(hero, "CFBaneOil", sword, kind: 4));
            Assert.That(weapons.PropertyRunes(sword).Select(r => r.ID), Is.EqualTo(new[] { "BaneDragon" }));
            Assert.That(weapons.TryStats(sword, out stats));
            Assert.That(stats.Potency, Is.Zero, "A new oil takes the old one's place.");

            Oils.Dry(sword);
            Assert.That(weapons.PropertyRunes(sword), Is.Empty);
        });
    }

    [Test]
    public async Task OilThatDoesNothingCostsNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var pool = Get<CFActionPoolComponent>(hero);
            Assert.Multiple(() =>
            {
                Assert.That(Oil(hero, "CFOilOfPotency", hero), Is.False);
                Assert.That(Oil(hero, "CFOilOfUnlifeMinor", hero), Is.False, "Void does not heal the living.");
                Assert.That(Oil(hero, "CFOilOfWeightlessness", Spawn("CFGreatsword")), Is.False, "It is too big.");
                Assert.That(Oil(hero, "CFOilOfMending", Spawn("CFSteelShield")), Is.False, "It is whole.");
                Assert.That(Oil(hero, "CFSerpentOilLesser", Spawn("CFLongsword")), Is.False, "A sword is no snake.");
                Assert.That(Oil(hero, "CFWeaponWeirdOil", Spawn("CFLongbow")), Is.False, "It wants a melee weapon.");
                Assert.That(Oil(hero, "CFOilOfPotency", null), Is.False);
            });
            Assert.That(pool.Stamina, Is.EqualTo(3f));
            Assert.That(Oil(hero, "CFOilOfPotency", Spawn("CFLongsword")));
            Assert.That(pool.Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task OiledArmorIsHarderToHit()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            Get<CFCombatantComponent>(hero).ArmorFromEquipment = true;
            var armor = Spawn("CFLeatherArmor");
            Assert.That(Sys<Content.Shared.Inventory.InventorySystem>().TryEquip(hero, armor, "outerClothing", force: true));
            var bonuses = Sys<CFBonusSystem>();
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.Zero);
            Assert.That(Oil(hero, "CFOilOfPotency", armor));
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.EqualTo(1));
            Assert.That(bonuses.Total(hero, CFBonusStat.Saves), Is.EqualTo(1));
            Oils.Dry(armor);
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.Zero);
        });
    }

    [Test]
    public async Task SmallOilsDoTheirWork()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            var other = Spawn("CFDraughtTestHero", 1);

            var sword = Spawn("CFLongsword");
            Assert.That(Sys<CFEncumbranceSystem>().ItemTenths(sword), Is.EqualTo(10));
            Assert.That(Oil(hero, "CFOilOfWeightlessness", sword));
            Assert.That(Sys<CFEncumbranceSystem>().ItemTenths(sword), Is.Zero);

            var shield = Spawn("CFSteelShield");
            Get<CFShieldComponent>(shield).Hp = 5;
            Assert.That(Oil(hero, "CFOilOfMending", shield));
            Assert.That(Get<CFShieldComponent>(shield).CurrentHp, Is.EqualTo(15));

            var axe = Spawn("CFLongsword");
            Assert.That(Oil(hero, "CFWeaponWeirdOil", axe, kind: 0));
            Assert.That(Sys<CFWeaponSystem>().GroupOf(axe, Get<CFWeaponComponent>(axe)), Is.EqualTo(CFWeaponGroup.Axe));

            var bait = Spawn("CFLongsword");
            Assert.That(Oil(hero, "CFOilOfOwnership", bait));
            var hands = Sys<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(hero, bait));
            Assert.That(Carries<CFStainedHandsComponent>(hero), Is.False, "It is the owner's own.");
            hands.TryDrop(hero, bait);
            Assert.That(hands.TryPickupAnyHand(other, bait));
            Assert.That(Carries<CFStainedHandsComponent>(other));

            var undead = Spawn("CFMobZombieShambler", 1);
            var combat = Get<CFCombatantComponent>(undead);
            combat.CurrentHp = 1;
            Assert.That(Oil(hero, "CFOilOfUnlifeLesser", undead));
            Assert.That(combat.CurrentHp, Is.GreaterThan(1));
        });
    }

    [Test]
    public async Task LifeBoostingWaitsForTheFirstWound()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var hero = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            hero = Spawn("CFDraughtTestHero");
            Assert.That(Oil(hero, "CFLifeBoostingOilLesser", null), Is.False);
            Assert.That(Oil(hero, "CFLifeBoostingOilLesser", hero));
            Assert.That(Carries<CFLifeBoostComponent>(hero));
            Assert.That(Carries<CFFastHealingComponent>(hero), Is.False);
            Sys<CFEffectSystem>().DealDamage(Spawn("CFDraughtTestHero", 1), hero, 100, "Slashing", critical: false);
            Assert.That(Carries<CFLifeBoostComponent>(hero), Is.False);
            Assert.That(Hp(hero), Is.EqualTo(400));
        });
        await Seconds(30);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.InRange(409, 415), "3 a round for four rounds."));
    }

    [Test]
    public async Task ASnakeIsAStickAgain()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var staff = EntityUid.Invalid;
        var snake = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            staff = Spawn("CFSpear", 1);
            Assert.That(Oil(hero, "CFSerpentOilLesser", staff));
            var query = SEntMan.AllEntityQueryEnumerator<CFFalseSnakeComponent>();
            Assert.That(query.MoveNext(out snake, out _));
            Assert.That(Sys<SharedContainerSystem>().IsEntityInContainer(staff));
            Assert.That(Sys<Content.Shared.CF.Factions.CFFactionSystem>().CanHarm(snake, hero), Is.False);
            SEntMan.DeleteEntity(snake);
            Assert.That(SEntMan.Deleted(staff), Is.False);
            Assert.That(Sys<SharedContainerSystem>().IsEntityInContainer(staff), Is.False);
            Assert.That(Get<TransformComponent>(staff).MapUid, Is.EqualTo(Get<TransformComponent>(hero).MapUid));
        });
    }

    [Test]
    public async Task OilInALockForgivesOneSlip()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFDraughtTestHero");
            Get<CFCombatantComponent>(hero).TrainedSkills.Add("Thievery");
            Get<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Dexterity] = -100;
            var chest = Spawn("CFDraughtTestLock", 1);
            Assert.That(Sys<LockSystem>().IsLocked(chest));
            var bottle = Spawn("CFLockpickersOil");
            var click = new Content.Shared.Interaction.BeforeRangedInteractEvent(hero, bottle, chest, _map.Local(1, 0), true);
            SEntMan.EventBus.RaiseLocalEvent(bottle, click);
            Assert.That(click.Handled);
            var tools = Spawn("CFThievesToolkit");
            var kit = Get<CFThievesToolkitComponent>(tools);
            Assert.That(Sys<SharedHandsSystem>().TryPickupAnyHand(hero, tools));
            // A natural 20 is a plain failure, which forgives nothing yet.
            var oil = Get<CFOiledLockComponent>(chest);
            for (var i = 0; i < 10 && !oil.Forgave; i++)
            {
                Get<CFActionPoolComponent>(hero).Stamina = 3f;
                Sys<CFLockSystem>().TryPick((chest, Get<CFLockComponent>(chest)), hero);
            }

            Assert.That(kit.Broken, Is.False);
            Assert.That(oil.Forgave);
        });
    }
}
