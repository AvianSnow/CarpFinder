using System.Collections.Generic;
using System.Linq;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.GOAP;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Quests;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Languages;
using Content.Server.CF.Shop;
using Content.Server.Station.Systems;
using Content.Shared.Maps;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.SSDIndicator;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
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

    [TestCase(CFNpcAttitude.Indifferent, CFDegree.CriticalFailure, CFNpcAttitude.Unfriendly)]
    [TestCase(CFNpcAttitude.Indifferent, CFDegree.Failure, CFNpcAttitude.Indifferent)]
    [TestCase(CFNpcAttitude.Indifferent, CFDegree.Success, CFNpcAttitude.Friendly)]
    [TestCase(CFNpcAttitude.Unfriendly, CFDegree.CriticalSuccess, CFNpcAttitude.Friendly)]
    [TestCase(CFNpcAttitude.Friendly, CFDegree.CriticalSuccess, CFNpcAttitude.Helpful)]
    [TestCase(CFNpcAttitude.Hostile, CFDegree.CriticalFailure, CFNpcAttitude.Hostile)]
    public void ImpressionMovesAttitudeByDegree(CFNpcAttitude before, CFDegree roll, CFNpcAttitude after)
    {
        Assert.That(CFNpcAttitudes.Impress(before, roll), Is.EqualTo(after));
    }

    private EntityUid Speaker()
    {
        var user = Human();
        SEntMan.EnsureComponent<CFLanguagesComponent>(user).Known.Add("Common");
        SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Charisma] = 100;
        return user;
    }

    [Test]
    public async Task GladHandAllowsOneFullConversationAfterAnImmediateFailure()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = Keeper();
            user = Speaker();
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFGladHand"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(user);
            scores.AbilityModifiers[CFAbility.Charisma] = -100;
            var quick = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("cf-attitude-quick"));
            quick.Act();
            var first = SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user];
            Assert.That(first.CanRetry);
            scores.AbilityModifiers[CFAbility.Charisma] = 100;
            Assert.That(system.StartImpression(user, target));
            Assert.That(system.Attitude(user, target), Is.LessThan(CFNpcAttitude.Friendly));
        });
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1f);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, target), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(system.StartImpression(user, target), Is.False);
        });
    }

    [Test]
    public async Task GroupImpressionUsesOneResultAndOnlyTheOriginalListeners()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid first = default, second = default, user = default;
        await Server.WaitAssertion(() =>
        {
            first = Keeper();
            second = SEntMan.SpawnAttachedTo("CFMobUristShopkeeper", _map.Local(2, 0));
            SEntMan.System<CFGOAPDriverSystem>().Pause(first);
            SEntMan.System<CFGOAPDriverSystem>().Pause(second);
            user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.GroupSize(user), Is.EqualTo((5, -2)));
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFGroupImpression"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(system.GroupSize(user), Is.EqualTo((10, 0)));
            Assert.That(system.Listeners(user, first), Is.EqualTo(new[] { first, second }));
            Assert.That(system.StartGroup(user, first));
        });
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1f);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, first), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(system.Attitude(user, first), Is.EqualTo(system.Attitude(user, second)));
            Assert.That(system.StartGroup(user, first), Is.False);
        });
    }

    [Test]
    public async Task CoercionUsesOneRoundWithTrainingAndTheOffersAreIndependent()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        Entity<CFShopkeeperComponent> first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            first = Keeper();
            var another = SEntMan.SpawnAttachedTo("CFMobUristShopkeeper", _map.Local(2, 0));
            second = (another, SEntMan.GetComponent<CFShopkeeperComponent>(another));
            SEntMan.System<CFGOAPDriverSystem>().Pause(first.Owner);
            SEntMan.System<CFGOAPDriverSystem>().Pause(second.Owner);
            user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.CoercionLimit(user), Is.EqualTo(1));
            Assert.That(system.StartGroup(user, first, coerce: true, all: true), Is.False);
            foreach (var id in new[] { "CFQuickCoercion", "CFLastingCoercion", "CFGroupCoercion" })
            {
                var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(id));
                SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            }
            Assert.That(system.CoercionLimit(user), Is.EqualTo(5));
            Assert.That(system.StartGroup(user, first, coerce: true, all: true));
            Assert.That(SEntMan.HasComponent<CFShopkeeperDealComponent>(user), Is.False);
        });

        await RunSeconds(7f);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var prices = SEntMan.System<CFShopkeeperSystem>();
            Assert.That(prices.MarkupFor(first, user), Is.EqualTo(180));
            Assert.That(prices.MarkupFor(second, user), Is.EqualTo(180));
            Assert.That(system.StartGroup(user, first, coerce: true), Is.False);
            var firstOffer = SEntMan.GetComponent<CFConversationComponent>(first).Speakers[user];
            Assert.That(firstOffer.CompliesUntil, Is.GreaterThan(Server.ResolveDependency<IGameTiming>().CurTime + System.TimeSpan.FromMinutes(19)));
            firstOffer.CompliesUntil = System.TimeSpan.Zero;
            Assert.That(system.Attitude(user, first), Is.EqualTo(CFNpcAttitude.Unfriendly));
            Assert.That(system.Attitude(user, second), Is.EqualTo(CFNpcAttitude.Indifferent));
        });
    }

    [Test]
    public async Task CoercionCannotStartDuringAFight()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var keeper = Keeper();
            var user = Speaker();
            SEntMan.System<CFFightSystem>().NoteAttack(user, keeper);
            Assert.That(SEntMan.System<CFNpcAttitudeSystem>().StartGroup(user, keeper, coerce: true), Is.False);
        });
    }

    [TestCase(100, true)]
    [TestCase(-100, false)]
    public async Task LyingAboutStandingCanOpenOneRequest(int charisma, bool believed)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, keeper = default;
        await Server.WaitAssertion(() =>
        {
            keeper = Keeper();
            SEntMan.System<CFGOAPDriverSystem>().Pause(keeper);
            user = Speaker();
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Charisma] = charisma;
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartLie(user, keeper));
            Assert.That(system.RequestDiscount(user, keeper), Is.False);
        });

        await RunSeconds(7f);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, keeper), Is.EqualTo(CFNpcAttitude.Indifferent));
            Assert.That(system.StartLie(user, keeper), Is.False);
            Assert.That(system.RequestDiscount(user, keeper), Is.EqualTo(believed));
            Assert.That(system.RequestDiscount(user, keeper), Is.False);
        });
    }

    [Test]
    public void SenseMotiveDistinguishesAnOddMannerFromItsCause()
    {
        var motive = new CFMotive(CFNpcAttitude.Indifferent, null, true, false, false);
        Assert.That(CFNpcAttitudeSystem.MotiveMessage(motive, CFDegree.CriticalSuccess), Is.EqualTo("cf-motive-controlled"));
        Assert.That(CFNpcAttitudeSystem.MotiveMessage(motive, CFDegree.Success), Is.EqualTo("cf-motive-odd"));
        Assert.That(CFNpcAttitudeSystem.MotiveMessage(motive, CFDegree.Failure), Is.EqualTo("cf-motive-normal"));
        Assert.That(CFNpcAttitudeSystem.MotiveMessage(motive, CFDegree.CriticalFailure), Is.EqualTo("cf-motive-safe"));
    }

    [Test]
    public async Task SenseMotiveRequiresSightAndOnlyRepeatsWhenThingsChange()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var target = Keeper();
            var observer = Speaker();
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(observer);
            pool.Stamina = 3f;
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(observer, CFConditionKind.Blinded, 1, 60f, target, 15);
            Assert.That(system.SenseMotive(observer, target), Is.False);
            conditions.EndCondition(observer, CFConditionKind.Blinded);
            Assert.That(system.SenseMotive(observer, target));
            Assert.That(system.SenseMotive(observer, target), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            Assert.That(system.Impress(observer, target));
            Assert.That(system.SenseMotive(observer, target));
            Assert.That(pool.Stamina, Is.EqualTo(1f));
            Assert.That(system.SenseMotive(observer, Human()), Is.False);
        });
    }

    [Test]
    public async Task LieToMeCanCatchAFalseLeadAndNeverLowersPerception()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var listener = Speaker();
            var teller = Keeper();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var stats = SEntMan.GetComponent<CFCombatantComponent>(listener);
            stats.PrintedPerception = 1;
            Assert.That(system.LieDc(listener), Is.EqualTo(11));
            Assert.That(system.SpotsFalseLead(listener, teller), Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(listener,
                Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFLieToMe")));
            Assert.That(system.LieDc(listener), Is.GreaterThan(100));
            Assert.That(system.SpotsFalseLead(listener, teller));
            stats.PrintedPerception = 150;
            Assert.That(system.LieDc(listener), Is.EqualTo(160));
            Assert.That(system.SpotsFalseLead(listener, teller), Is.False);

            stats.PrintedPerception = 1;
            SEntMan.GetComponent<CFLanguagesComponent>(listener).Known.Clear();
            Assert.That(system.SpotsFalseLead(listener, teller), Is.False);
        });
    }

    [Test]
    public async Task GatherInformationRequiresFriendshipAndKeepsTheRequestAvailable()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default;
        await Server.WaitAssertion(() =>
        {
            target = Keeper();
            user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartGather(user, target), Is.False);
            Assert.That(system.Impress(user, target));
            Assert.That(system.GatherSeconds(user), Is.EqualTo(30f));
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFHobnobber"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(system.GatherSeconds(user), Is.EqualTo(15f));
            Assert.That(system.GatherResult(user, CFDegree.CriticalFailure), Is.EqualTo(CFDegree.CriticalFailure));
            SEntMan.GetComponent<CFCombatantComponent>(user).ProficiencyRanks["Diplomacy"] = CFProficiencyRank.Master;
            Assert.That(system.GatherResult(user, CFDegree.CriticalFailure), Is.EqualTo(CFDegree.Failure));
            Assert.That(system.StartGather(user, target));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartGather(user, target), Is.False);
            Assert.That(SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user].Gathered);
            Assert.That(system.RequestDiscount(user, target));
        });
    }

    [Test]
    public async Task GatherInformationPrefersTheLocalVoyageThenAnAcceptedQuestThenTheClosestLevel()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var board = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(2, 0));
            var quest = new CFQuestEntry { Quest = "SignetOfHouseVarn" };
            SEntMan.GetComponent<CFQuestBoardComponent>(board).Quests.Add(quest);
            Assert.That(system.NearbyAdventure(user)?.Level, Is.EqualTo(1));
            quest.Taker = user;
            Assert.That(system.NearbyAdventure(user)?.Level, Is.EqualTo(2));
            Assert.That(system.NearbyAdventure(user)?.Site?.ID, Is.EqualTo("Crypt"));

            var console = SEntMan.SpawnAttachedTo("CFAirshipNavigator", _map.Local(-1, 0));
            var navigator = SEntMan.GetComponent<CFAirshipNavigatorComponent>(console);
            navigator.Planet = SEntMan.GetComponent<TransformComponent>(user).MapUid;
            navigator.Adventure = "FrostbittenDen";
            navigator.Voyage = CFVoyage.Landed;
            Assert.That(system.NearbyAdventure(user)?.Level, Is.EqualTo(3));
            navigator.Voyage = CFVoyage.Home;
            navigator.Planet = null;
            navigator.Adventure = null;
            Assert.That(system.NearbyAdventure(user)?.Level, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GatherInformationChoosesTheNearestRiftAndUsesItsCreatureAndHazardPools()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var distant = SEntMan.SpawnAttachedTo("CFAdventureRift", _map.Local(-1, 0));
            SEntMan.GetComponent<CFAdventureRiftComponent>(distant).Site = "Crypt";
            var near = SEntMan.SpawnAttachedTo("CFAdventureRift", _map.Local(2, 0));
            var cave = system.NearbyAdventure(user).GetValueOrDefault();
            Assert.That(cave.Site?.ID, Is.EqualTo("Cave"));
            var hint = system.AdventureHint(cave, CFDegree.Success);
            var trap = Server.ProtoMan.Index(new EntProtoId("CFSpikeTrapMonster"));
            Assert.That(hint, Does.Contain(trap.Name));
            var sites = SEntMan.System<Content.Server.CF.Adventure.CFAdventureSiteSystem>();
            Assert.That(sites.CreaturesFor(cave.Site!).Any(id => hint.Contains(Server.ProtoMan.Index(id).Name)));
            Assert.That(system.AdventureHint(cave, CFDegree.CriticalFailure), Does.Not.Contain(trap.Name));
            SEntMan.GetComponent<CFAdventureRiftComponent>(near).Opening = true;
            Assert.That(system.NearbyAdventure(user)?.Site?.ID, Is.EqualTo("Crypt"));
        });
    }

    [TestCase("CFFeyFellowship", "Fey")]
    [TestCase("CFDraconicSycophant", "Dragon")]
    public async Task AncestryIntroductionsRequireTheMatchingListener(string featId, string trait)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(featId));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(system.CanGreetQuickly(user, target), Is.False);
            SEntMan.EnsureComponent<CFTraitComponent>(target).Traits.Add(trait);
            Assert.That(system.CanGreetQuickly(user, target));
            Assert.That(system.Impress(user, target, immediate: true));
            Assert.That(system.Attitude(user, target), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(system.Impress(user, target, immediate: true), Is.False);
        });
    }

    [Test]
    public async Task AncestryBonusesForBreathAndGoblinListeners()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(user);
            xp.Build = new CFCharacterBuildData { Heritage = "SweetbreathKholo" };
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.ImpressionBonus(user, target, "Diplomacy"), Is.EqualTo(1));
            xp.Build = new CFCharacterBuildData { Heritage = "RuntbossHobgoblin" };
            Assert.That(system.ImpressionBonus(user, target, "Diplomacy"), Is.Zero);
            Assert.That(system.CoercionResult(user, target, CFDegree.Success), Is.EqualTo(CFDegree.Success));
            SEntMan.EnsureComponent<CFTraitComponent>(target).Traits.Add("Goblin");
            Assert.That(system.CoercionResult(user, target, CFDegree.Success), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(system.CoercionResult(user, target, CFDegree.CriticalFailure), Is.EqualTo(CFDegree.Failure));
            Assert.That(system.CoercionResult(user, target, CFDegree.Failure), Is.EqualTo(CFDegree.Failure));
        });
    }

    [TestCase(1, 0)]
    [TestCase(10, 10)]
    [TestCase(60, 20)]
    [TestCase(120, 50)]
    [TestCase(90, 0)]
    public void PerformanceAudienceLimits(int minutes, int limit)
    {
        Assert.That(CFNpcAttitudeSystem.PerformanceLimit(minutes), Is.EqualTo(limit));
    }

    [Test]
    public async Task PerformanceRequiresTheFeatAndAContinuousAudience()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid first = default, second = default, user = default;
        await Server.WaitAssertion(() =>
        {
            first = Keeper();
            second = SEntMan.SpawnAttachedTo("CFMobUristShopkeeper", _map.Local(2, 0));
            SEntMan.System<CFGOAPDriverSystem>().Pause(first);
            SEntMan.System<CFGOAPDriverSystem>().Pause(second);
            user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartPerformance(user, first), Is.False);
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFImpressivePerformance"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(system.StartPerformance(user, first, 3, group: true), Is.False);
            Assert.That(system.StartPerformance(user, first, group: true));
        });

        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.System<CFConditionSystem>()
            .ApplyCondition(second, CFConditionKind.Deafened, 1, 60f, user, 15));
        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.System<CFConditionSystem>().EndCondition(second, CFConditionKind.Deafened));
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds);

        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, first), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(system.Attitude(user, second), Is.EqualTo(CFNpcAttitude.Indifferent));
            Assert.That(system.StartPerformance(user, first), Is.False);
        });
    }

    [TestCase(1, CFProficiencyRank.Trained, CFDegree.CriticalFailure, 0)]
    [TestCase(3, CFProficiencyRank.Trained, CFDegree.Failure, 8)]
    [TestCase(4, CFProficiencyRank.Trained, CFDegree.Success, 70)]
    [TestCase(4, CFProficiencyRank.Expert, CFDegree.Success, 80)]
    [TestCase(9, CFProficiencyRank.Master, CFDegree.CriticalSuccess, 600)]
    [TestCase(10, CFProficiencyRank.Expert, CFDegree.CriticalSuccess, 500)]
    public void JobPayUsesRankAndLevel(int level, CFProficiencyRank rank, CFDegree result, int expected)
    {
        Assert.That(CFEarnIncome.Pay(level, rank, result), Is.EqualTo(expected));
    }

    [Test]
    public async Task JobPaysOnceAcrossAllBoardsAndSkills()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid worker = default, first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            worker = Speaker();
            first = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(0, 0));
            second = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(2, 0));
            var jobs = SEntMan.System<CFSkillActionSystem>();
            Assert.That(jobs.StartJob(worker, first, CFAbilitySkill.Performance), Is.False);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(worker);
            combat.TrainedSkills.Add("Performance");
            combat.TrainedSkills.Add("Crafting");
            combat.TrainedSkills.Add("Lore");
            combat.TrainedSkills.Add("Thievery");
            Assert.That(jobs.StartJob(worker, first, CFAbilitySkill.Thievery), Is.False);
            Assert.That(jobs.StartJob(worker, first, CFAbilitySkill.Performance));
            Assert.That(Coins.Total(worker), Is.EqualTo(1000));
        });
        await RunSeconds(13);
        await Server.WaitAssertion(() =>
        {
            var jobs = SEntMan.System<CFSkillActionSystem>();
            Assert.That(Coins.Total(worker), Is.AnyOf(1020, 1030));
            Assert.That(jobs.StartJob(worker, second, CFAbilitySkill.Crafting), Is.False);
            Assert.That(jobs.StartJob(worker, first, CFAbilitySkill.Lore), Is.False);
        });
    }

    [Test]
    public async Task JobChecksTrainingAgainBeforePayment()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid worker = default, board = default;
        await Server.WaitAssertion(() =>
        {
            worker = Speaker();
            board = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(0, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(worker);
            combat.TrainedSkills.Add("Lore");
            Assert.That(SEntMan.System<CFSkillActionSystem>().StartJob(worker, board, CFAbilitySkill.Lore));
            combat.TrainedSkills.Remove("Lore");
        });
        await RunSeconds(13);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coins.Total(worker), Is.EqualTo(1000));
            SEntMan.GetComponent<CFCombatantComponent>(worker).TrainedSkills.Add("Lore");
            Assert.That(SEntMan.System<CFSkillActionSystem>().StartJob(worker, board, CFAbilitySkill.Lore));
        });
    }

    [Test]
    public async Task CourierDisguiseNeedsAFreeHandAndCanOnlyGetInformation()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            user = SEntMan.SpawnAttachedTo("CFShopkeeperTestHuman", _map.Local(1, 0));
            SEntMan.EnsureComponent<CFLanguagesComponent>(user).Known.Add("Common");
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Charisma] = 100;
            var kit = SEntMan.SpawnAttachedTo("CFDisguiseKit", _map.Local(1, 0));
            Assert.That(system.PrepareDisguise(user, kit), Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, kit));
            Assert.That(system.DisguiseTime(user), Is.EqualTo((150f, 0)));
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFQuickDisguise"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.ProficiencyRanks["Deception"] = CFProficiencyRank.Master;
            Assert.That(system.DisguiseTime(user), Is.EqualTo((0f, 3)));
            combat.ProficiencyRanks["Deception"] = CFProficiencyRank.Expert;
            Assert.That(system.DisguiseTime(user), Is.EqualTo((15f, 0)));
            Assert.That(system.PrepareDisguise(user, kit));
            Assert.That(SEntMan.HasComponent<CFPreparedDisguiseComponent>(user), Is.False);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var target = Keeper();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(SEntMan.HasComponent<CFPreparedDisguiseComponent>(user));
            Assert.That(system.Impersonate(user, target));
            Assert.That(system.Impersonate(user, target), Is.False);
            Assert.That(system.RequestDiscount(user, target), Is.False);
            Assert.That(system.StartGather(user, target));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ScoundrelsSurpriseOnlyWorksForOneRollAgainstAnObserver(bool strikeObserver)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var observer = Keeper().Owner;
            var stranger = SEntMan.SpawnAttachedTo("CFShopkeeperTestHuman", _map.Local(2, 0));
            SEntMan.EnsureComponent<CFSensesComponent>(observer).Darkvision = true;
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFScoundrelsSurprise"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            SEntMan.EnsureComponent<CFPreparedDisguiseComponent>(user);
            Assert.That(system.CanSurprise(user), Is.False);
            Assert.That(system.Impersonate(user, observer));
            Assert.That(system.CanSurprise(user));
            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(user, user, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("cf-disguise-surprise"));
            verb.Act();
            Assert.That(system.DropDisguise(user), Is.False);
            Assert.That(SEntMan.HasComponent<CFPreparedDisguiseComponent>(user), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(user).Stamina, Is.EqualTo(2f));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsOffGuardTo(observer, user, false));
            Assert.That(conditions.IsOffGuardTo(stranger, user), Is.False);
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(user, observer), Is.False);
            conditions.NoteAttackRoll(user, strikeObserver ? observer : stranger, false);
            Assert.That(conditions.IsOffGuardTo(observer, user), Is.False);
        });
    }

    [Test]
    public async Task AFailedDisguiseAllowsOneClaimOfInnocence()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default;
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            user = Speaker();
            target = Keeper();
            SEntMan.System<CFGOAPDriverSystem>().Pause(target);
            Assert.That(system.StartLie(user, target, claimInnocence: true), Is.False);
            Assert.That(system.InnocenceBonus(user), Is.Zero);
            SEntMan.EnsureComponent<CFExperienceComponent>(user).Build = new CFCharacterBuildData { Heritage = "AntKholo" };
            Assert.That(system.InnocenceBonus(user), Is.EqualTo(1));
            SEntMan.EnsureComponent<CFPreparedDisguiseComponent>(user);
            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(user);
            abilities.AbilityModifiers[CFAbility.Charisma] = -100;
            Assert.That(system.Impersonate(user, target));
            Assert.That(SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user].RecognizedCourier, Is.False);
            abilities.AbilityModifiers[CFAbility.Charisma] = 100;
            Assert.That(system.StartLie(user, target, claimInnocence: true));
        });
        await RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, target), Is.EqualTo(CFNpcAttitude.Indifferent));
            Assert.That(system.RequestDiscount(user, target), Is.False);
            Assert.That(system.StartLie(user, target, claimInnocence: true), Is.False);
            Assert.That(system.Impress(user, target));
            Assert.That(system.StartLie(user, target), Is.False);
            Assert.That(system.RequestDiscount(user, target));
        });
    }

    [Test]
    public async Task AnthropomorphicShapeCanPassForATravellerWithoutAKit()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            var stats = SEntMan.GetComponent<CFCombatantComponent>(user);
            stats.Level = 5;
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.TravellerBonus(user), Is.Zero);
            Assert.That(system.Impersonate(user, target, asTraveller: true), Is.False);
            var action = SEntMan.Spawn("CFUntamedForm", MapCoordinates.Nullspace);
            var spell = SEntMan.GetComponent<CFBattleFormSpellComponent>(action);
            SEntMan.System<CFBattleFormSystem>().Apply(user, spell, spell.Forms.Single(f => f.Mode == 10), 3);
            Assert.That(system.TravellerBonus(user), Is.EqualTo(9));
            stats.TrainedSkills.Add("Deception");
            Assert.That(system.TravellerBonus(user), Is.EqualTo(4));
            Assert.That(system.Impersonate(user, target), Is.False, "A generic form cannot impersonate a courier.");
            Assert.That(system.Impersonate(user, target, asTraveller: true));
            Assert.That(system.RequestDiscount(user, target), Is.False);
            Assert.That(system.StartGather(user, target));
        });
    }

    [Test]
    public async Task ImpersonatorAndroidGetsTheBonusOnlyForTheirOwnAppearance()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.HumanDisguiseBonus(user, true), Is.Zero);
            Assert.That(system.Impersonate(user, target, asSelf: true), Is.False);
            SEntMan.EnsureComponent<CFExperienceComponent>(user).Build = new CFCharacterBuildData { Heritage = "ImpersonatorAndroid" };
            Assert.That(system.HumanDisguiseBonus(user, false), Is.Zero);
            Assert.That(system.HumanDisguiseBonus(user, true), Is.EqualTo(4));
            SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("cf-disguise-human")).Act();
            var talk = SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user];
            Assert.That(talk.RecognizedTraveller);
            Assert.That(talk.RecognizedCourier, Is.False);
            Assert.That(system.Impersonate(user, target), Is.False);
            Assert.That(system.RequestDiscount(user, target), Is.False);
            Assert.That(system.StartGather(user, target));
        });
    }

    [Test]
    public async Task ImpersonatorAndroidCanPoseAsAHumanCourierWithoutAKit()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            SEntMan.EnsureComponent<CFExperienceComponent>(user).Build = new CFCharacterBuildData { Heritage = "ImpersonatorAndroid" };
            Assert.That(SEntMan.System<CFNpcAttitudeSystem>().Impersonate(user, target));
            Assert.That(SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user].RecognizedCourier);
        });
    }

    [Test]
    public async Task VoiceImpersonationWorksWhenTheListenerCannotSeeTheSpeaker()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker();
            var target = Keeper();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(user);
            var bird = Speaker();
            var songbird = Server.ProtoMan.Index(new ProtoId<CFHeritagePrototype>("SongbirdStrix"));
            SEntMan.System<CFCharacterFeatureSystem>().Apply(bird, songbird.Grants, "heritage:SongbirdStrix");
            Assert.That(system.VoiceBonus(bird, "Deception"), Is.EqualTo(1));
            SEntMan.GetComponent<CFCombatantComponent>(bird).ProficiencyRanks["Performance"] = CFProficiencyRank.Master;
            Assert.That(system.ImpressionBonus(bird, target, "Performance"), Is.EqualTo(2));
            xp.Build = new CFCharacterBuildData { Heritage = "WitchKholo" };
            Assert.That(system.VoiceBonus(user, "Performance"), Is.Zero);
            Assert.That(system.VoiceBonus(user, "Deception"), Is.EqualTo(1));
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(target, CFConditionKind.Blinded, 1, 60f, user, 15);
            Assert.That(system.Impersonate(user, target));
            Assert.That(SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user].RecognizedCourier);
        });
    }

    [Test]
    public async Task ImpressionTakesTimeAndBelongsToOneSpeaker()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = Keeper();
            user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartImpression(user, target));
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(target).Paused);
            Assert.That(system.Attitude(user, target), Is.EqualTo(CFNpcAttitude.Indifferent));
        });
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1f);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.Attitude(user, target), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(system.StartImpression(user, target), Is.False);
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(target).Paused, Is.False);
            var stranger = Human();
            Assert.That(system.Attitude(stranger, target), Is.EqualTo(CFNpcAttitude.Indifferent));
            Assert.That(system.Impress(user, stranger), Is.False);
            SEntMan.GetComponent<CFConversationComponent>(target).Speakers[user].Until = System.TimeSpan.Zero;
            Assert.That(system.Attitude(user, target), Is.EqualTo(CFNpcAttitude.Indifferent));
        });
    }

    [Test]
    public async Task ImpressionRequiresHearingAndTheLanguageBeingSpoken()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var target = Keeper();
            var user = Speaker();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var languages = SEntMan.EnsureComponent<CFLanguagesComponent>(target);
            languages.Known.Clear();
            languages.Known.Add("Draconic");
            Assert.That(system.Impress(user, target), Is.False);
            languages.Known.Add("Common");
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(target, CFConditionKind.Deafened, 1, 60f, user, 15);
            Assert.That(system.Impress(user, target), Is.False);
            conditions.EndCondition(target, CFConditionKind.Deafened);
            Assert.That(system.Impress(user, target));
        });
    }

    [Test]
    public async Task APersonalDiscountExpiresAndAnOldQuoteCannotChargeTheBuyer()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var keeper = Keeper();
            var buyer = Speaker();
            var other = Human();
            var talk = SEntMan.System<CFNpcAttitudeSystem>();
            var prices = SEntMan.System<CFShopkeeperSystem>();
            var shop = SEntMan.System<CFShopkeeperServerSystem>();
            var lines = new List<CFShopPurchaseLine> { new() { Prototype = "CFShopkeeperTestGoods", Quantity = 1 } };
            var verbs = SEntMan.System<SharedVerbSystem>();
            Verb Offer() => verbs.GetLocalVerbs(keeper, buyer, typeof(InteractionVerb))
                .SingleOrDefault(v => v.Text == Loc.GetString("cf-attitude-bargain"));
            Assert.That(Offer(), Is.Null);
            Assert.That(talk.RequestDiscount(buyer, keeper), Is.False);
            Assert.That(talk.Impress(buyer, keeper));
            var offer = Offer();
            Assert.That(offer, Is.Not.Null);
            offer.Act();
            Assert.That(Offer(), Is.Null);
            Assert.That(talk.RequestDiscount(buyer, keeper), Is.False);
            var quote = prices.MarkupFor(keeper, buyer);
            Assert.That(quote, Is.EqualTo(180).Or.EqualTo(160));
            Assert.That(prices.MarkupFor(keeper, other), Is.EqualTo(200));
            Assert.That(keeper.Comp.Markup, Is.EqualTo(200));
            Assert.That(shop.BuyQuoted(keeper, buyer, lines, quote), Is.EqualTo(1));
            Assert.That(Coins.Total(buyer), Is.EqualTo(1000 - quote));
            var deal = SEntMan.GetComponent<CFShopkeeperDealComponent>(buyer);
            var key = SEntMan.GetNetEntity(keeper.Owner);
            deal.Offers[key] = deal.Offers[key] with { Until = System.TimeSpan.Zero };
            Assert.That(prices.MarkupFor(keeper, buyer), Is.EqualTo(200));
            Assert.That(shop.BuyQuoted(keeper, buyer, lines, quote), Is.Zero);
            Assert.That(Coins.Total(buyer), Is.EqualTo(1000 - quote));
        });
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

    /// <summary>He strolls about his home and comes back, and does not look like a player who left.</summary>
    [Test]
    public async Task HeStrollsNearHome()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 4, 4));
        Entity<CFShopkeeperComponent> keeper = default;
        MapCoordinates home = default;
        await Server.WaitPost(() =>
        {
            keeper = Keeper();
            var brain = SEntMan.GetComponent<CFGOAPComponent>(keeper);
            brain.NeverSleeps = true;
            home = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(keeper);
            Assert.That(SEntMan.GetComponent<SSDIndicatorComponent>(keeper).IsSSD, Is.False, "No sleep icon, and never asleep.");
        });

        var farthest = 0f;
        for (var i = 0; i < 30; i++)
        {
            await RunSeconds(2f);
            await Server.WaitAssertion(() =>
            {
                var here = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(keeper);
                var distance = (here.Position - home.Position).Length();
                farthest = MathF.Max(farthest, distance);
                Assert.That(distance, Is.LessThan(5.5f), "He keeps near his spawn point.");
            });
        }

        Assert.That(farthest, Is.GreaterThan(0.75f), "In a minute he walked about.");
    }

    /// <summary>While his shop is open he stands still, or he would walk out of the customer's reach.</summary>
    [Test]
    public async Task HeStandsStillWhileTheShopIsOpen()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var keeper = Keeper();
            var buyer = Human();
            var brain = SEntMan.GetComponent<CFGOAPComponent>(keeper);
            var ui = SEntMan.System<SharedUserInterfaceSystem>();

            SEntMan.System<SharedInteractionSystem>().InteractHand(buyer, keeper);
            Assert.That(brain.Paused, "The shop is open: he waits.");

            ui.CloseUi(keeper.Owner, CFShopkeeperUiKey.Key, buyer);
            Assert.That(brain.Paused, Is.False, "Nobody is shopping: he strolls again.");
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
