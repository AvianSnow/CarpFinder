using System.Linq;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs;
using Robust.Shared.Prototypes;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Medicine;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Recall;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Medicine, Aid, Recall Knowledge, Reposition, Create a Diversion, and the shared entry points.</summary>
[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFSupportActionTest : GameTest
{
    private const int Extreme = 60;

    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSupportHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSupportHero
  id: CFSupportFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFMedicineSystem Medicine => SEntMan.System<CFMedicineSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Hero(int x = 0, CFAbility? high = null, int value = Extreme)
    {
        var hero = SEntMan.SpawnAttachedTo("CFSupportHero", _map.Local(x, 0));
        if (high is { } ability)
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[ability] = value;

        return hero;
    }

    private EntityUid Foe(int x)
    {
        return SEntMan.SpawnAttachedTo("CFSupportFoe", _map.Local(x, 0));
    }

    private CFCombatantComponent Combat(EntityUid mob)
    {
        return SEntMan.GetComponent<CFCombatantComponent>(mob);
    }

    private float Stamina(EntityUid mob)
    {
        return SEntMan.GetComponent<CFActionPoolComponent>(mob).Stamina;
    }

    [Test]
    public async Task InvalidBasicTargetsDoNotSpendActions()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            SEntMan.EnsureComponent<CFActionPoolComponent>(hero).Stamina = 3f;
            var distantAlly = Hero(6);
            var enemy = Foe(1);
            var item = SEntMan.SpawnAttachedTo("ClothingBackpack", _map.Local(1, 0));
            foreach (var target in new[] { hero, distantAlly, enemy, item })
                Assert.That(Maneuvers.TryUse(hero, CFBasicAction.Aid, target), Is.False);

            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.RecallKnowledge, hero), Is.False);
            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.RecallKnowledge, item), Is.False);
            Assert.That(Stamina(hero), Is.EqualTo(3f));
        });
    }

    private EntityUid Healer()
    {
        var healer = Hero(high: CFAbility.Wisdom);
        Combat(healer).TrainedSkills.Add("Medicine");
        return healer;
    }

    [Test]
    public async Task TreatWoundsUsesTheChosenDifficultyAndRejectsUnavailableChecks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var healer = Healer();
            var patient = Hero(1);
            Combat(patient).CurrentHp = 100;
            var toolkit = SEntMan.SpawnAttachedTo("CFHealersToolkit", _map.Local(0, 0));
            Assert.That(Medicine.TryStartTreatment(toolkit, healer, patient, 20), Is.False);
            Assert.That(SEntMan.HasComponent<CFTreatingComponent>(healer), Is.False);
            Combat(healer).TemporarySkills.Add(new CFTemporarySkill
            {
                Skill = "Medicine",
                Rank = CFProficiencyRank.Legendary,
                Expires = TimeSpan.MaxValue,
            });
            Assert.That(Medicine.TryStartTreatment(toolkit, healer, patient, 25), Is.False);
            foreach (var (dc, bonus) in new[] { (15, 0), (20, 10), (30, 30), (40, 50) })
            {
                Combat(patient).CurrentHp = 100;
                Assert.That(Medicine.TreatWounds(healer, patient, dc).IsSuccess());
                Assert.That(Combat(patient).CurrentHp, Is.InRange(102 + bonus, 132 + bonus));
            }
        });
    }

    [Test]
    public async Task TreatWoundsHealsAndClearsWounded()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var healer = Healer();
            var patient = Hero(1);
            Combat(patient).CurrentHp = 100;
            Combat(patient).Wounded = 2;

            Assert.That(Medicine.TreatWounds(healer, patient).IsSuccess());
            Assert.That(Combat(patient).CurrentHp, Is.InRange(102, 132), "2d8, or 4d8 on a critical success.");
            Assert.That(Combat(patient).Wounded, Is.Zero);
            Assert.That(SEntMan.GetComponent<CFPatientComponent>(patient).TreatWoundsUntil, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task BattleMedicineCostsAnActionAndLeavesWounded()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var healer = Healer();
            var patient = Hero(1);
            Combat(patient).CurrentHp = 100;
            Combat(patient).Wounded = 2;

            Assert.That(Medicine.TryBattleMedicine(healer, patient));
            Assert.That(Combat(patient).CurrentHp, Is.GreaterThan(100));
            Assert.That(Combat(patient).Wounded, Is.EqualTo(2));
            Assert.That(Stamina(healer), Is.EqualTo(2f));

            Assert.That(Medicine.TryBattleMedicine(healer, patient), Is.False, "The patient is immune to this healer.");
            Assert.That(Stamina(healer), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task MedicineNeedsTraining()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var untrained = Hero(high: CFAbility.Wisdom);
            var patient = Hero(1);
            Combat(patient).CurrentHp = 100;

            Assert.That(Medicine.TryBattleMedicine(untrained, patient), Is.False);
            Assert.That(Stamina(untrained), Is.EqualTo(3f));
        });
    }

    [Test]
    public async Task BattleMedicineFindsTheHurtAlly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var healer = Healer();
            var enemy = Foe(1);
            Combat(enemy).CurrentHp = 1;
            Assert.That(Medicine.TryNearestPatient(healer, out _), Is.False, "Enemies are not patients, and no one else is hurt.");

            var patient = Hero(1);
            Combat(patient).CurrentHp = 100;
            Assert.That(Medicine.TryNearestPatient(healer, out var found));
            Assert.That(found, Is.EqualTo(patient));
        });
    }

    [TestCase(CFProficiencyRank.Master, 3)]
    [TestCase(CFProficiencyRank.Legendary, 4)]
    public async Task CriticalAidUsesPerceptionRank(CFProficiencyRank rank, int expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var helper = Hero(high: CFAbility.Wisdom);
            var ally = Hero(1);
            Combat(helper).PrintedPerception = Extreme;
            Combat(helper).ProficiencyRanks["Perception"] = rank;
            var bonus = 0;
            // A natural one downgrades a critical success.
            for (var i = 0; i < 15; i++)
            {
                SEntMan.EnsureComponent<CFActionPoolComponent>(helper).Stamina = 3f;
                Assert.That(Maneuvers.TryAid(helper, ally));
                bonus = Conditions.TakeAid(ally);
                if (bonus != 1)
                    break;
            }

            Assert.That(bonus, Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task AidWaitsForTheNextCheck()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var helper = Hero(high: CFAbility.Wisdom);
            var ally = Hero(1);
            Combat(helper).PrintedPerception = Extreme;

            Assert.That(Maneuvers.TryAid(helper, ally));
            Assert.That(Stamina(helper), Is.EqualTo(2f));
            Assert.That(Conditions.TakeAid(ally), Is.InRange(1, 2));
            Assert.That(Conditions.TakeAid(ally), Is.Zero, "It only helps once.");
        });
    }

    [Test]
    public async Task MonsterHuntersShareOneAttackAndOneDefensePerPartyMember()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var ranger = Hero(high: CFAbility.Wisdom);
            var ally = Hero(1);
            var distant = Hero(7);
            var prey = Foe(2);
            var other = Foe(3);
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            foreach (var id in new[] { "CFMonsterHunter", "CFMonsterWarden", "CFMasterMonsterHunter" })
                features.Apply(ranger, Server.ProtoMan.Index<CFFeatPrototype>(id).Grants, id);

            var bonuses = SEntMan.System<CFBonusSystem>();
            SEntMan.System<CFActivitySystem>().Mark(ranger, prey, prey: true);
            Assert.That(Conditions.CanRecall(ranger, prey), Is.False);
            Assert.That(bonuses.TakeKnowledgeBonus(ranger, other), Is.Zero);
            Assert.That(bonuses.TakeKnowledgeBonus(ranger, prey, "Athletics"), Is.Zero);
            Assert.That(bonuses.TakeKnowledgeBonus(ranger, prey), Is.EqualTo(1));
            Assert.That(bonuses.TakeKnowledgeBonus(ally, prey), Is.EqualTo(1));
            Assert.That(bonuses.TakeKnowledgeBonus(distant, prey), Is.Zero);
            Assert.That(bonuses.TakeKnowledgeBonus(other, prey), Is.Zero);
            Assert.That(bonuses.TakeArmorWard(ranger, other, 0), Is.Zero);
            Assert.That(bonuses.TakeArmorWard(ranger, prey, 1, consume: false), Is.EqualTo(1));
            Assert.That(bonuses.TakeArmorWard(ranger, prey, 0), Is.EqualTo(2));
            Assert.That(bonuses.TakeSaveWard(ranger, prey), Is.Zero);
            Conditions.RollDefense(ally, CFDefenseType.Reflex, 10, out _, source: other);
            Assert.That(bonuses.TakeArmorWard(ally, prey, 0, consume: false), Is.EqualTo(2));
            Conditions.RollDefense(ally, CFDefenseType.Reflex, 10, out _, source: prey);
            Assert.That(bonuses.TakeArmorWard(ally, prey, 0), Is.Zero);

            bonuses.ShareHunt(ranger, prey, true);
            Assert.That(bonuses.TakeKnowledgeBonus(ally, prey), Is.Zero);
            Assert.That(bonuses.TakeArmorWard(ally, prey, 0), Is.Zero);
        });
    }

    [Test]
    public async Task RecallKnowledgeGetsOneTry()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Intelligence);
            var foe = Foe(1);

            Assert.That(Maneuvers.TryRecall(hero, foe)?.IsSuccess(), Is.True);
            Assert.That(Stamina(hero), Is.EqualTo(2f));

            Assert.That(Maneuvers.TryRecall(hero, foe), Is.Null);
            Assert.That(Stamina(hero), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ExaminingAFoeRollsOnceAndRemembers()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Intelligence);
            var foe = Foe(1);

            var first = Maneuvers.TryExamineRecall(hero, foe, out var remembered);
            Assert.That(first, Is.Not.Null);
            Assert.That(remembered, Is.False);
            Assert.That(Stamina(hero), Is.EqualTo(2f));

            var second = Maneuvers.TryExamineRecall(hero, foe, out remembered);
            Assert.That(second, Is.SameAs(first));
            Assert.That(remembered);
            Assert.That(Stamina(hero), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ExaminingDoesNotRollOnFriendsOrTheDead()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 3f;
            var ally = Hero(1);
            var dead = Foe(2);
            SEntMan.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);

            Assert.That(Maneuvers.TryExamineRecall(hero, ally, out _), Is.Null);
            Assert.That(Maneuvers.TryExamineRecall(hero, dead, out _), Is.Null);
            Assert.That(Maneuvers.TryExamineRecall(hero, hero, out _), Is.Null);
            Assert.That(pool.Stamina, Is.EqualTo(3f));
        });
    }

    [Test]
    public async Task ExaminingWithNoActionKeepsTheTry()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Foe(1);
            SEntMan.EnsureComponent<CFActionPoolComponent>(hero).Stamina = 0f;

            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.Null);
            Assert.That(Conditions.CanRecall(hero, foe));
        });
    }

    [Test]
    public async Task ExaminingAnUnseenFoeRollsNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Foe(1);
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(foe);
            stealth.Active = true;
            stealth.Detection[hero] = CFDetection.Undetected;

            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.Null);
            Assert.That(Conditions.CanRecall(hero, foe));
        });
    }

    [Test]
    public async Task ExaminingKeepsAHiddenHeroHidden()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Foe(1);
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(hero);
            stealth.Active = true;
            stealth.Detection[foe] = CFDetection.Hidden;

            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.Not.Null);
            Assert.That(SEntMan.System<CFStealthSystem>().IsUnseenBy(hero, foe));
        });
    }

    [Test]
    public async Task ARecallByVerbIsRememberedOnExamine()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Intelligence);
            var foe = Foe(1);

            Assert.That(Maneuvers.TryRecall(hero, foe), Is.Not.Null);
            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out var remembered), Is.Not.Null);
            Assert.That(remembered);
            Assert.That(Stamina(hero), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task AFailedRetryKeepsWhatWasLearned()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Foe(1);
            var learned = Maneuvers.RecallReport(foe, 1, CFDegree.Success);
            var failed = Maneuvers.RecallReport(foe, 1, CFDegree.Failure);

            var lie = Maneuvers.RecallReport(foe, 1, CFDegree.CriticalFailure);

            Maneuvers.Remember(hero, foe, learned, CFDegree.Success);
            Maneuvers.Remember(hero, foe, failed, CFDegree.Failure);
            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.SameAs(learned));

            // A retry that goes badly wrong does not take the place of the truth either.
            Maneuvers.Remember(hero, foe, lie, CFDegree.CriticalFailure);
            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.SameAs(learned));
        });
    }

    [Test]
    public async Task AFeaturesFreeRecallStillWorksAfterExamining()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Intelligence);
            var foe = Foe(1);

            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.Not.Null);
            Assert.That(Maneuvers.TryRecall(hero, foe, free: true), Is.Not.Null, "Hunt Prey and the like.");
            Assert.That(Maneuvers.TryRecall(hero, foe, free: true), Is.Null, "Only once.");
            Assert.That(Stamina(hero), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ExaminingWhileDownRollsNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Foe(1);
            SEntMan.System<MobStateSystem>().ChangeMobState(hero, MobState.Critical);

            Assert.That(Maneuvers.TryExamineRecall(hero, foe, out _), Is.Null);
            Assert.That(Conditions.CanRecall(hero, foe));
        });
    }

    [Test]
    public async Task RepositionRollsAthletics()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var strong = Hero(high: CFAbility.Strength);
            var weak = Hero(high: CFAbility.Strength, value: -Extreme);
            var foe = Foe(1);

            Assert.That(Maneuvers.TryReposition(strong, foe));
            Assert.That(Stamina(strong), Is.EqualTo(2f));
            Assert.That(Maneuvers.TryReposition(weak, foe), Is.False);
            Assert.That(Stamina(weak), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ADiversionHidesFromThoseItFools()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var stealth = SEntMan.System<CFStealthSystem>();
            var hero = Hero(high: CFAbility.Charisma);
            var foe = Foe(2);
            var sharp = Foe(3);
            Combat(sharp).PrintedPerception = 200;

            Assert.That(stealth.TryDiversion(hero));
            Assert.That(stealth.Detection(hero, foe), Is.EqualTo(CFDetection.Hidden));
            Assert.That(stealth.Detection(hero, sharp), Is.EqualTo(CFDetection.Observed));
            Assert.That(Stamina(hero), Is.EqualTo(2f));
        });
    }

    [TestCase(CFDegree.Failure, true, 0)]
    [TestCase(CFDegree.Success, true, 6)]
    [TestCase(CFDegree.CriticalSuccess, false, 6)]
    [TestCase(CFDegree.CriticalSuccess, true, 12)]
    public void DiversionDurationDependsOnEachResult(CFDegree degree, bool lengthy, int seconds)
    {
        Assert.That(CFStealthSystem.DiversionDuration(degree, lengthy).TotalSeconds, Is.EqualTo(seconds));
    }

    [Test]
    public async Task WhistlesOnlyFoolHearingObserversAndTheTimersExpireIndependently()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default, first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            var stealth = SEntMan.System<CFStealthSystem>();
            hero = Hero(high: CFAbility.Charisma);
            first = Foe(2);
            second = Foe(3);
            var deaf = Foe(4);
            Conditions.ApplyCondition(deaf, CFConditionKind.Deafened, 1, 60f, hero, 15);
            Assert.That(stealth.WhistleBonus(hero), Is.Zero);
            SEntMan.EnsureComponent<CFExperienceComponent>(hero).Build = new CFCharacterBuildData { Heritage = "WitchKholo" };
            Assert.That(stealth.WhistleBonus(hero), Is.EqualTo(1));
            Assert.That(stealth.TryDiversion(hero, whistle: true));
            var state = SEntMan.GetComponent<CFStealthComponent>(hero);
            Assert.That(state.DivertedUntil.ContainsKey(deaf), Is.False);
            Assert.That(stealth.Detection(hero, deaf), Is.EqualTo(CFDetection.Observed));
            Assert.That(stealth.Detection(hero, first), Is.EqualTo(CFDetection.Hidden));
            state.FooledUntil[first] = System.TimeSpan.Zero;
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var stealth = SEntMan.System<CFStealthSystem>();
            Assert.That(stealth.Detection(hero, first), Is.EqualTo(CFDetection.Observed));
            Assert.That(stealth.Detection(hero, second), Is.EqualTo(CFDetection.Hidden));
            stealth.Reveal(hero);
            Assert.That(SEntMan.GetComponent<CFStealthComponent>(hero).FooledUntil, Is.Empty);
        });
    }

    [TestCase(CFDegree.Success, false, false, false, true)]
    [TestCase(CFDegree.Success, true, false, false, false)]
    [TestCase(CFDegree.Success, true, false, true, true)]
    [TestCase(CFDegree.CriticalSuccess, true, true, false, false)]
    [TestCase(CFDegree.CriticalSuccess, true, true, true, true)]
    [TestCase(CFDegree.Failure, false, false, true, false)]
    public void FascinationNeedsMoreInCombat(CFDegree roll, bool fighting, bool higher, bool focused, bool works)
    {
        Assert.That(CFFascinatingPerformanceSystem.Fascinates(roll, fighting, higher, focused), Is.EqualTo(works));
    }

    [Test]
    public async Task FascinatingPerformanceCanReachAGroupButCannotRepeatAgainstTheSameObserver()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Charisma);
            var first = Foe(2);
            var second = Foe(3);
            var blind = Foe(4);
            SEntMan.EnsureComponent<CFSensesComponent>(first).Darkvision = true;
            SEntMan.EnsureComponent<CFSensesComponent>(second).Darkvision = true;
            Conditions.ApplyCondition(blind, CFConditionKind.Blinded, 1, 60f, hero, 15);
            var performance = SEntMan.System<CFFascinatingPerformanceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var style = Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>("StyleBattledancer"));
            features.Apply(hero, style.Grants, "choice:StyleBattledancer");
            Assert.That(performance.AudienceLimit(hero), Is.EqualTo(1));
            Combat(hero).ProficiencyRanks["Performance"] = CFProficiencyRank.Expert;
            Assert.That(performance.AudienceLimit(hero), Is.EqualTo(4));
            performance.ToggleGroup(hero);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            options.PanacheStyle = true;
            Assert.That(options.Battledancer);
            var focus = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFFocusedFascination"));
            features.ApplyFeat(hero, focus);
            Assert.That(options.FocusedFascination);

            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(hero).Single(a => SEntMan.HasComponent<CFFascinatingPerformanceComponent>(a.Owner));
            actions.PerformAction(hero, action, new CFActivityTargetEvent { Target = first });
            Assert.That(Conditions.Has(first, CFConditionKind.Fascinated));
            Assert.That(Conditions.Has(second, CFConditionKind.Fascinated));
            Assert.That(performance.Immune(hero, first));
            Assert.That(performance.Immune(hero, second));
            Assert.That(performance.Immune(hero, blind), Is.False);
            Assert.That(options.Panache);
            Conditions.EndCondition(first, CFConditionKind.Fascinated);
            var repeat = new CFActivityTargetEvent { Performer = hero, Target = first };
            SEntMan.EventBus.RaiseLocalEvent(action.Owner, repeat);
            Assert.That(repeat.Handled, Is.False);
            Assert.That(Conditions.Has(first, CFConditionKind.Fascinated), Is.False);
        });
    }

    [Test]
    public async Task EnjoyTheShowDistractsAFoeAndRewardsPanache()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default, ally = default;
        await Server.WaitAssertion(() =>
        {
            user = Hero(high: CFAbility.Charisma);
            target = Foe(1);
            ally = Hero(2);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            options.PanacheStyle = true;
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFEnjoytheShow"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(user).Single(a => SEntMan.HasComponent<CFEnjoyShowComponent>(a.Owner));
            actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(options.Panache);
            Assert.That(Conditions.CircumstanceAttackPenalty(target, user), Is.Zero);
            Assert.That(Conditions.CircumstanceAttackPenalty(target, ally), Is.LessThan(0));
            Conditions.ApplyShow(user, target, CFDegree.CriticalSuccess);
            Assert.That(Conditions.CircumstanceAttackPenalty(target, ally), Is.EqualTo(-2));
            Conditions.ApplyShow(ally, target, CFDegree.CriticalFailure);
            Assert.That(Conditions.NoteAttackRoll(target, ally, melee: true), Is.EqualTo(1));
            Assert.That(Conditions.NoteAttackRoll(target, user, melee: false), Is.Zero);
        });
        await RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.CircumstanceAttackPenalty(target, ally), Is.Zero);
            Assert.That(Conditions.NoteAttackRoll(target, ally, melee: true), Is.Zero);
        });
    }

    [TestCase("CFDagger", 1, false)]
    [TestCase("CFClanDagger", 2, false)]
    [TestCase("CFClanDagger", 2, true)]
    public async Task TwinParryEndsOnGripLossOrTurnReset(string item, int expected, bool refill)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero();
            var hands = SEntMan.System<SharedHandsSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            SEntMan.System<CFCharacterFeatureSystem>().GrantAction(user, "CFActTwinParry");
            var parry = actions.GetActions(user).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActTwinParry");
            var weapon = SEntMan.SpawnAttachedTo(item, _map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(user, weapon));
            var invalid = new ActionAttemptEvent(user, null);
            SEntMan.EventBus.RaiseLocalEvent(parry.Owner, ref invalid);
            Assert.That(invalid.Cancelled);
            Assert.That(hands.TryPickupAnyHand(user, SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0))));
            actions.PerformAction(user, parry, new CFActivityInstantEvent());
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(user, CFBonusStat.ArmorClass), Is.EqualTo(expected));
            if (refill)
                SEntMan.EventBus.RaiseLocalEvent(user, new CFTurnRefilledEvent());
            else
                Assert.That(hands.TryDrop(user, weapon, checkActionBlocker: false));
            Assert.That(bonuses.Total(user, CFBonusStat.ArmorClass), Is.Zero);
        });
    }

    [Test]
    public async Task CombatAssessmentRewardsACriticalHitAndProtectsTheTargetFromRepeatAssessments()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(high: CFAbility.Intelligence);
            var ally = Hero(2);
            var foe = Foe(1);
            var action = SEntMan.SpawnAttachedTo("CFActCombatAssessment", _map.Local(0, 0));
            var recall = (CFRecallEffect) SEntMan.GetComponent<CFStrikeActionComponent>(action).OnHit.Single();
            Assert.That(recall.CombatAssessment, Is.True);
            Assert.That(Maneuvers.RecallCircumstanceBonus(user, foe, true, CFDegree.Success), Is.Zero);
            Assert.That(Maneuvers.RecallCircumstanceBonus(user, foe, true, CFDegree.CriticalSuccess), Is.EqualTo(2));
            var style = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            style.ObservationalAnalysis = true;
            Assert.That(Maneuvers.RecallCircumstanceBonus(user, foe, true, CFDegree.CriticalSuccess), Is.EqualTo(2));
            var hit = new CFEffectArgs { User = user, Target = foe, Source = action, Degree = CFDegree.CriticalSuccess };
            recall.Apply(SEntMan, hit);
            Assert.That(Conditions.CanRecall(user, foe), Is.False);
            recall.Apply(SEntMan, hit with { User = ally });
            Assert.That(Conditions.CanRecall(ally, foe), Is.True);
            var condition = Conditions.Ensure(foe);
            Assert.That(condition.AssessmentImmuneUntil, Is.GreaterThan(System.TimeSpan.Zero));
            condition.AssessmentImmuneUntil = System.TimeSpan.Zero;
            recall.Apply(SEntMan, hit with { User = ally });
            Assert.That(Conditions.CanRecall(ally, foe), Is.False);
        });
    }

    [Test]
    public async Task OrdinaryDirtyTrickRequiresAFreeHandBeforeSpendingAnAction()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(high: CFAbility.Dexterity);
            var foe = Foe(1);
            var hands = SEntMan.System<SharedHandsSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFDirtyTrick"));
            var trick = actions.GetActions(user).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActDirtyTrick");
            bool Allowed()
            {
                var attempt = new ActionAttemptEvent(user, foe);
                SEntMan.EventBus.RaiseLocalEvent(trick.Owner, ref attempt);
                return !attempt.Cancelled;
            }

            var dagger = SEntMan.SpawnAttachedTo("CFDagger", _map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(user, dagger));
            Assert.That(hands.TryPickupAnyHand(user, SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0))));
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(user);
            var before = pool.Stamina;
            Assert.That(Allowed(), Is.False);
            actions.PerformAction(user, trick, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(Conditions.Clumsy(foe), Is.Zero);
            Assert.That(hands.TryDrop(user, dagger, checkActionBlocker: false));
            Assert.That(Allowed());
            actions.PerformAction(user, trick, new CFActivityTargetEvent { Target = foe });
            Assert.That(Conditions.Clumsy(foe), Is.EqualTo(1));
        });
    }

    [TestCase("CFBonMot", CFAbility.Charisma)]
    [TestCase("CFDirtyTrick", CFAbility.Dexterity)]
    public async Task SkillFeatsWorkWithoutASwashbucklerStyle(string id, CFAbility ability)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero(high: ability);
            var target = Foe(1);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            options.PanacheStyle = true;
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(id));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(user).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id.Replace("CF", "CFAct"));
            actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(options.Panache, Is.False);
            if (id == "CFBonMot")
            {
                Assert.That(Conditions.CanRetort(target));
                Assert.That(Conditions.TryRetort(target));
                Assert.That(Conditions.CanRetort(target), Is.False);
            }
            else
            {
                Assert.That(Conditions.Clumsy(target), Is.EqualTo(1));
                Conditions.ApplyCondition(target, CFConditionKind.Clumsy, 2, 60f, user, 15);
                Assert.That(Conditions.TryFixTrick(target));
                Assert.That(Conditions.Clumsy(target), Is.EqualTo(2));
            }
        });
    }

    [Test]
    public async Task QuipsAndTricksCanBackfireAndAwardPanacheForTheMatchingStyle()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Hero();
            var target = Foe(1);
            var bonuses = SEntMan.System<CFBonusSystem>();
            var style = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            style.PanacheStyle = true;
            style.WitPanache = true;
            Conditions.BonMot(user, target, CFDegree.CriticalFailure);
            Assert.That(bonuses.Total(user, CFBonusStat.Will), Is.EqualTo(-2));
            Assert.That(Conditions.CanRetort(user), Is.False);
            Conditions.BonMot(user, target, CFDegree.Success);
            Assert.That(bonuses.Total(user, CFBonusStat.Will), Is.Zero);
            Assert.That(style.Panache);
            style.Panache = false;
            var rascal = Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>("StyleRascal"));
            SEntMan.System<CFCharacterFeatureSystem>().Apply(user, rascal.Grants, "choice:StyleRascal");
            Assert.That(style.RascalPanache);
            Conditions.DirtyTrick(user, target, CFDegree.CriticalSuccess);
            Assert.That(style.Panache);
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(target).TrickUntil, Is.EqualTo(System.TimeSpan.MaxValue));
            Conditions.DirtyTrick(user, target, CFDegree.CriticalFailure);
            Assert.That(Conditions.IsProne(user));
        });
    }

    [Test]
    public async Task EntryPointsFollowTheSameRules()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(high: CFAbility.Charisma);
            var foe = Foe(1);
            var ally = Hero(1);

            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Feint, foe), Is.False, "Feint needs training.");
            Combat(hero).TrainedSkills.Add("Deception");
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Feint, foe));
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Feint, ally), Is.False, "Allies are not fooled.");
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Sneak), Is.False, "Sneak needs to be hiding first.");
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Aid, ally));

            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.Feint, foe));
            Assert.That(Conditions.IsOffGuardTo(foe, hero));
            Assert.That(Stamina(hero), Is.EqualTo(2f));

            SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina = 0f;
            Assert.That(Maneuvers.CanUse(hero, CFBasicAction.Aid, ally), Is.False, "No actions left.");
            Assert.That(Maneuvers.TryUse(hero, CFBasicAction.Aid, ally), Is.False);
        });
    }
}
