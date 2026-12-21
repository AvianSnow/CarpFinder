using System;
using System.Linq;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.IntegrationTests.Tests.CF.GOAP.DecisionLog;
using Content.Server.CF.Actions;
using Content.Server.CF.GOAP;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Society;
using Content.Server.CF.Temperature;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.CCVar;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// A tribe's life, with one kobold so nothing depends on who gets there first: it eats when hungry, waters a dry
/// plot, puts food it finds into the tribe's store, and asks a stranger for food instead of attacking.
/// No language model runs here, so this is the tribe's own rules.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPTribeSystem))]
public sealed class CFGOAPSocietyTest : CFGOAPLoggedTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSocietyTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 1000
    currentHp: 1000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSocietyTestHero
  id: CFSocietyTestHeroCommon
  components:
  - type: CFLanguages
    known: [ Common ]

- type: entity
  parent: CFSocietyTestHero
  id: CFSocietyTestHeroDraconic
  components:
  - type: CFLanguages
    known: [ Draconic ]

# The kobold tribe with nothing laid down beside it: no mortar, knife, bucket or clippers.
- type: encounter
  id: CFSocietyTestTribeBare
  tribe: true
  mobs:
  - CFKoboldWarrior
  count: 1

- type: entity
  parent: BaseItem
  id: CFSocietyTestRubbish
  name: rubbish
  components:
  - type: Tag
    tags:
    - Trash
