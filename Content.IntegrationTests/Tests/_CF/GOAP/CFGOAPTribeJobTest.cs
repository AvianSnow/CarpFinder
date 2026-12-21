using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.GOAP.DecisionLog;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CCVar;
using Content.Shared.CF.GOAP;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// A tribe's jobs: the leader gives each member one, aloud, each brain carries only its job's work, and the leader does
/// what nobody does. No language model runs here.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPTribeSystem))]
public sealed class CFGOAPTribeJobTest : CFGOAPLoggedTest
{
    // The arena has no clear floor wider than this strip. Spots off it serve only to measure distances.
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);
    private static readonly ProtoId<Content.Shared.Tag.TagPrototype> RawTag = "Raw";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: encounter
  id: CFTribeJobTestTribe
  tribe: true
  mobs:
  - CFKoboldWarrior
  count: 1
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
    /// A tribe, everyone fed and watered. With no <paramref name="mobs"/> it is the kobold tribe as its spawner makes
    /// it: a trapper and five warriors. Otherwise that many of the mob, with nothing laid down beside them.
    /// </summary>
    private List<EntityUid> Spawn(out Entity<CFGOAPTribeComponent> tribe, string mobs = null, int amount = 0)
    {
        var spawner = SEntMan.SpawnAttachedTo("CFEncounterSpawner", _map.Local(0, 0));
        var group = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(spawner);
        group.Encounter = mobs == null ? "KoboldTribe" : "CFTribeJobTestTribe";
        if (mobs != null)
        {
            group.Mobs = mobs;
            group.Amount = amount;
        }

        SEntMan.System<CFGOAPEncounterSystem>().Spawn((spawner, group));
        tribe = (spawner, SEntMan.GetComponent<CFGOAPTribeComponent>(spawner));
        tribe.Comp.Appetite = 1f;

        var members = group.Members.ToList();
        foreach (var member in members)
        {
            Feed(member);
            SEntMan.System<SharedPhysicsSystem>().WakeBody(member);
            SEntMan.System<CFGOAPDriverSystem>().Wake(member);
        }

        return members;
    }

    private void Feed(EntityUid uid)
    {
        var satiation = SEntMan.GetComponent<SatiationComponent>(uid);
        Satiation.SetValue((uid, satiation), SatiationSystem.Hunger, (float) (Satiation.GetMaximumValue((uid, satiation), SatiationSystem.Hunger) ?? 100));
        Satiation.SetValue((uid, satiation), SatiationSystem.Thirst, (float) (Satiation.GetMaximumValue((uid, satiation), SatiationSystem.Thirst) ?? 100));
    }

    private bool Wants(EntityUid uid, string goal)
    {
        return SEntMan.GetComponent<CFGOAPComponent>(uid).Goals.Any(g => g.Id == goal);
    }

    private bool Can(EntityUid uid, string action)
    {
        return SEntMan.GetComponent<CFGOAPComponent>(uid).Actions.Any(a => a.Id == action);
    }

    private CFTribeJob Job(EntityUid uid)
    {
        return SEntMan.GetComponent<CFGOAPSocialComponent>(uid).Job;
    }

    private static EntityUid Holder(List<EntityUid> members, Func<EntityUid, CFTribeJob> job, CFTribeJob wanted)
    {
        return members.Single(member => job(member) == wanted);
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
    public async Task TheLeaderGivesEachWarriorAJob()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = Spawn(out var tribe);
            Assert.That(members, Has.Count.EqualTo(6));
            var leader = tribe.Comp.Leader!.Value;
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(leader).EntityPrototype?.ID, Is.EqualTo("CFMobKoboldTrapper"));
            Assert.That(Job(leader), Is.EqualTo(CFTribeJob.None), "The leader leads.");

            var jobs = members.Where(m => m != leader).Select(Job).ToList();
            Assert.That(jobs, Is.EquivalentTo(new[] { CFTribeJob.Farmer, CFTribeJob.Cook, CFTribeJob.Gatherer, CFTribeJob.Builder, CFTribeJob.Guard }));

            foreach (var member in members)
            {
                Assert.That(Wants(member, "Eat"), "Everyone eats.");
                Assert.That(Wants(member, "TendCrops"), Is.EqualTo(Job(member) == CFTribeJob.Farmer), "Only the farmer tends crops.");
                Assert.That(Wants(member, "KeepNest"), "Everyone sees to its chores: which ones is up to its job.");
                Assert.That(Can(member, "Patrol"), Is.EqualTo(Job(member) == CFTribeJob.Guard), "Only the guard patrols.");
            }
        });
    }

    [Test]
    public async Task AKoboldAloneDoesEverything()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var kobold = Spawn(out _, "CFKoboldWarrior", 1)[0];
            Assert.That(Wants(kobold, "TendCrops") && Wants(kobold, "StockFood") && Wants(kobold, "KeepNest"));
            Assert.That(Can(kobold, "TakeIngredient") && Can(kobold, "StoreFood") && Can(kobold, "Harvest"));
            Assert.That(Can(kobold, "Patrol"), Is.False, "A leader does not walk the edge.");
            Assert.That(Can(kobold, "DeliverFood"), Is.False, "It works food before it stores it.");
        });
    }

    [Test]
    public async Task WhenTheFarmerDiesTheLeaderCoversAndAGuardIsToldToFarm()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        List<EntityUid> members = default!;
        EntityUid leader = default;
        EntityUid guard = default;
        await Server.WaitPost(() =>
        {
            members = Spawn(out tribe);
            leader = tribe.Comp.Leader!.Value;
            guard = Holder(members, Job, CFTribeJob.Guard);
            SEntMan.DeleteEntity(Holder(members, Job, CFTribeJob.Farmer));
        });

        await Pair.RunTicksSync(Timing.TickRate);
        await Server.WaitAssertion(() => Assert.That(Wants(leader, "TendCrops"), "With the farmer gone, the leader farms."));

        var told = await Until(10, () => Job(guard) == CFTribeJob.Farmer);
        Assert.That(told, "The leader should have told the guard to farm.");
        await Server.WaitAssertion(() => Assert.That(Wants(leader, "TendCrops"), Is.False, "Now the guard farms, the leader no longer does."));
    }

    [Test]
    public async Task ANewLeaderKeepsItsJobAndCoversWhatIsEmpty()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            Spawn(out tribe);
            SEntMan.DeleteEntity(tribe.Comp.Leader!.Value);
        });

        var elected = await Until(5, () => tribe.Comp.Leader is { } l && SEntMan.EntityExists(l) && SEntMan.GetComponent<MetaDataComponent>(l).EntityPrototype?.ID == "CFKoboldWarrior");
        Assert.That(elected, "A warrior should lead once the trapper is gone.");
        await Server.WaitAssertion(() =>
        {
            var leader = tribe.Comp.Leader!.Value;
            var job = Job(leader);
            Assert.That(job, Is.Not.EqualTo(CFTribeJob.None), "It keeps the job it had.");
            Assert.That(SEntMan.GetComponent<CFGOAPSocialComponent>(leader).Role, Is.EqualTo("Chief"));
            foreach (var goal in CFTribeJobs.Goals(job))
            {
                Assert.That(Wants(leader, goal), $"It still does its own job's {goal}.");
            }

            foreach (var other in CFTribeJobs.Order)
            {
                if (other == job)
                    continue;

                foreach (var goal in CFTribeJobs.Goals(other))
                {
                    if (!CFTribeJobs.Goals(job).Contains(goal))
                        Assert.That(Wants(leader, goal), Is.False, $"Every job is held, so it does not cover {other}.");
                }
            }
        });
    }

    /// <summary>
    /// Two warriors with a burning stock bonfire and a crate beside them. The leader's brain is paused, so only the
    /// other works, and it holds <paramref name="job"/>.
    /// </summary>
    private EntityUid Worker(CFTribeJob job, out Entity<CFGOAPTribeComponent> tribe, out EntityUid crate)
    {
        SEntMan.SpawnAttachedTo("Bonfire", _map.Local(4, 1));
        crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
        var members = Spawn(out tribe, "CFKoboldWarrior", 2);
        var leader = tribe.Comp.Leader!.Value;
        SEntMan.GetComponent<CFGOAPComponent>(leader).Paused = true;
        // Out of the way: standing still in the three-tile strip, it walls the worker in, which keeps its distance.
        SEntMan.System<SharedMapSystem>().CreateMap(out var aside);
        SEntMan.System<SharedTransformSystem>().SetMapCoordinates(leader, new MapCoordinates(System.Numerics.Vector2.Zero, aside));
        var worker = members.Single(m => m != leader);
        Tribes.ApplyJob(tribe, worker, job);
        return worker;
    }

    private bool Contains(EntityUid crate, EntityUid item)
    {
        return SEntMan.GetComponent<Content.Shared.Storage.StorageComponent>(crate).Container.Contains(item);
    }

    [Test]
    public async Task AFarmerStoresRawMeatAsItIs()
    {
        await Load();
        EntityUid crate = default;
        EntityUid meat = default;
        await Server.WaitPost(() =>
        {
            Worker(CFTribeJob.Farmer, out _, out crate);
            // On the middle row: the strip's outer rows border the arena's lava, and food beside lava is not fetched.
            meat = SEntMan.SpawnAttachedTo("FoodMeat", _map.Local(1, 0));
        });

        var stored = await Until(60, () => !SEntMan.Deleted(meat) && Contains(crate, meat));
        Assert.That(stored, "The farmer should have carried the raw meat to the crate as it was.");
    }

    [Test]
    public async Task TheCookTakesItOutCooksItAndPutsItBack()
    {
        await Load();
        EntityUid crate = default;
        EntityUid dough = default;
        await Server.WaitPost(() =>
        {
            // Dough goes straight on the fire. Stock raw meat is cut first, and this tribe has no knife.
            Worker(CFTribeJob.Cook, out var tribe, out crate);
            dough = SEntMan.SpawnAttachedTo("CFFoodDoughMedium", _map.Local(5, 1));
            SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>().Insert(crate, dough, out _);
            Tribes.Survey(tribe);
        });

        var tags = SEntMan.System<Content.Shared.Tag.TagSystem>();
        var cooked = await Until(90, () =>
        {
            if (!SEntMan.Deleted(dough))
                return false;

            foreach (var item in SEntMan.GetComponent<Content.Shared.Storage.StorageComponent>(crate).Container.ContainedEntities)
            {
                if (Tribes.IsEdible(item) && Tribes.Stage(item) != CFFoodStage.Cook && !tags.HasTag(item, RawTag))
                    return true;
            }

            return false;
        });

        Assert.That(cooked, "The cook should have taken the dough out, baked it at the fire and put it back.");
    }

    [Test]
    public async Task ACookDoesNotTakeOutWhatIsReadyToEat()
    {
        await Load();
        EntityUid crate = default;
        EntityUid slice = default;
        EntityUid cook = default;
        var free = 0;
        await Server.WaitPost(() =>
        {
            cook = Worker(CFTribeJob.Cook, out var tribe, out crate);
            // A warrior holds its spear: what counts is that it took nothing more.
            free = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().CountFreeHands(cook);
            slice = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", _map.Local(5, 1));
            SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>().Insert(crate, slice, out _);
            Tribes.Survey(tribe);
        });

        await Pair.RunTicksSync(Timing.TickRate * 20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Contains(crate, slice), "Bread ready to eat stays in the crate.");
            Assert.That(SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().CountFreeHands(cook),
                Is.EqualTo(free), "The cook took nothing out.");
        });
    }

    /// <summary>The whole kobold tribe with a crate at the nest and every brain paused, so nobody walks: only the rules are tested.</summary>
    private List<EntityUid> StillTribe(out Entity<CFGOAPTribeComponent> tribe, out EntityUid crate)
    {
        crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(0, 1));
        var members = Spawn(out tribe);
        foreach (var member in members)
        {
            SEntMan.GetComponent<CFGOAPComponent>(member).Paused = true;
        }

        Tribes.Survey(tribe);
        return members;
    }

    private EntityUid Hostile(Entity<CFGOAPTribeComponent> tribe, EntityCoordinates where)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", where);
        tribe.Comp.Strangers[hero] = new CFTribeStranger { Stance = CFTribeStance.Hostile, Label = "Adventurer_9" };
        return hero;
    }

    private void Put(EntityUid uid, EntityCoordinates where)
    {
        SEntMan.System<SharedTransformSystem>().SetCoordinates(uid, where);
    }

    [Test]
    public async Task AFarAwayHostileIsTheGuardsToFight()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out var tribe, out _);
            var farmer = Holder(members, Job, CFTribeJob.Farmer);
            var cook = Holder(members, Job, CFTribeJob.Cook);
            var guard = Holder(members, Job, CFTribeJob.Guard);
            var hero = Hostile(tribe, _map.Local(0, 0).Offset(new System.Numerics.Vector2(9, 0)));

            Assert.That(Tribes.Ignores(farmer, hero), "The farmer goes on farming.");
            Assert.That(Tribes.Ignores(cook, hero), "So does the cook.");
            Assert.That(Tribes.Ignores(guard, hero), Is.False, "The guard goes for it.");
            Assert.That(Tribes.Ignores(tribe.Comp.Leader!.Value, hero), Is.False, "So does the leader.");
        });
    }

    [Test]
    public async Task AnyoneFightsWhatComesCloseOrHurtsThem()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out var tribe, out var crate);
            var farmer = Holder(members, Job, CFTribeJob.Farmer);
            Put(farmer, _map.Local(0, -3));
            var far = _map.Local(0, 0).Offset(new System.Numerics.Vector2(9, 0));
            var hero = Hostile(tribe, far);
            Assert.That(Tribes.Ignores(farmer, hero), "Far from the farmer and the chest, it is the guards'.");

            Put(hero, _map.Local(0, -3).Offset(new System.Numerics.Vector2(4, 0)));
            Assert.That(Tribes.Ignores(farmer, hero), Is.False, "Four tiles from the farmer, the farmer fights.");

            Put(farmer, _map.Local(0, -3).Offset(new System.Numerics.Vector2(-9, 0)));
            Put(hero, _map.Local(0, 1).Offset(new System.Numerics.Vector2(4, 0)));
            Assert.That(Tribes.Ignores(farmer, hero), Is.False, "Four tiles from the chest, everyone fights.");

            Put(hero, far);
            SEntMan.GetComponent<CFGOAPSocialComponent>(farmer).Attackers.Add(hero);
            Assert.That(Tribes.Ignores(farmer, hero), Is.False, "Whoever hurt it, it fights.");
        });
    }

    [Test]
    public async Task OnlyTheGathererHunts()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out var tribe, out _);
            var farmer = Holder(members, Job, CFTribeJob.Farmer);
            var gatherer = Holder(members, Job, CFTribeJob.Gatherer);
            var guard = Holder(members, Job, CFTribeJob.Guard);
            var pig = SEntMan.SpawnAttachedTo("MobPig", _map.Local(0, 0).Offset(new System.Numerics.Vector2(3, 0)));
            Put(farmer, _map.Local(0, 0));

            Assert.That(Tribes.Meet(tribe, gatherer, pig), Is.EqualTo(CFTribeStance.Hostile), "With nothing stored, the tribe wants food.");
            Assert.That(Tribes.Ignores(gatherer, pig), Is.False, "The gatherer hunts it.");
            Assert.That(Tribes.Ignores(farmer, pig), "The farmer leaves it be.");
            Assert.That(Tribes.Ignores(guard, pig), "So does the guard.");

            tribe.Comp.Strangers[pig].Settled = true;
            Assert.That(Tribes.Ignores(farmer, pig), Is.False, "Once it drew blood, it is an enemy like any other.");
            Assert.That(Tribes.Ignores(guard, pig), Is.False);
        });
    }

    [Test]
    public async Task AKoboldAloneIgnoresNoEnemy()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var kobold = Spawn(out var tribe, "CFKoboldWarrior", 1)[0];
            SEntMan.GetComponent<CFGOAPComponent>(kobold).Paused = true;
            var hero = Hostile(tribe, _map.Local(0, 0).Offset(new System.Numerics.Vector2(9, 0)));
            var pig = SEntMan.SpawnAttachedTo("MobPig", _map.Local(3, 0));
            Tribes.Meet(tribe, kobold, pig);

            Assert.That(Tribes.Ignores(kobold, hero), Is.False, "It leads, so it fights.");
            Assert.That(Tribes.Ignores(kobold, pig), Is.False, "Nobody else gathers, so it hunts.");
        });
    }

    [Test]
    public async Task ADeletedAttackerIsForgotten()
    {
        await Load();
        EntityUid farmer = default;
        await Server.WaitPost(() =>
        {
            var members = StillTribe(out var tribe, out _);
            farmer = Holder(members, Job, CFTribeJob.Farmer);
            var hero = Hostile(tribe, _map.Local(0, 0).Offset(new System.Numerics.Vector2(9, 0)));
            SEntMan.GetComponent<CFGOAPSocialComponent>(farmer).Attackers.Add(hero);
            SEntMan.DeleteEntity(hero);
        });

        await Pair.RunTicksSync(Timing.TickRate * 2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CFGOAPSocialComponent>(farmer).Attackers, Is.Empty));
    }

    [Test]
    public async Task ADeletedStrangerIsIgnoredWithoutAnError()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out var tribe, out _);
            var farmer = Holder(members, Job, CFTribeJob.Farmer);
            var hero = Hostile(tribe, _map.Local(0, 0).Offset(new System.Numerics.Vector2(9, 0)));
            SEntMan.DeleteEntity(hero);

            // The record is only pruned at the next upkeep: until then a think may still ask about it.
            Assert.That(tribe.Comp.Strangers.ContainsKey(hero));
            Assert.That(Tribes.Ignores(farmer, hero), "Something gone is nobody's to fight.");
        });
    }

    [Test]
    public async Task AFarmerMadeAGuardStopsWanderingAndPatrols()
    {
        await Load();
        EntityUid member = default;
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out var tribe, out _);
            member = Holder(members, Job, CFTribeJob.Farmer);
            var goap = SEntMan.GetComponent<CFGOAPComponent>(member);
            goap.Goal = "Idle";
            goap.Plan = new List<ProtoId<CFGOAPActionPrototype>> { "Wander" };
            goap.Step = 0;

            Tribes.ApplyJob(tribe, member, CFTribeJob.Guard);
            Assert.That(goap.Goal, Is.Null, "A new job forgets the goal, so the next think plans again.");
        });
    }

    [Test]
    public async Task AGuardWalksTheEdgeOfTheNest()
    {
        await Load();
        EntityUid guard = default;
        Entity<CFGOAPTribeComponent> tribe = default;
        await Server.WaitPost(() =>
        {
            // Every job that brings food is held, or the leader would soon tell the guard to take one up.
            var members = Spawn(out tribe, "CFKoboldWarrior", 5);
            var leader = tribe.Comp.Leader!.Value;
            var others = members.Where(m => m != leader).ToList();
            guard = others[0];
            // The nest in the middle of the strip: the ring's spots east and west of it lie on clear floor.
            tribe.Comp.Nest = _map.Local(3, 0);
            tribe.Comp.NestTiles = 4f;
            tribe.Comp.PatrolShare = 0.6f;
            Tribes.ApplyJob(tribe, guard, CFTribeJob.Guard);
            Tribes.ApplyJob(tribe, others[1], CFTribeJob.Farmer);
            Tribes.ApplyJob(tribe, others[2], CFTribeJob.Cook);
            Tribes.ApplyJob(tribe, others[3], CFTribeJob.Gatherer);
            foreach (var member in members.Where(m => m != guard))
            {
                SEntMan.GetComponent<CFGOAPComponent>(member).Paused = true;
            }
        });

        var social = SEntMan.GetComponent<CFGOAPSocialComponent>(guard);
        var first = social.PatrolIndex;
        var moved = await Until(45, () => social.PatrolIndex != first);
        Assert.That(moved, "The guard should have set off for a spot on the ring.");

        var second = social.PatrolIndex;
        var arrived = await Until(45, () => social.PatrolIndex != second);
        Assert.That(arrived, "And then for the next one.");

        await Server.WaitAssertion(() =>
        {
            var nest = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(tribe.Comp.Nest!.Value);
            var here = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(guard);
            var distance = (here.Position - nest.Position).Length();
            Assert.That(distance, Is.InRange(1.4f, 3.4f), "It stood on the ring before setting off again.");
        });
    }

    [Test]
    public async Task TheModelCannotSendAGuardFarming()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var members = StillTribe(out _, out _);
            var goap = (EntityUid uid) => SEntMan.GetComponent<CFGOAPComponent>(uid);
            var gatherer = goap(Holder(members, Job, CFTribeJob.Gatherer));
            gatherer.Facts |= (ulong) Content.Shared.CF.GOAP.CFGOAPFact.LooseFood;

            Assert.That(CFSocietyAdvisorSystem.GatherGoal(goap(Holder(members, Job, CFTribeJob.Guard))), Is.Null, "A guard gathers nothing.");
            Assert.That(CFSocietyAdvisorSystem.GatherGoal(goap(Holder(members, Job, CFTribeJob.Farmer)))?.Id, Is.EqualTo("TendCrops"));
            Assert.That(CFSocietyAdvisorSystem.GatherGoal(gatherer)?.Id, Is.EqualTo("StockFood"));
        });
    }

    [Test]
    public async Task AJobPromisedOutOfEarshotWaits()
    {
        await Load();
        Entity<CFGOAPTribeComponent> tribe = default;
        EntityUid far = default;
        CFTribeJob before = default;
        await Server.WaitPost(() =>
        {
            var members = Spawn(out tribe, "CFKoboldWarrior", 2);
            far = members.Single(m => m != tribe.Comp.Leader);
            before = Job(far);
            SEntMan.GetComponent<CFGOAPComponent>(far).Paused = true;
            // Another, empty map is out of earshot whatever the distance, and has nothing on it to hurt the kobold.
            SEntMan.System<SharedMapSystem>().CreateMap(out var elsewhere);
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(far, new MapCoordinates(System.Numerics.Vector2.Zero, elsewhere));
            // Cook, not Guard: with a guard promised and nobody farming, the leader would take the guard for a farmer again.
            Tribes.Promise(tribe, far, CFTribeJob.Cook);
        });

        await Pair.RunTicksSync(Timing.TickRate * 5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Job(far), Is.EqualTo(before), "Out of earshot, it has not heard.");
            Assert.That(SEntMan.GetComponent<CFGOAPSocialComponent>(far).Promised, Is.EqualTo(CFTribeJob.Cook));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(far, _map.Local(1, 0));
        });

        var told = await Until(5, () => Job(far) == CFTribeJob.Cook);
        Assert.That(told, "Back beside the leader, it should be told.");
    }
}
