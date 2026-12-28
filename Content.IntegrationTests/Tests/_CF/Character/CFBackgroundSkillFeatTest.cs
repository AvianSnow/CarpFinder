using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.Character;
using Content.Server.CF.Crafting;
using Content.Server.CF.ZLevels.Ladder;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Medicine;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>The skill feats backgrounds hand out most, each checked in the action it changes.</summary>
[TestFixture]
[TestOf(typeof(CFSkillFeatSystem))]
public sealed class CFBackgroundSkillFeatTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSkillFeatTestHero
  components:
  - type: CFCombatant
    level: 3
    maxHp: 60
    currentHp: 60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFExperience

- type: entity
  parent: CFHealingPotionMinor
  id: CFSkillFeatTestPotion
  components:
  - type: CFItem
    level: 1
    rarity: Uncommon

- type: cfBackground
  id: CFSkillFeatTestStreets
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFStreetwise ]

- type: cfBackground
  id: CFSkillFeatTestSteady
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFAssurance ]

- type: cfBackground
  id: CFSkillFeatTestLearned
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFAdditionalLore ]
";

    private CFDevMap _map = default!;
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Hero(params string[] trained)
    {
        var hero = SEntMan.SpawnAttachedTo("CFSkillFeatTestHero", _map.Local(0, 0));
        Combat(hero).TrainedSkills.AddRange(trained);
        return hero;
    }

    private CFCombatantComponent Combat(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);

    private void Ability(EntityUid uid, CFAbility ability, int modifier)
        => SEntMan.GetComponent<CFAbilityScoreComponent>(uid).AbilityModifiers[ability] = modifier;

    private void Take(EntityUid hero, string feat, string pick = null)
    {
        if (pick != null)
        {
            SEntMan.GetComponent<CFExperienceComponent>(hero).OptionPicks.Add(new CFOptionPick
            {
                Source = feat,
                Slot = 0,
                Value = CFOptionChoices.NamedPrefix + pick,
            });
        }

        SEntMan.System<CFCharacterSpawnSystem>().ApplyFeat(hero, Server.ProtoMan.Index<CFFeatPrototype>(feat));
    }

    private void Assure(EntityUid hero, string skill)
    {
        Take(hero, "CFAssurance", skill);
        SEntMan.System<CFSkillFeatSystem>().SetAssured((hero, SEntMan.GetComponent<CFSkillFeatsComponent>(hero)), true);
    }

    [Test]
    public async Task AssuranceGivesTenAndProficiencyAndNothingElse()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Athletics");
            Ability(hero, CFAbility.Strength, -30);
            Take(hero, "CFAssurance", "Athletics");
            Assert.That(Conditions.RollSkillAgainst(hero, "Athletics", CFAbility.Strength, 15, out _).IsSuccess(), Is.False,
                "Off until the player switches it on.");

            var click = new CFAssuranceAlertEvent { User = hero };
            SEntMan.EventBus.RaiseLocalEvent(hero, click);
            Assert.That(SEntMan.GetComponent<CFSkillFeatsComponent>(hero).Assured);

            // Trained at level 3 is +5.
            for (var i = 0; i < 20; i++)
            {
                Assert.That(Conditions.RollSkillAgainst(hero, "Athletics", CFAbility.Strength, 15, out var total), Is.EqualTo(CFDegree.Success));
                Assert.That(total, Is.EqualTo(15));
                Assert.That(Conditions.RollSkillAgainst(hero, "Athletics", CFAbility.Strength, 16, out _), Is.EqualTo(CFDegree.Failure));
            }

            Conditions.RollSkillAgainst(hero, "Acrobatics", CFAbility.Dexterity, 90, out _);
            Assert.That(Conditions.RollSkillAgainst(hero, "Acrobatics", CFAbility.Dexterity, 90, out _), Is.EqualTo(CFDegree.CriticalFailure),
                "Another skill is still rolled.");

            var again = new CFAssuranceAlertEvent { User = hero };
            SEntMan.EventBus.RaiseLocalEvent(hero, again);
            Assert.That(SEntMan.GetComponent<CFSkillFeatsComponent>(hero).Assured, Is.False);
        });
    }

    [Test]
    public async Task AssuranceCoversManeuversAndGroupChecksAndStillCountsTheAttack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Athletics");
            var foe = Hero();
            Assure(hero, "Athletics");
            Ability(hero, CFAbility.Strength, -30);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            for (var i = 0; i < 4; i++)
            {
                Conditions.RollSkill(hero, foe, "Athletics", CFAbility.Strength, CFDefenseType.Reflex, out var die, out var total,
                    attackTrait: true, map: CFAttackMap.Count);
                Assert.That((die, total), Is.EqualTo((10, 15)), "The multiple attack penalty never applies.");
            }

            Assert.That(pool.MapAttacks, Is.GreaterThan(0), "The next Strike still takes the penalty.");
            var group = Conditions.RollGroupSkill(hero, "Athletics", CFAbility.Strength, new List<EntityUid> { foe }, 0, _ => 15);
            Assert.That(group.Single(), Is.EqualTo(CFDegree.Success));
        });
    }

    [Test]
    public async Task AssuranceNeedsTrainingAndMisfortuneCancelsIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var untrained = Hero();
            Assure(untrained, "Athletics");
            Ability(untrained, CFAbility.Strength, -60);
            Conditions.RollSkillAgainst(untrained, "Athletics", CFAbility.Strength, 10, out var low);
            Assert.That(low, Is.LessThan(0));

            var hero = Hero("Athletics");
            Assure(hero, "Athletics");
            Ability(hero, CFAbility.Strength, -60);
            SEntMan.System<CFBonusSystem>().GrantMisfortune(hero, 60f, lasts: false);
            Conditions.RollSkillAgainst(hero, "Athletics", CFAbility.Strength, 10, out var rolled);
            Assert.That(rolled, Is.LessThan(0), "Fortune and misfortune cancel, so the check is rolled.");
            Conditions.RollSkillAgainst(hero, "Athletics", CFAbility.Strength, 10, out var assured);
            Assert.That(assured, Is.EqualTo(15), "The misfortune is spent.");
        });
    }

    [Test]
    public async Task RiskySurgeryTurnsASuccessIntoACriticalSuccess()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var medicine = SEntMan.System<CFMedicineSystem>();
            var healer = Hero("Medicine");
            // Assurance makes the check a plain success against DC 15.
            Assure(healer, "Medicine");
            var patient = Hero();
            Combat(patient).MaxHp = 200;
            Combat(patient).CurrentHp = 100;
            Assert.That(medicine.TreatWounds(healer, patient, 15), Is.EqualTo(CFDegree.Success));

            Combat(patient).CurrentHp = 100;
            Assert.That(medicine.TreatWounds(healer, patient, 15, risky: true), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(Combat(patient).CurrentHp, Is.InRange(100 - 8 + 4, 100 - 1 + 32));
        });
    }

    [Test]
    public async Task SpecialtyCraftingHelpsOnlyItsOwnGoods()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var bench = SEntMan.System<CFWorkbenchSystem>();
            var smith = Hero("Crafting");
            Take(smith, "CFSpecialtyCrafting", "Blacksmithing");
            var iron = Server.ProtoMan.Index<CFCraftingRecipePrototype>("RatArmor");
            var sewn = Server.ProtoMan.EnumeratePrototypes<CFCraftingRecipePrototype>().First(recipe => recipe.Tag == "CFRecipeSewing");
            Assert.That(bench.SpecialtyBonus(smith, iron), Is.EqualTo(1));
            Assert.That(bench.SpecialtyBonus(smith, sewn), Is.Zero);
            Combat(smith).ProficiencyRanks["Crafting"] = CFProficiencyRank.Master;
            Assert.That(bench.SpecialtyBonus(smith, iron), Is.EqualTo(2));

            SEntMan.System<CFBonusSystem>().AddBonus(smith, CFBonusStat.SkillChecks, CFBonusType.Circumstance, 3, 60f);
            Assert.That(bench.SpecialtyBonus(smith, iron), Is.Zero, "Circumstance bonuses do not add up.");

            // Every specialty on offer has something to make.
            var made = Server.ProtoMan.EnumeratePrototypes<CFCraftingRecipePrototype>().Select(CFCraftSpecialties.Of).ToHashSet();
            foreach (var option in Server.ProtoMan.Index<CFFeatPrototype>("CFSpecialtyCrafting").Choices.Single().Options)
            {
                Assert.That(System.Enum.TryParse<CFCraftSpecialty>(option, out var specialty), option);
                Assert.That(made, Does.Contain((CFCraftSpecialty?) specialty));
            }
        });
    }

    [Test]
    public async Task AdditionalLoreImprovesByItself()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Take(hero, "CFAdditionalLore", "LoreMining");
            Assert.That(Combat(hero).LoreNames, Is.EqualTo(new[] { "Mining" }));
            var build = new CFCharacterBuildData { Background = "CFSkillFeatTestLearned" };
            foreach (var (level, rank) in new[]
                     {
                         (1, CFProficiencyRank.Trained), (3, CFProficiencyRank.Expert), (6, CFProficiencyRank.Expert), (7, CFProficiencyRank.Master),
                     })
            {
                Combat(hero).Level = level;
                Assert.That(CFDefense.SkillRank(Server.ProtoMan, Combat(hero), "Lore"), Is.EqualTo(rank));
                Assert.That(CFSkills.BuildRank(Server.ProtoMan, build, "Human", "Lore", level), Is.EqualTo(rank), "The builder agrees.");
            }
        });
    }

    [Test]
    public async Task ChangingBackgroundTakesTheFeatAndItsPickWithIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");

            void Build(string background, string pick = null)
            {
                var build = new CFCharacterBuildData { Class = "Fighter", Background = background };
                if (pick != null)
                {
                    var source = Server.ProtoMan.Index<CFBackgroundPrototype>(background).SkillFeats.Single().Id;
                    build.OptionPicks.Add(new CFOptionPick { Source = source, Slot = 0, Value = CFOptionChoices.NamedPrefix + pick });
                }

                SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, human.WithCFBuild(build));
            }

            string Assured() => SEntMan.TryGetComponent(hero, out CFSkillFeatsComponent feats) ? feats.AssuredSkill : null;
            bool Streetwise() => SEntMan.GetComponent<CFCombatOptionsComponent>(hero).Streetwise;

            Build("CFSkillFeatTestStreets");
            Assert.That(Streetwise());
            Build("CFSkillFeatTestSteady", "Athletics");
            Assert.That(Streetwise(), Is.False);
            Assert.That(Assured(), Is.EqualTo("Athletics"));
            Build("CFSkillFeatTestSteady", "Stealth");
            Assert.That(Assured(), Is.EqualTo("Stealth"));
            Build("CFSkillFeatTestLearned", "LoreMining");
            Assert.That(Assured(), Is.Null);
            Assert.That(Combat(hero).LoreNames, Is.EqualTo(new[] { "Mining" }));
            Build("CFSkillFeatTestLearned", "LoreFishing");
            Assert.That(Combat(hero).LoreNames, Is.EqualTo(new[] { "Fishing" }));
            Build("CFSkillFeatTestStreets");
            Assert.That(Streetwise(), "It comes back.");
            Assert.That(Combat(hero).LoreNames, Is.Empty);
            Assert.That(Combat(hero).AdditionalLore, Is.False);
        });
    }

    [Test]
    public async Task StreetwiseAndCraftersAppraisalSwapTheSkill()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var attitudes = SEntMan.System<CFNpcAttitudeSystem>();
            var hero = Hero("Society", "Crafting");
            Ability(hero, CFAbility.Intelligence, 40);
            Assert.That(attitudes.GatherSkill(hero, out _), Is.EqualTo("Diplomacy"));
            Take(hero, "CFStreetwise");
            Assert.That(attitudes.GatherSkill(hero, out var ability), Is.EqualTo("Society"));
            Assert.That(ability, Is.EqualTo(CFAbility.Intelligence));
            Ability(hero, CFAbility.Charisma, 60);
            Assert.That(attitudes.GatherSkill(hero, out _), Is.EqualTo("Diplomacy"), "Whichever is better.");

            var identify = SEntMan.System<CFIdentifySystem>();
            var potion = SEntMan.SpawnAttachedTo("CFSkillFeatTestPotion", _map.Local(0, 0));
            Assert.That(identify.TryIdentify(hero, potion), Is.Null, "Not trained in any tradition's skill.");
            Take(hero, "CFCrafterSAppraisal");
            Assert.That(identify.TryIdentify(hero, potion)?.IsSuccess(), Is.True, "Even a natural 1 is a success.");
        });
    }

    [Test]
    public async Task DubiousKnowledgeGivesOneTruthAndOneError()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var foe = Hero();
            var truth = maneuvers.RecallText(foe, 3, CFDegree.Success);
            var trueFirst = 0;
            for (var i = 0; i < 60; i++)
            {
                var lines = maneuvers.DubiousText(foe, 3).Split('\n');
                Assert.That(lines, Has.Length.EqualTo(3));
                Assert.That(lines.Skip(1).Count(line => line == truth), Is.EqualTo(1));
                if (lines[1] == truth)
                    trueFirst++;
            }

            Assert.That(trueFirst, Is.InRange(1, 59), "The order must not give it away.");
        });
    }

    [Test]
    public async Task CombatClimberKeepsOneHandFull()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            bool Climbs(bool feat, int held)
            {
                var hero = Hero("Athletics");
                Ability(hero, CFAbility.Strength, 60);
                if (feat)
                    Take(hero, "CFCombatClimber");
                for (var i = 0; i < held; i++)
                    Assert.That(hands.TryPickupAnyHand(hero, SEntMan.SpawnAttachedTo("CFDagger", _map.Local(0, 0))));
                var wall = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(1, 0));
                var ladder = SEntMan.EnsureComponent<CFLadderCheckComponent>(wall);
                ladder.Dc = 10;
                return SEntMan.System<CFLadderCheckSystem>().TryGrip((wall, ladder), hero);
            }

            Assert.That(Climbs(false, 0));
            Assert.That(Climbs(false, 1), Is.False);
            Assert.That(Climbs(true, 1));
            Assert.That(Climbs(true, 2), Is.False);
        });
    }

    [Test]
    public async Task ExperiencedTrackerWalksAndABargainHunterEarnsWithDiplomacy()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var actions = SEntMan.System<CFSkillActionSystem>();
            var hero = Hero("Survival", "Diplomacy");
            Assert.That(actions.TrackPenalty(hero, moving: false), Is.Zero);
            Assert.That(actions.TrackPenalty(hero, moving: true), Is.EqualTo(-5));
            Combat(hero).ProficiencyRanks["Survival"] = CFProficiencyRank.Master;
            Assert.That(actions.TrackPenalty(hero, moving: true), Is.Zero);

            var board = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(1, 0));
            Assert.That(actions.StartJob(hero, board, CFAbilitySkill.Diplomacy), Is.False);
            Take(hero, "CFBargainHunter");
            Assert.That(actions.StartJob(hero, board, CFAbilitySkill.Diplomacy));
        });
    }

    [Test]
    public async Task EveryPickHasAName()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "CFAssurance", "CFSpecialtyCrafting", "CFAdditionalLore" })
            {
                foreach (var option in Server.ProtoMan.Index<CFFeatPrototype>(id).Choices.Single().Options)
                    Assert.That(Loc.TryGetString(CFOptionChoices.NamedLabel(CFOptionChoices.NamedPrefix + option), out _), option);
            }
        });
    }
}

/// <summary>Experienced Professional's pay needs no game.</summary>
[TestFixture]
public sealed class CFProfessionalPayTest
{
    [TestCase(CFProficiencyRank.Trained, CFDegree.CriticalFailure, 10)]
    [TestCase(CFProficiencyRank.Trained, CFDegree.Failure, 10)]
    [TestCase(CFProficiencyRank.Expert, CFDegree.CriticalFailure, 10)]
    [TestCase(CFProficiencyRank.Expert, CFDegree.Failure, 20)]
    [TestCase(CFProficiencyRank.Expert, CFDegree.Success, 80)]
    public void Pays(CFProficiencyRank rank, CFDegree degree, int copper)
    {
        Assert.That(CFEarnIncome.ProfessionalPay(4, rank, degree), Is.EqualTo(copper));
    }
}