";

    private CFDevMap _map = default!;

    private IConfigurationManager Config => Server.ResolveDependency<IConfigurationManager>();

    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private CFGOAPTribeSystem Tribes => SEntMan.System<CFGOAPTribeSystem>();

    private SatiationSystem Satiation => SEntMan.System<SatiationSystem>();

    private async Task Load()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitPost(() => Config.SetCVar(CCVars.NPCEnabled, true));
    }

    /// <summary>
    /// A tribe of one kobold warrior, fed and watered unless the test says otherwise. It comes with the kobold tribe's
    /// supplies (a mortar, a bucket, a knife and clippers) unless <paramref name="bare"/>.
    /// </summary>
    private EntityUid Tribe(out Entity<CFGOAPTribeComponent> tribe, float hunger = 1f, bool bare = false)
    {
        var spawner = SEntMan.SpawnAttachedTo("CFEncounterSpawner", _map.Local(0, 0));
        var group = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(spawner);
        group.Encounter = bare ? "CFSocietyTestTribeBare" : "KoboldTribe";
        group.Mobs = "CFKoboldWarrior";
        group.Amount = 1;
        SEntMan.System<CFGOAPEncounterSystem>().Spawn((spawner, group));

        tribe = (spawner, SEntMan.GetComponent<CFGOAPTribeComponent>(spawner));

        // The test sets hunger itself.
        tribe.Comp.Appetite = 1f;
        var kobold = group.Members[0];
        Feed(kobold, hunger);
        SEntMan.System<SharedPhysicsSystem>().WakeBody(kobold);
        SEntMan.System<CFGOAPDriverSystem>().Wake(kobold);
        return kobold;
    }

    private void Feed(EntityUid uid, float hunger)
    {
        var satiation = SEntMan.GetComponent<SatiationComponent>(uid);
        var most = Satiation.GetMaximumValue((uid, satiation), SatiationSystem.Hunger) ?? 100;
        Satiation.SetValue((uid, satiation), SatiationSystem.Hunger, most * hunger);
        var wet = Satiation.GetMaximumValue((uid, satiation), SatiationSystem.Thirst) ?? 100;
        Satiation.SetValue((uid, satiation), SatiationSystem.Thirst, (float) wet);
    }

    /// <summary>Runs the game half a second at a time until <paramref name="done"/>, for at most this many seconds.</summary>
    private async Task<bool> Until(float seconds, Func<bool> done)
    {
        var finished = false;
        for (var i = 0; i < seconds * 2 && !finished; i++)
        {
            await Pair.RunTicksSync(Timing.TickRate / 2);
            await Server.WaitPost(() => finished = done());
        }

        return finished;
    }

    [Test]
    public async Task AHungryMemberEatsTheFoodItFinds()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid bread = default;
        await Server.WaitPost(() =>
        {
            bread = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(3, 0));
            kobold = Tribe(out _, hunger: 0.1f);
        });

        var start = 0f;
        await Server.WaitPost(() => start = Tribes.Share(kobold, SatiationSystem.Hunger) ?? 1f);
        var ate = await Until(40, () => SEntMan.Deleted(bread) || (Tribes.Share(kobold, SatiationSystem.Hunger) ?? 0f) > start + 0.05f);
        Assert.That(ate, "A hungry kobold with a slice of bread three tiles away should have picked it up and eaten it.");
    }

    [Test]
    public async Task FoodItDoesNotNeedGoesIntoTheStore()
    {
        await Load();
        EntityUid bread = default;
        EntityUid crate = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            bread = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(2, 0));
            Tribe(out tribe);
            Assert.That(tribe.Comp.Stores, Does.Contain(crate), "The tribe should know the crate beside its nest as a store.");
        });

        var stored = await Until(40, () => SEntMan.GetComponent<StorageComponent>(crate).Container.Contains(bread));
        Assert.That(stored, "A fed kobold should carry loose food to the tribe's crate and put it in.");
        await Server.WaitAssertion(() => Assert.That(tribe.Comp.Stock[crate].Food, Is.EqualTo(1), "The tribe counts what it put in, without looking again."));
    }

    [Test]
    public async Task WheatBecomesBreadAtTheMortarTheWellAndTheFire()
    {
        await Load();
        EntityUid kobold = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("Bonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFStoneWell", _map.Local(6, 1));
            SEntMan.SpawnAttachedTo("WheatBushel", _map.Local(1, 0));
            kobold = Tribe(out tribe, hunger: 0.2f);
            Assert.That(tribe.Comp.Mortars, Is.Not.Empty, "The mortar the tribe brought is the tribe's.");
            Assert.That(tribe.Comp.Knives, Is.Not.Empty, "So is the knife.");
        });

        var ground = await Until(40, () => Exists("CFFlour"));
        Assert.That(ground, "A hungry kobold with wheat and a mortar should grind flour.");

        var mixed = await Until(40, () => Exists("CFFoodDoughLarge") || Exists("CFFoodBread") || Exists("CFFoodBreadSlice"));
        Assert.That(mixed, "Flour should be mixed into dough at the well.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(tribe.Comp.Fires, Is.Not.Empty, "The bonfire is the tribe's fire.");
            Assert.That(Tribes.TryGetFire(tribe.Comp, out _), "And it burns.");
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID != "CFFoodDoughLarge")
                    continue;

                Assert.That(Tribes.Stage(uid), Is.EqualTo(CFFoodStage.Cook), "Dough is for cooking.");
                Assert.That(Tribes.CanEat(kobold, uid), "A kobold could eat dough raw.");
                Assert.That(SEntMan.System<CFGOAPSocietySensorSystem>().TryFindStation(kobold, tribe.Comp, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(kobold), uid, out _), "The fire is where dough goes.");
            }
        });

        var baked = await Until(40, () => Exists("CFFoodBread") || Exists("CFFoodBreadSlice"));
        Assert.That(baked, "Dough held over the fire should become bread.");

        var sliced = await Until(40, () => Exists("CFFoodBreadSlice"));
        Assert.That(sliced, "With a knife about, the loaf should be sliced.");

        var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
        var most = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Hunger) ?? 100;
        var fed = await Until(40, () => Satiation.GetValueOrNull((kobold, satiation), SatiationSystem.Hunger) > most * 0.25f);
        Assert.That(fed, "And then it should eat.");
    }

    [Test]
    public async Task WheatNobodyCanGrindIsLeftWhereItLies()
    {
        await Load();
        EntityUid wheat = default;
        EntityUid crate = default;
        await Server.WaitPost(() =>
        {
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            wheat = SEntMan.SpawnAttachedTo("WheatBushel", _map.Local(2, 0));
            Tribe(out _, hunger: 0.2f, bare: true);
        });

        await Pair.RunTicksSync(Timing.TickRate * 15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(wheat), Is.False,
                "With no mortar, wheat is not food to the tribe: nobody picks it up, so nobody carries it in and out of the crate.");
            Assert.That(SEntMan.GetComponent<StorageComponent>(crate).Container.Count, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task RubbishIsThrownOutOfTheNest()
    {
        await Load();
        EntityUid rubbish = default;
        EntityUid spawner = default;
        await Server.WaitPost(() =>
        {
            rubbish = SEntMan.SpawnAttachedTo("CFSocietyTestRubbish", _map.Local(3, 0));
            Tribe(out var tribe);
            spawner = tribe.Owner;
        });

        var xform = SEntMan.System<SharedTransformSystem>();
        var thrown = await Until(30, () => SEntMan.Deleted(rubbish)
                                           || (xform.GetMapCoordinates(rubbish).Position - xform.GetMapCoordinates(spawner).Position).Length() > 8f);
        Assert.That(thrown, "Rubbish in the nest should be picked up and thrown well away from it.");
    }

    [Test]
    public async Task APuddleIsWipedUp()
    {
        await Load();
        EntityUid puddle = default;
        await Server.WaitPost(() =>
        {
            puddle = SEntMan.SpawnAttachedTo("Puddle", _map.Local(3, 0));
            Tribe(out _);
        });

        var wiped = await Until(30, () => SEntMan.Deleted(puddle));
        Assert.That(wiped, "A puddle in the nest should be wiped up.");
    }

    [Test]
    public async Task ACoinGoesIntoTheStoreAndTheTribeRemembersIt()
    {
        await Load();
        EntityUid coin = default;
        EntityUid crate = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            coin = SEntMan.SpawnAttachedTo("CFSilverCoin1", _map.Local(2, 0));
            Tribe(out tribe);
        });

        var stored = await Until(40, () => SEntMan.GetComponent<StorageComponent>(crate).Container.Contains(coin));
        Assert.That(stored, "A coin lying in the nest should be put in the crate.");
        await Server.WaitAssertion(() => Assert.That(tribe.Comp.Stock[crate].Valuables, Is.EqualTo(1)));
    }

    [Test]
    public async Task ADeadFireIsFedAndLit()
    {
        await Load();
        EntityUid fire = default;
        EntityUid planks = default;
        EntityUid log = default;
        await Server.WaitPost(() =>
        {
            fire = SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            log = SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            planks = SEntMan.SpawnAttachedTo("CFWoodenPlanks10", _map.Local(3, 0));
            Store("CFFoodDoughMedium");
            Tribe(out var tribe, bare: true);
            Assert.That(tribe.Comp.Fires, Does.Contain(fire), "An unlit bonfire is still the tribe's fire.");
        });

        var fireplaces = SEntMan.System<CFFireplaceSystem>();
        var lit = await Until(30, () => fireplaces.IsBurning(fire));
        Assert.That(lit, "With dough to bake, a kobold should carry the log to the dead fire and light it.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(log) || SEntMan.GetComponent<TransformComponent>(log).ParentUid == fire, "The log went in.");
            Assert.That(SEntMan.GetComponent<StackComponent>(planks).Count, Is.EqualTo(10), "Planks are for building, never burnt.");
        });
    }

    [Test]
    public async Task NothingToCookLeavesTheFireAlone()
    {
        await Load();
        EntityUid fire = default;
        await Server.WaitPost(() =>
        {
            fire = SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            Tribe(out _, bare: true);
        });

        var lit = await Until(15, () => SEntMan.System<CFFireplaceSystem>().IsBurning(fire));
        Assert.That(lit, Is.False, "With nothing to cook, the cook does not burn the wood.");
    }

    /// <summary>Puts a new thing of this prototype in a crate at the nest's edge, spawning the crate the first time.</summary>
    private EntityUid Store(string prototype)
    {
        EntityUid crate = default;
        var found = false;
        foreach (var near in SEntMan.System<EntityLookupSystem>().GetEntitiesInRange(SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(5, 1)), 0.3f))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(near).EntityPrototype?.ID != "CFSmallWoodenCrate")
                continue;

            crate = near;
            found = true;
        }

        if (!found)
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));

        var item = SEntMan.SpawnAttachedTo(prototype, _map.Local(5, 1));
        SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>().Insert(crate, item, out _);
        return crate;
    }

    private string Name(EntityUid? uid)
    {
        return uid is { } some && SEntMan.EntityExists(some) ? SEntMan.GetComponent<MetaDataComponent>(some).EntityPrototype?.ID ?? "?" : "none";
    }

    private int Seedbeds()
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<Content.Shared.CF.Farming.CFSoilComponent>();
        while (query.MoveNext(out _, out _))
            count++;

        return count;
    }

    [Test]
    public async Task AFarmerWithNowhereToSowGetsASeedbedBuilt()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            Store("CFSeedCabbage");
            Store("CFWoodenPlanks10");
            SEntMan.SpawnAttachedTo("CFDirtBlock1", _map.Local(1, 0));
            Tribe(out tribe, bare: true);
            Assert.That(Seedbeds(), Is.Zero);
        });

        var asked = await Until(30, () => tribe.Comp.Orders.Count > 0);
        Assert.That(asked, "With a seed and no seedbed, the farmer should ask for farmland.");

        var built = await Until(120, () => Seedbeds() > 0);
        var state = "";
        await Server.WaitPost(() =>
        {
            foreach (var order in tribe.Comp.Orders)
                state += $"order {order.Kind} {order.State} worker {order.Worker}; ";
            foreach (var (store, record) in tribe.Comp.Stock)
                state += $"store {store} planks {record.Planks} dirt {record.Dirt} seeds {record.Seeds}; ";
            var kobold = tribe.Comp.Leader!.Value;
            var social = SEntMan.GetComponent<CFGOAPSocialComponent>(kobold);
            state += $"chore {social.Chore} target {social.WalkTarget} materials {social.HasBedMaterials} goal {SEntMan.GetComponent<CFGOAPComponent>(kobold).Goal}";
            foreach (var held in SEntMan.System<SharedHandsSystem>().EnumerateHeld(kobold))
                state += $" holds {SEntMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID}";
        });
        Assert.That(built, $"The dirt should be fetched to the chest, and a seedbed built from it and two planks. {state}");
        await Server.WaitAssertion(() =>
        {
            Assert.That(tribe.Comp.Orders.Exists(order => order.Kind is CFWorkOrderKind.FetchDirt or CFWorkOrderKind.BuildSeedbed), Is.False,
                "Once built, nothing for the farmland is left on order. Wood for the empty fire may be.");
        });
    }

    [Test]
    public async Task ACookStandingInTheHearthSetsThePanClearOfEveryFire()
    {
        await Load();
        var clear = false;
        await Server.WaitPost(() =>
        {
            var hearth = _map.Local(3, 0);
            SEntMan.SpawnAttachedTo("CFBonfire", hearth);
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 0));
            var pan = SEntMan.SpawnAttachedTo("CFFryingPan", hearth);
            var cook = Tribe(out var tribe, bare: true);
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(cook, hearth);
            if (tribe.Comp.Fires.Count < 2 || !Tribes.IsOnFire(tribe.Comp, cook)
                || !Tribes.TryServingSpot(tribe.Comp, cook, out var spot))
                return;

            transform.SetCoordinates(pan, spot);
            clear = !Tribes.IsOnFire(tribe.Comp, pan);
        });
        Assert.That(clear, "The cook must be able to leave the pan and fetch a plate.");
    }

    [Test]
    public async Task TheCookMakesASaladInThePanAndServesItOntoAPlate()
    {
        await Load();
        EntityUid crate = default;
        EntityUid cook = default;
        Entity<CFGOAPTribeComponent> made = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            SEntMan.SpawnAttachedTo("CFFryingPan", _map.Local(3, 0));
            crate = Store("CFFoodCabbage");
            Store("CFPlateWooden");
            cook = Tribe(out made, bare: true);
            var tribe = made;
            Assert.That(tribe.Comp.Cookers, Has.Count.EqualTo(1), "The pan by the fire is the tribe's.");
        });

        var tribes = SEntMan.System<CFGOAPTribeSystem>();
        var served = await Until(150, () =>
        {
            foreach (var item in SEntMan.GetComponent<StorageComponent>(crate).Container.ContainedEntities)
            {
                if (tribes.IsDish(item))
                    return true;
            }

            return false;
        });
        var state = "";
        await Server.WaitPost(() =>
        {
            var tribe = made.Comp;
            var kobold = cook;
            var social = SEntMan.GetComponent<CFGOAPSocialComponent>(kobold);
            state += $"chore {social.Chore} errand {Name(social.Errand)} tool {Name(social.Tool)} cooker {Name(social.Cooker)} dish {social.Dish} goal {SEntMan.GetComponent<CFGOAPComponent>(kobold).Goal}";
            foreach (var cooker in tribe.Cookers)
            {
                var holder = SEntMan.GetComponent<Content.Shared.CF.Cooking.CFFoodHolderComponent>(cooker);
                state += $"; pan food {holder.FoodData?.CurrentRecipe} on fire {tribes.IsOnFire(tribe, cooker)}";
                foreach (var inside in SEntMan.System<SharedContainerSystem>().GetContainer(cooker, "storagebase").ContainedEntities)
                    state += $" holds {Name(inside)}";
            }
            foreach (var item in SEntMan.GetComponent<StorageComponent>(crate).Container.ContainedEntities)
                state += $"; crate {Name(item)}";
            foreach (var held in SEntMan.System<SharedHandsSystem>().EnumerateHeld(kobold))
                state += $"; hand {Name(held)}";
            foreach (var fire in tribe.Fires)
                state += $"; fire burning {SEntMan.System<CFFireplaceSystem>().IsBurning(fire)}";
        });
        Assert.That(served, $"The cook should light the fire, put the cabbage in the pan, cook it, and serve it onto the plate in the crate. {state}");
    }

    [Test]
    public async Task TenMealsInTheChestHatchAKoboldThatIsGivenAJob()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        EntityUid crate = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            for (var i = 0; i < 11; i++)
            {
                crate = Store("CFFoodBreadSlice");
            }

            Store("CFFoodCabbage");
            Tribe(out tribe, bare: true);
            Assert.That(tribe.Comp.Chest, Is.EqualTo(crate), "The only crate by the fire is the community chest.");
            Assert.That(tribe.Comp.Stock[crate].Prepared, Is.EqualTo(11), "Bread counts as a meal. The raw cabbage does not.");
        });

        var tribes = SEntMan.System<CFGOAPTribeSystem>();
        var born = await Until(10, () => tribes.Members(tribe).Count == 2);
        Assert.That(born, "Ten meals in the chest should hatch a kobold.");
        await Server.WaitAssertion(() =>
        {
            var members = tribes.Members(tribe);
            var newborn = members.Find(member => SEntMan.GetComponent<MetaDataComponent>(member).EntityPrototype?.ID == "CFKoboldNewborn");
            Assert.That(newborn, Is.Not.EqualTo(default(EntityUid)), "What hatches is a hatchling, not a warrior.");
            Assert.That(SEntMan.HasComponent<Content.Shared.CF.Character.CFWorthNoXpComponent>(newborn), "A hatchling gives no XP.");
            Assert.That(SEntMan.GetComponent<CFGOAPSocialComponent>(newborn).Job, Is.Not.EqualTo(CFTribeJob.None), "The leader gives it a job at once.");

            var left = 0;
            var cabbage = false;
            foreach (var item in SEntMan.GetComponent<StorageComponent>(crate).Container.ContainedEntities)
            {
                if (SEntMan.Deleted(item) || SEntMan.IsQueuedForDeletion(item))
                    continue;

                var id = SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID;
                if (id == "CFFoodBreadSlice")
                    left++;
                cabbage |= id == "CFFoodCabbage";
            }

            Assert.That(left, Is.EqualTo(1), "Ten of the eleven meals were eaten up.");
            Assert.That(cabbage, "The cabbage is no meal and stays.");
        });

        var again = await Until(5, () => tribes.Members(tribe).Count > 2);
        Assert.That(again, Is.False, "One meal left is no second hatchling.");
    }

    [Test]
    public async Task APanLeftLoadedIsSetOnTheFire()
    {
        await Load();
        EntityUid pan = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(2, 0));
            pan = SEntMan.SpawnAttachedTo("CFFryingPan", _map.Local(3, 0));
            var cabbage = SEntMan.SpawnAttachedTo("CFFoodCabbage", _map.Local(3, 0));
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(cabbage, containers.GetContainer(pan, "storagebase")));
            Tribe(out tribe, bare: true);
        });

        var tribes = SEntMan.System<CFGOAPTribeSystem>();
        var heated = await Until(40, () => tribes.IsOnFire(tribe.Comp, pan));
        Assert.That(heated, "A pan somebody loaded and left is put on the fire as it is, not left standing for good.");
    }

    [Test]
    public async Task AMemberChangingJobHandsItsOrdersBack()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var kobold = Tribe(out var tribe, bare: true);
            var tribes = SEntMan.System<CFGOAPTribeSystem>();
            var social = SEntMan.GetComponent<CFGOAPSocialComponent>(kobold);
            tribes.ApplyJob(tribe, kobold, CFTribeJob.Builder);
            tribe.Comp.Orders.Add(new CFWorkOrder { Kind = CFWorkOrderKind.BuildSeedbed, State = CFWorkOrderState.Told, Worker = kobold });
            social.HasBedMaterials = true;

            tribes.ApplyJob(tribe, kobold, CFTribeJob.Farmer);
            Assert.That(tribe.Comp.Orders[0].State, Is.EqualTo(CFWorkOrderState.Posted), "The order goes back to the leader.");
            Assert.That(tribe.Comp.Orders[0].Worker, Is.Null);
            Assert.That(social.HasBedMaterials, Is.False, "The planks and dirt it carried are put down, not lost.");
        });
    }

    [Test]
    public async Task ALowWoodPileSendsTheGathererToFellATree()
    {
        await Load();
        EntityUid tree = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFHatchet", _map.Local(1, 0));
            tree = SEntMan.SpawnAttachedTo("CFFloraTreeGreen", _map.Local(7, 0));
            Store("CFSeedCabbage");
            Tribe(out tribe, bare: true);
        });

        var ordered = await Until(20, () => tribe.Comp.Orders.Exists(order => order.Kind == CFWorkOrderKind.FetchWood));
        Assert.That(ordered, "A fire with no logs in store should have wood ordered.");
        var felled = await Until(90, () => SEntMan.Deleted(tree));
        Assert.That(felled, "The gatherer should take the hatchet and fell the tree.");
    }

    [Test]
    public async Task AHungryTribeHuntsAPigAndEatsIt()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid pig = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("Bonfire", _map.Local(4, 1));
            SEntMan.SpawnAttachedTo("CFSurvivalKnife", _map.Local(2, 0));
            pig = SEntMan.SpawnAttachedTo("MobPig", _map.Local(6, 0));
            kobold = Tribe(out tribe, hunger: 0.2f, bare: true);
            Assert.That(tribe.Comp.Butchers, Has.Count.EqualTo(1), "The survival knife beside the nest is the tribe's.");
            Assert.That(Tribes.IsGame(pig), "A pig speaks nothing and can be butchered.");
        });

        var seen = await Until(15, () => Tribes.Stance(tribe.Comp, pig) != null);
        Assert.That(seen, "The kobold should have noticed the pig.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Tribes.Stance(tribe.Comp, pig), Is.EqualTo(CFTribeStance.Hostile), "A hungry tribe hunts, it does not ask a pig for food.");
            foreach (var memory in SEntMan.GetComponent<CFGOAPSocialComponent>(kobold).Memory)
            {
                Assert.That(memory.Text, Does.Not.Contain("Adventurer"), "An animal is not a stranger.");
            }
        });

        var killed = await Until(60, () => SEntMan.Deleted(pig) || SEntMan.System<MobStateSystem>().IsDead(pig));
        Assert.That(killed, "It should kill the pig.");
        await Server.WaitAssertion(() =>
        {
            var society = SEntMan.System<CFGOAPSocietySensorSystem>();
            var here = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(kobold);
            Assert.That(society.IsCarcass(pig), "A dead pig is a carcass.");
            Assert.That(society.TryFindButcherKnife(kobold, tribe.Comp, here, out _), "The knife is to hand.");
            Assert.That(society.TryFindLooseFood(kobold, tribe.Comp, here, out var food) && food == pig, "So the carcass is loose food.");
        });

        var butchered = await Until(40, () => SEntMan.Deleted(pig));
        Assert.That(butchered, "It should fetch the knife and butcher the carcass, which takes the body away.");

        var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
        var most = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Hunger) ?? 100;
        var ate = await Until(60, () => Satiation.GetValueOrNull((kobold, satiation), SatiationSystem.Hunger) > most * 0.25f);
        Assert.That(ate, "Then it should cook the meat at the fire and eat it.");
    }

    [Test]
    public async Task AFedTribeLeavesTheAnimalsAlone()
    {
        await Load();
        EntityUid pig = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            // A full crate, or the tribe would count its stock low and want the pig for that.
            var crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(2, 1));
            var storage = SEntMan.System<SharedStorageSystem>();
            for (var i = 0; i < 5; i++)
            {
                Assert.That(storage.Insert(crate, SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(2, 1)), out _));
            }

            pig = SEntMan.SpawnAttachedTo("MobPig", _map.Local(5, 0));
            Tribe(out tribe, bare: true);
            Assert.That(tribe.Comp.FoodStock, Is.EqualTo(5));
        });

        var seen = await Until(15, () => Tribes.Stance(tribe.Comp, pig) != null);
        Assert.That(seen, "The kobold should have noticed the pig.");
        await Pair.RunTicksSync(Timing.TickRate * 10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Tribes.Stance(tribe.Comp, pig), Is.EqualTo(CFTribeStance.Peace), "A fed tribe lets a pig be.");
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(pig));
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(tribe.Comp.Leader!.Value).Goal?.Id, Is.Not.EqualTo("Parley"), "And never asks it for food.");
        });
    }

    [Test]
    public async Task AHungryMemberTakesFoodOutOfTheCrate()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid crate = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            var storage = SEntMan.System<SharedStorageSystem>();
            for (var i = 0; i < 3; i++)
            {
                Assert.That(storage.Insert(crate, SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(5, 1)), out _));
            }

            // A loaf too, with no knife about: it is eaten whole.
            Assert.That(storage.Insert(crate, SEntMan.SpawnAttachedTo("CFFoodBread", _map.Local(5, 1)), out _));
            kobold = Tribe(out tribe, hunger: 0.2f, bare: true);
            Assert.That(tribe.Comp.Stock[crate].Food, Is.EqualTo(4), "Slices and a loaf are all food to a tribe with no knife.");
        });

        var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
        var most = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Hunger) ?? 100;
        var fed = await Until(60, () => Satiation.GetValueOrNull((kobold, satiation), SatiationSystem.Hunger) > most * 0.25f);
        Assert.That(fed, "A hungry kobold should take food out of the crate and eat it.");
        await Server.WaitAssertion(() => Assert.That(tribe.Comp.Stock[crate].Food, Is.LessThan(4), "And the tribe knows a piece is gone."));
    }

    [Test]
    public async Task AHungryMemberLooksInAChestItThinksIsEmpty()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid crate = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            kobold = Tribe(out tribe, hunger: 0.2f, bare: true);
            Assert.That(tribe.Comp.Stock[crate].Food, Is.EqualTo(0));

            // Food appears in the crate behind the tribe's back, and the tribe believes the crate was checked long ago.
            SEntMan.System<SharedStorageSystem>().Insert(crate, SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(5, 1)), out _);
            tribe.Comp.Stock[crate].At = Timing.CurTime - TimeSpan.FromMinutes(10);
            tribe.Comp.NextSurvey = Timing.CurTime + TimeSpan.FromMinutes(10);
        });

        var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
        var most = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Hunger) ?? 100;
        var fed = await Until(40, () => Satiation.GetValueOrNull((kobold, satiation), SatiationSystem.Hunger) > most * 0.25f);
        Assert.That(fed, "Hungry and knowing of no food, it should go and look in the chest, and find the slice.");
    }

    [Test]
    public async Task OpenWaterIsDrunkFromAndDrawnIntoTheBucket()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid plot = default;
        EntityUid crop = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("FloorWaterEntity", _map.Local(7, 1));
            plot = DrySeedbed(_map.Local(4, 0), out crop);
            SEntMan.SpawnAttachedTo("CFBucket", _map.Local(2, 0));
            kobold = Tribe(out tribe, bare: true);
            Assert.That(tribe.Comp.Waters, Has.Count.EqualTo(1), "A pool of open water is the tribe's water, as a well is.");

            var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
            var wet = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Thirst) ?? 100;
            Satiation.SetValue((kobold, satiation), SatiationSystem.Thirst, wet * 0.2f);
        });

        var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
        var wet = Satiation.GetMaximumValue((kobold, satiation), SatiationSystem.Thirst) ?? 100;
        var drank = await Until(40, () => Satiation.GetValueOrNull((kobold, satiation), SatiationSystem.Thirst) > wet * 0.25f);
        Assert.That(drank, "A thirsty kobold should drink from the pool.");

        var watered = await Until(90, () => Watered(crop));
        Assert.That(watered, "And fill the bucket at the pool for the dry crop.");
    }

    /// <summary>A seedbed with a young cabbage in it that has no water, in it or waiting in its soil.</summary>
    private EntityUid DrySeedbed(EntityCoordinates where, out EntityUid crop)
    {
        var bed = SEntMan.SpawnAttachedTo("CFSeedbed", where);
        crop = SEntMan.SpawnAttachedTo("CFPlantCabbage", where);
        var plant = SEntMan.GetComponent<Content.Shared.CF.Farming.CFPlantComponent>(crop);
        plant.Resource = 0f;
        plant.GrowthLevel = 0.2f;
        var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
        if (solutions.TryGetRefillableSolution(crop, out var soil, out _))
            solutions.RemoveAllSolution(soil.Value);

        return bed;
    }

    private bool Watered(EntityUid crop)
    {
        var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
        return SEntMan.GetComponent<Content.Shared.CF.Farming.CFPlantComponent>(crop).Resource > 0f
               || solutions.TryGetRefillableSolution(crop, out _, out var soil) && soil.Volume > 0;
    }

    private EntityUid? CropOn(EntityUid bed)
    {
        return SEntMan.System<CFGOAPSocietySensorSystem>().PlantOn(bed);
    }

    [Test]
    public async Task ASeedFromTheChestIsPlantedInAnEmptySeedbed()
    {
        await Load();
        EntityUid bed = default;
        await Server.WaitPost(() =>
        {
            bed = SEntMan.SpawnAttachedTo("CFSeedbed", _map.Local(3, 0));
            var crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            var seed = SEntMan.SpawnAttachedTo("CFSeedCabbage", _map.Local(5, 1));
            SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>().Insert(crate, seed, out _);
            Tribe(out var tribe, bare: true);
            Assert.That(tribe.Comp.Plots, Does.Contain(bed), "A built seedbed is the tribe's plot.");
            Assert.That(tribe.Comp.Stock[crate].Seeds, Is.EqualTo(1), "The survey counts the seed in the crate.");
        });

        var planted = await Until(60, () => CropOn(bed) != null);
        Assert.That(planted, "It should have looked at the empty bed, fetched the seed from the crate and planted it.");
    }

    [Test]
    public async Task ARipeCropIsPickedAndTakenToTheChest()
    {
        await Load();
        EntityUid crate = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFSeedbed", _map.Local(3, 0));
            var crop = SEntMan.SpawnAttachedTo("CFPlantCabbage", _map.Local(3, 0));
            SEntMan.GetComponent<Content.Shared.CF.Farming.CFPlantComponent>(crop).GrowthLevel = 1f;
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            Tribe(out _, bare: true);
        });

        var stored = await Until(90, () =>
        {
            foreach (var item in SEntMan.GetComponent<Content.Shared.Storage.StorageComponent>(crate).Container.ContainedEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "CFFoodCabbage")
                    return true;
            }

            return false;
        });
        Assert.That(stored, "It should have picked the ripe cabbage and carried a head of it to the crate.");
    }

    private bool Exists(string prototype)
    {
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                return true;
        }

        return false;
    }

    [Test]
    public async Task ADryPlotIsLookedAtAndThenWatered()
    {
        await Load();
        EntityUid plot = default;
        EntityUid crop = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            plot = DrySeedbed(_map.Local(4, 0), out crop);
            SEntMan.SpawnAttachedTo("CFStoneWell", _map.Local(6, 1));
            SEntMan.SpawnAttachedTo("CFBucket", _map.Local(2, 0));
            Tribe(out tribe);
            Assert.That(tribe.Comp.Plots, Does.Contain(plot));
            Assert.That(tribe.Comp.Waters, Has.Count.EqualTo(1), "The well should count as the tribe's water.");
        });

        var looked = await Until(30, () => tribe.Comp.Soil.ContainsKey(plot));
        Assert.That(looked, "Nobody had looked at the plot, so the kobold should have gone to.");

        var watered = await Until(60, () => Watered(crop));
        Assert.That(watered, "It saw the crop was dry, so it should have fetched the bucket, filled it at the well and poured it.");
    }

    [Test]
    public async Task AThirstyMemberDrinksAtTheWell()
    {
        await Load();
        EntityUid kobold = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("CFStoneWell", _map.Local(5, 1));
            kobold = Tribe(out _);
            var satiation = SEntMan.GetComponent<SatiationComponent>(kobold);
            Satiation.SetValue((kobold, satiation), SatiationSystem.Thirst, 5f);
        });

        var start = 0f;
        await Server.WaitPost(() => start = Tribes.Share(kobold, SatiationSystem.Thirst) ?? 1f);
        var drank = await Until(60, () => (Tribes.Share(kobold, SatiationSystem.Thirst) ?? 0f) > start + 0.1f);
        Assert.That(drank, "A thirsty kobold should have walked to the tribe's well and drunk from it.");
    }

    /// <summary>The whole tribe: the trapper leads as the most skilled, and everyone lives by the tribe's goals.</summary>
    [Test]
    public async Task TheMostSkilledLeadsAndEveryMemberLivesAsTheTribeDoes()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var spawner = SEntMan.SpawnAttachedTo("CFEncounterSpawnerKoboldTribe", _map.Local(3, 0));
            var group = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(spawner);
            SEntMan.System<CFGOAPEncounterSystem>().Spawn((spawner, group));
            var tribe = SEntMan.GetComponent<CFGOAPTribeComponent>(spawner);

            Assert.That(group.Members, Has.Count.EqualTo(6));
            Assert.That(tribe.Leader, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(tribe.Leader!.Value).EntityPrototype?.ID, Is.EqualTo("CFMobKoboldTrapper"));
            Assert.That(SEntMan.GetComponent<CFGOAPSocialComponent>(tribe.Leader.Value).Role, Is.EqualTo("Chief"));

            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var member in group.Members)
            {
                var goap = SEntMan.GetComponent<CFGOAPComponent>(member);
                Assert.That(goap.NeverSleeps, "A tribe lives on with nobody watching.");
                Assert.That(goap.Goals, Does.Contain(new Robust.Shared.Prototypes.ProtoId<Content.Shared.CF.GOAP.CFGOAPGoalPrototype>("Eat")));
                var farms = goap.Goals.Contains(new Robust.Shared.Prototypes.ProtoId<Content.Shared.CF.GOAP.CFGOAPGoalPrototype>("TendCrops"));
                Assert.That(farms, Is.EqualTo(SEntMan.GetComponent<CFGOAPSocialComponent>(member).Job == CFTribeJob.Farmer), "Only the farmer tends crops.");
                Assert.That(goap.Actions, Does.Contain(new Robust.Shared.Prototypes.ProtoId<Content.Shared.CF.GOAP.CFGOAPActionPrototype>("Parley")));
                Assert.That(names.Add(SEntMan.GetComponent<CFGOAPSocialComponent>(member).Name), "Every member has a name of its own.");
            }
        });

        // A minute of the tribe's life throws nothing.
        await Pair.RunTicksSync(Timing.TickRate * 60);
    }

    /// <summary>
    /// The whole way to a language model and back, against a stand-in server that answers as llama.cpp's does. By its
    /// own rules a hungry tribe talks first. Here the model says to defend the nest, and the leader's answer wins.
    /// </summary>
    [Test]
    public async Task TheLeaderTakesTheModelsAnswerOverItsOwnRules()
    {
        await Load();

        using var listener = new System.Net.HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        string asked = null;
        var serving = Task.Run(async () =>
        {
            // The first question may be an idle one from before the stranger came. Every one gets the same answer,
            // and only the one that names the stranger can act on it.
            while (true)
            {
            var context = await listener.GetContextAsync();
            string body;
            using (var reader = new System.IO.StreamReader(context.Request.InputStream))
            {
                body = await reader.ReadToEndAsync();
            }

            if (body.Contains("Adventurer_1"))
                asked = body;

            const string answer = "{\"goal\": \"DefendNest\", \"target\": \"Adventurer_1\", \"utterance\": \"Out of our nest!\"}";
            var reply = System.Text.Json.JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content = answer } } } });
            var bytes = System.Text.Encoding.UTF8.GetBytes(reply);
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
            }
        });

        EntityUid hero = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            Config.SetCVar(Content.Shared.CF.CFCVars.SocietyLlmUrl, $"http://127.0.0.1:{port}/v1/chat/completions");
            Config.SetCVar(Content.Shared.CF.CFCVars.SocietyLlm, true);
            Tribe(out tribe, hunger: 0.2f);
            hero = SEntMan.SpawnAttachedTo("CFSocietyTestHero", _map.Local(6, 0));
        });

        try
        {
            // The answer comes back on another thread, in real time, so the game is given real time to get it.
            var hostile = false;
            for (var i = 0; i < 200 && !hostile; i++)
            {
                await Pair.RunTicksSync(5);
                await Task.Delay(50);
                await Server.WaitPost(() => hostile = Tribes.Stance(tribe.Comp, hero) == CFTribeStance.Hostile);
            }

            Assert.That(asked, Is.Not.Null, "The leader should have asked about the stranger.");
            Assert.That(asked, Does.Contain("\"grammar\""), "The question carries the grammar that limits the answer.");
            Assert.That(asked, Does.Contain("Adventurer_1"), "The stranger is named, so the answer can point at them.");
            Assert.That(hostile, "The model told the leader to defend the nest, so the tribe should have stopped talking.");
        }
        finally
        {
            await Server.WaitPost(() => Config.SetCVar(Content.Shared.CF.CFCVars.SocietyLlm, false));
            listener.Stop();
        }
    }

    /// <summary>
    /// Against the real model, started with <c>./runllm.sh</c>. Only runs when asked for by name, because it needs
    /// that server and takes as long as the model does.
    /// </summary>
    [Test, Explicit]
    public async Task ARealModelAnswersTheLeader()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            Config.SetCVar(Content.Shared.CF.CFCVars.SocietyLlm, true);
            Tribe(out tribe, hunger: 0.2f);
            SEntMan.SpawnAttachedTo("CFSocietyTestHero", _map.Local(6, 0));
        });

        try
        {
            for (var i = 0; i < 600 && tribe.Comp.Answers < 2; i++)
            {
                await Pair.RunTicksSync(3);
                await Task.Delay(100);
            }

            await TestContext.Out.WriteLineAsync($"Questions {tribe.Comp.Questions}, answers {tribe.Comp.Answers}, last: {tribe.Comp.LastAnswer}");
            Assert.That(tribe.Comp.Answers, Is.GreaterThanOrEqualTo(2), "The model should have given answers the game could use.");
        }
        finally
        {
            await Server.WaitPost(() => Config.SetCVar(Content.Shared.CF.CFCVars.SocietyLlm, false));
        }
    }

    /// <summary>
    /// A stranger's words reach the tribe's memory, and so the question to the model, when the kobold knows the
    /// language. In a tongue it does not know, it only remembers being spoken to.
    /// </summary>
    [Test]
    public async Task AStrangersWordsAreRememberedInALanguageTheKoboldKnows()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid draconic = default;
        EntityUid common = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            kobold = Tribe(out tribe);
            draconic = SEntMan.SpawnAttachedTo("CFSocietyTestHeroDraconic", _map.Local(3, 0));
            common = SEntMan.SpawnAttachedTo("CFSocietyTestHeroCommon", _map.Local(4, 0));
        });

        var chat = SEntMan.System<Content.Server.Chat.Systems.ChatSystem>();
        await Server.WaitPost(() =>
        {
            chat.TrySendInGameICMessage(draconic, "We bring bread for the tribe", Content.Shared.Chat.InGameICChatType.Speak,
                Content.Shared.Chat.ChatTransmitRange.Normal, ignoreActionBlocker: true);
            chat.TrySendInGameICMessage(common, "Stand aside, lizards", Content.Shared.Chat.InGameICChatType.Speak,
                Content.Shared.Chat.ChatTransmitRange.Normal, ignoreActionBlocker: true);
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.System<CFSocietyAdvisorSystem>().Describe(tribe, (kobold, SEntMan.GetComponent<CFGOAPSocialComponent>(kobold)), out var labels);
            var memory = string.Join(" | ", state.Memory);
            var draconicLabel = tribe.Comp.Strangers[draconic].Label;
            var commonLabel = tribe.Comp.Strangers[common].Label;
            Assert.That(memory, Does.Contain($"{draconicLabel} said to us: 'We bring bread for the tribe'"), memory);
            Assert.That(memory, Does.Contain($"{commonLabel} spoke to us in a tongue we do not know."), memory);
            Assert.That(memory, Does.Not.Contain("Stand aside"), "Common is not a language the kobold knows.");
            Assert.That(labels[draconicLabel], Is.EqualTo(draconic), "The question names the speaker under the label the memory uses.");
            Assert.That(state.Heard, Is.EqualTo($"{commonLabel} spoke to us in a tongue we do not know."), "The last thing said is what the model answers.");
            Assert.That(labels[commonLabel], Is.EqualTo(common));
        });
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint) probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Test]
    public async Task AStrangerCanRequestPassageInDraconicUntilTheyAttack()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var kobold = Tribe(out var tribe, hunger: 0.2f, bare: true);
            var position = SEntMan.GetComponent<TransformComponent>(kobold).Coordinates;
            var hero = SEntMan.SpawnAttachedTo("CFSocietyTestHeroDraconic", position);
            var other = SEntMan.SpawnAttachedTo("CFSocietyTestHeroCommon", position);
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Charisma] = 100;
            Assert.That(Tribes.Meet(tribe, kobold, hero), Is.EqualTo(CFTribeStance.Parley));
            Assert.That(Tribes.Meet(tribe, kobold, other), Is.EqualTo(CFTribeStance.Parley));
            Assert.That(system.Impress(other, kobold), Is.False);
            Assert.That(system.RequestPassage(hero, kobold), Is.False);
            Assert.That(system.Impress(hero, kobold));
            Assert.That(system.Attitude(hero, kobold), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(kobold);
            brain.Target = hero;
            var verbs = SEntMan.System<SharedVerbSystem>();
            var passage = verbs.GetLocalVerbs(kobold, hero, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("cf-attitude-passage"));
            passage.Act();
            Assert.That(verbs.GetLocalVerbs(kobold, hero, typeof(InteractionVerb))
                .All(v => v.Text != Loc.GetString("cf-attitude-passage")));
            Assert.That(Tribes.AtPeaceWith(kobold, hero));
            Assert.That(Tribes.AtPeaceWith(kobold, other), Is.False);
            Assert.That(tribe.Comp.Strangers[hero].PeaceUntil, Is.GreaterThanOrEqualTo(Timing.CurTime + tribe.Comp.PeaceTime));
            Assert.That(brain.Target, Is.Null);
            Assert.That(system.RequestPassage(hero, kobold), Is.False);
            var hit = new CFDamagedEvent(hero, 1);
            SEntMan.EventBus.RaiseLocalEvent(kobold, ref hit);
            Assert.That(system.Attitude(hero, kobold), Is.EqualTo(CFNpcAttitude.Hostile));
            Assert.That(Tribes.AtPeaceWith(kobold, hero), Is.False);
            Assert.That(system.RequestPassage(hero, kobold), Is.False);
        });
    }

    [Test]
    public async Task AStrangerIsAskedForFoodAndFoodBuysPeace()
    {
        await Load();
        EntityUid kobold = default;
        EntityUid hero = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            // Hungry, so it talks first even to someone standing in its nest.
            kobold = Tribe(out tribe, hunger: 0.2f);
            hero = SEntMan.SpawnAttachedTo("CFSocietyTestHero", _map.Local(6, 0));
        });

        var goap = SEntMan.GetComponent<CFGOAPComponent>(kobold);
        var met = await Until(10, () => Tribes.Stance(tribe.Comp, hero) != null);
        Assert.That(met, "The kobold should have seen the stranger.");

        await Pair.RunTicksSync(Timing.TickRate * 4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Tribes.Stance(tribe.Comp, hero), Is.EqualTo(CFTribeStance.Parley));
            Assert.That(goap.Goal?.Id, Is.EqualTo("Parley"), "It should be standing off and talking, not fighting.");
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.EqualTo(1000), "Nobody is hurt while they talk.");
        });

        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var bread = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(6, 0));
            Assert.That(hands.TryPickupAnyHand(hero, bread, checkActionBlocker: false));
            Assert.That(hands.TryDrop(hero, bread, checkActionBlocker: false));
            Assert.That(Tribes.Stance(tribe.Comp, hero), Is.EqualTo(CFTribeStance.Peace), "Food dropped in front of the tribe is tribute.");
        });

        await Pair.RunTicksSync(Timing.TickRate * 3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(goap.Target, Is.Not.EqualTo(hero), "Whoever paid is left alone.");
            Assert.That(goap.Goal?.Id, Is.Not.EqualTo("KillTarget"));
            Assert.That(goap.Goal?.Id, Is.Not.EqualTo("Parley"));
        });

        // Blood settles it, whatever was paid.
        await Server.WaitPost(() =>
        {
            var hit = new CFDamagedEvent(hero, 1);
            SEntMan.EventBus.RaiseLocalEvent(kobold, ref hit);
            Assert.That(Tribes.Stance(tribe.Comp, hero), Is.EqualTo(CFTribeStance.Hostile));
            Assert.That(Tribes.TrySetStance(tribe.Comp, hero, CFTribeStance.Parley), Is.False, "A leader cannot talk its way back from that.");
        });
    }
}
