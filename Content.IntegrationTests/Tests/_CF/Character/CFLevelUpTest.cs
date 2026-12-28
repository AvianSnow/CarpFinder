using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Languages;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The lobby builds level 1. Each later level waits for the player to take it on the character sheet, with the picks
/// they made there, and the server reads only that level's picks.
/// </summary>
[TestFixture]
[TestOf(typeof(CFLevelUp))]
public sealed class CFLevelUpTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLevelUpTestHero
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
";

    private CFDevMap _map = default!;

    private IPrototypeManager Protos => Server.ProtoMan;

    private EntityUid Hero(CFCharacterBuildData build)
    {
        var hero = SEntMan.SpawnAttachedTo("CFLevelUpTestHero", _map.Local(0, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
        return hero;
    }

    private int Level(EntityUid hero) => SEntMan.GetComponent<CFCombatantComponent>(hero).Level;

    [Test]
    public async Task RetrainingWaitsForOneGMApprovalAndPreservesOtherPicks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassTrainedSkills = new() { "Athletics" },
                SkillIncreaseLevel3 = "Athletics",
                SkillIncreaseLevel5 = "Religion",
            });
            var experience = SEntMan.System<CFExperienceSystem>();
            experience.AddXpAndLevelUp(hero, 4 * CFExperienceComponent.XpPerLevel + 43);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            const CFLevelSlot slot = CFLevelSlot.SkillIncrease;
            Assert.That(experience.RequestChange(hero, 7, slot, "Nature"), Is.False);
            Assert.That(experience.RequestChange(hero, 3, CFLevelSlot.GeneralFeat, "Nature"), Is.False);
            Assert.That(experience.RequestChange(hero, 3, slot, "Unknown"), Is.False);
            Assert.That(experience.RequestChange(hero, 3, slot, "Nature"));
            var id = xp.Retraining!.Value.Number;
            Assert.That(experience.PendingRetraining().Count(), Is.EqualTo(1));
            Assert.That(experience.RequestChange(hero, 5, slot, "Occultism"), Is.False);
            Assert.That(combat.SkillIncreases, Is.EquivalentTo(new[] { "Athletics", "Religion" }));
            Assert.That(CFLevelUp.Pick(xp.Build!, slot, 3), Is.EqualTo("Athletics"));

            experience.ResolveRetraining(id + 1, true);
            Assert.That(xp.Retraining, Is.Not.Null);
            experience.ResolveRetraining(id, true);
            Assert.That(xp.Retraining, Is.Null);
            Assert.That(CFLevelUp.Pick(xp.Build!, slot, 3), Is.EqualTo("Nature"));
            Assert.That(xp.SkillIncreaseLevel3, Is.EqualTo("Nature"));
            Assert.That(xp.Xp, Is.EqualTo(43));
            Assert.That(combat.SkillIncreases, Is.EquivalentTo(new[] { "Nature", "Religion" }));
            Assert.That(CFDefense.SkillRank(Protos, combat, "Athletics"), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFDefense.SkillRank(Protos, combat, "Nature"), Is.EqualTo(CFProficiencyRank.Trained));
            experience.ResolveRetraining(id, true);
            Assert.That(combat.SkillIncreases, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task RetrainingSwapsOnlyTheApprovedFeatAndKeepsIndependentSources()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var experience = SEntMan.System<CFExperienceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var hero = Hero(new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassTrainedSkills = new() { "Athletics" },
                SkillFeatLevel2 = "CFTitanWrestler",
                GeneralFeatLevel3 = "CFDiehard",
                SkillIncreaseLevel3 = "Athletics",
            });
            experience.AddXpAndLevelUp(hero, 2 * CFExperienceComponent.XpPerLevel);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.TitanWrestler);
            Assert.That(options.Diehard);
            const CFLevelSlot skill = CFLevelSlot.SkillFeat;
            Assert.That(experience.RequestChange(hero, 2, skill, "CFPowerfulLeap"), Is.False,
                "The character did not have expert Athletics at level 2.");
            Assert.That(experience.RequestChange(hero, 2, skill, "CFRide"), Is.False);
            Assert.That(experience.RequestChange(hero, 3, CFLevelSlot.GeneralFeat, "CFToughness"), Is.False,
                "This request would require changing the character's hit points.");
            Assert.That(experience.RequestChange(hero, 2, skill, "CFQuickJump"));
            Assert.That(options.QuickJump, Is.False);
            experience.ResolveRetraining(xp.Retraining!.Value.Number, true);

            Assert.That(xp.SkillFeatLevel2, Is.EqualTo("CFQuickJump"));
            Assert.That(xp.Build!.SkillFeatLevel2?.Id, Is.EqualTo("CFQuickJump"));
            Assert.That(options.TitanWrestler, Is.False);
            Assert.That(options.QuickJump);
            Assert.That(features.HasFeat(hero, "CFTitanWrestler"), Is.False);
            Assert.That(features.HasFeat(hero, "CFQuickJump"));
            Assert.That(options.Diehard);

            features.SetOption(hero, CFCombatOption.QuickJump, "class:OtherSource");
            xp.RetrainReadyAt = System.TimeSpan.Zero;
            Assert.That(experience.RequestChange(hero, 2, skill, "CFTitanWrestler"));
            experience.ResolveRetraining(xp.Retraining!.Value.Number, true);
            Assert.That(options.QuickJump, "The other source still gives Quick Jump.");
            Assert.That(features.HasFeat(hero, "CFQuickJump"), Is.False);
            Assert.That(options.TitanWrestler);
            Assert.That(xp.GeneralFeatLevel3, Is.EqualTo("CFDiehard"));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RetrainingAnActionRespectsOtherSources(bool alsoFromClass)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid original = default;
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassTrainedSkills = new() { "Diplomacy", "Thievery" },
                SkillFeatLevel2 = "CFBonMot",
            });
            var experience = SEntMan.System<CFExperienceSystem>();
            experience.AddXpAndLevelUp(hero, CFExperienceComponent.XpPerLevel);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var actions = SEntMan.System<SharedActionsSystem>();
            EntityUid[] WithId(string id) => actions.GetActions(hero)
                .Where(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id)
                .Select(a => a.Owner).ToArray();
            original = WithId("CFActBonMot").Single();
            if (alsoFromClass)
                SEntMan.System<CFCharacterFeatureSystem>().GrantAction(hero, "CFActBonMot", "class:test");
            Assert.That(experience.RequestChange(hero, 2, CFLevelSlot.SkillFeat, "CFDirtyTrick"));
            Assert.That(WithId("CFActDirtyTrick"), Is.Empty);
            experience.ResolveRetraining(xp.Retraining!.Value.Number, true);
            Assert.That(WithId("CFActDirtyTrick"), Has.Length.EqualTo(1));
            Assert.That(WithId("CFActBonMot"), Has.Length.EqualTo(alsoFromClass ? 1 : 0));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(original), Is.EqualTo(alsoFromClass)));
    }

    [Test]
    public async Task RetrainingChecksOldPrerequisitesAndLaterCaps()
    {
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Fighter",
                Level = 7,
                ClassTrainedSkills = new() { "Stealth", "Nature" },
                SkillIncreaseLevel3 = "Stealth",
                SkillIncreaseLevel5 = "Nature",
                SkillFeatLevel4 = "CFArmoredStealth",
            };
            var request = new CFRetraining(1, 3, CFLevelSlot.SkillIncrease, "Stealth", "Survival");
            Assert.That(request.Preview(Protos, build, null), Is.Null, "Expert Stealth was required at level 4.");
            Assert.That(build.SkillFeatLevel4, Is.Not.Null);
            build.SkillFeatLevel4 = null;
            Assert.That((request with { To = "Nature" }).Preview(Protos, build, null), Is.Null,
                "This would waste the Nature increase at level 5.");
            Assert.That(request.Preview(Protos, build, null), Is.Not.Null);
            Assert.That(build.SkillIncreaseLevel3?.Id, Is.EqualTo("Stealth"));
        });
    }

    [Test]
    public async Task RetrainingDeclineWithdrawalAndStaleApprovalsLeaveTheCharacterAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var experience = SEntMan.System<CFExperienceSystem>();
            var hero = Hero(new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassTrainedSkills = new() { "Stealth" },
                SkillIncreaseLevel3 = "Stealth",
            });
            experience.AddXpAndLevelUp(hero, 2 * CFExperienceComponent.XpPerLevel);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            int Ask()
            {
                xp.RetrainReadyAt = System.TimeSpan.Zero;
                Assert.That(experience.RequestChange(hero, 3, CFLevelSlot.SkillIncrease, "Nature"));
                return xp.Retraining!.Value.Number;
            }

            var withdrawn = Ask();
            experience.CancelRequest(hero, withdrawn);
            var declined = Ask();
            experience.ResolveRetraining(withdrawn, true);
            Assert.That(xp.Retraining?.Number, Is.EqualTo(declined));
            experience.ResolveRetraining(declined, false);
            Assert.That(xp.Retraining, Is.Null);
            var stale = Ask();
            xp.Build!.SkillFeatLevel4 = "CFArmoredStealth";
            experience.AddXpAndLevelUp(hero, CFExperienceComponent.XpPerLevel);
            experience.ResolveRetraining(stale, true);
            Assert.That(xp.Retraining, Is.Null);
            Assert.That(xp.Build.SkillFeatLevel4, Is.Not.Null);
            Assert.That(xp.SkillIncreaseLevel3, Is.EqualTo("Stealth"));
            Assert.That(combat.SkillIncreases, Is.EquivalentTo(new[] { "Stealth" }));
        });
    }

    [Test]
    public async Task LaterPicksAreValidatedAndStopAtTen()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassTrainedSkills = new() { "Athletics" },
                SkillIncreaseLevel3 = "Athletics",
                AbilityBoostsLevel5 = new() { CFAbility.Strength, CFAbility.Dexterity },
            };
            CFLevelUp.SetPick(build, CFLevelSlot.SkillIncrease, 9, "Athletics");
            var hero = Hero(build);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers;
            scores[CFAbility.Strength] = 4;
            scores[CFAbility.Dexterity] = 3;
            var experience = SEntMan.System<CFExperienceSystem>();
            experience.AddXpAndLevelUp(hero, 4 * CFExperienceComponent.XpPerLevel);
            Assert.That(xp.Build!.LaterPicks, Is.Empty);
            Assert.That(scores[CFAbility.Strength], Is.EqualTo(4));
            Assert.That(scores[CFAbility.Dexterity], Is.EqualTo(4));
            Assert.That(CFLevelUp.SkillOptions(Protos, xp.Build, xp.AncestryId, 6).Any(s => s.ID == "Athletics"), Is.False);
            experience.AddXp(hero, 6 * CFExperienceComponent.XpPerLevel);

            var sent = xp.Build.Clone();
            var feat = CFLevelUp.FeatOptions(Protos, sent, xp.AncestryId, CFLevelSlot.ClassFeat, 6).First();
            CFLevelUp.SetPick(sent, CFLevelSlot.ClassFeat, 6, feat.ID);
            CFLevelUp.SetPick(sent, CFLevelSlot.SkillIncrease, 7, "Athletics");
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(CFLevelUp.Pick(xp.Build, CFLevelSlot.SkillIncrease, 7), Is.Null);
            Assert.That(CFLevelUp.Pick(xp.Build, CFLevelSlot.ClassFeat, 6), Is.EqualTo(feat.ID));
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(CFDefense.SkillRank(Protos, combat, "Athletics"), Is.EqualTo(CFProficiencyRank.Master));
            Assert.That(CFSkills.BuildRank(Protos, xp.Build, xp.AncestryId, "Athletics", 7), Is.EqualTo(CFProficiencyRank.Master));

            sent = xp.Build.Clone();
            CFLevelUp.SetPick(sent, CFLevelSlot.ClassFeat, 6, null);
            CFLevelUp.SetPick(sent, CFLevelSlot.ClassFeat, 8, feat.ID);
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(CFLevelUp.Pick(xp.Build, CFLevelSlot.ClassFeat, 6), Is.EqualTo(feat.ID));
            Assert.That(CFLevelUp.Pick(xp.Build, CFLevelSlot.ClassFeat, 8), Is.Null);
            CFLevelUp.SetPick(sent, CFLevelSlot.SkillIncrease, 9, "Athletics");
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(CFLevelUp.Pick(xp.Build, CFLevelSlot.SkillIncrease, 9), Is.Null);

            sent.AbilityBoostsLevel10 = new() { CFAbility.Strength, CFAbility.Dexterity, CFAbility.Strength };
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(scores[CFAbility.Strength], Is.EqualTo(5));
            Assert.That(scores[CFAbility.Dexterity], Is.EqualTo(4));
            Assert.That(xp.Build.AbilityBoostsLevel10, Has.Count.EqualTo(2));
            Assert.That(experience.TryLevelUp(hero), Is.False);
            Assert.That(Level(hero), Is.EqualTo(10));
            Assert.That(xp.Xp, Is.EqualTo(CFExperienceComponent.XpPerLevel));
        });
    }

    [Test]
    public async Task XpWaitsForThePlayerToTakeTheLevel()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData { Class = "Fighter" });
            var experience = SEntMan.System<CFExperienceSystem>();
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);

            Assert.That(experience.TryLevelUp(hero), Is.False, "No XP yet.");
            experience.AddXp(hero, CFExperienceComponent.XpPerLevel);
            Assert.Multiple(() =>
            {
                Assert.That(Level(hero), Is.EqualTo(1), "XP alone does not level.");
                Assert.That(xp.CanLevelUp(Level(hero)));
                Assert.That(xp.Build, Is.Not.Null, "The build is kept for the Level Up tab.");
            });

            Assert.That(experience.TryLevelUp(hero));
            Assert.Multiple(() =>
            {
                Assert.That(Level(hero), Is.EqualTo(2));
                Assert.That(xp.Xp, Is.Zero);
                Assert.That(xp.CanLevelUp(2), Is.False);
                Assert.That(xp.Build!.Level, Is.EqualTo(2));
            });
        });
    }

    [Test]
    public async Task EarlierClassAndAncestrySlotsRejectUnrelatedOrHigherLevelFeats()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData { Class = "Fighter" });
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var sent = xp.Build!.Clone();
            sent.ClassFeatLevel2 = "CFWolfStance";
            sent.ClassFeatLevel4 = "CFTacticalReflexes";
            sent.AncestryFeatLevel5 = "CFDoubleSlice";
            var experience = SEntMan.System<CFExperienceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            experience.AddXp(hero, 4 * CFExperienceComponent.XpPerLevel);
            for (var level = 2; level <= 5; level++)
            {
                Assert.That(experience.TryLevelUp(hero, sent), Is.True);
                Assert.That(Level(hero), Is.EqualTo(level));
            }

            Assert.That(xp.Build!.ClassFeatLevel2, Is.Null);
            Assert.That(xp.Build.ClassFeatLevel4, Is.Null);
            Assert.That(xp.Build.AncestryFeatLevel5, Is.Null);
            Assert.That(xp.ClassFeatLevel2, Is.Null);
            Assert.That(xp.ClassFeatLevel4, Is.Null);
            Assert.That(xp.AncestryFeatLevel5, Is.Null);
            Assert.That(features.HasFeat(hero, "CFWolfStance"), Is.False);
            Assert.That(features.HasFeat(hero, "CFTacticalReflexes"), Is.False);
            Assert.That(features.HasFeat(hero, "CFDoubleSlice"), Is.False);
        });
    }

    [TestCase("CFTacticalReflexes", "CFWolfStance", false)]
    [TestCase("CFDoubleSlice", "CFDoubleSlice", true)]
    public async Task SavedLevelChoicesRetainOnlyTheFirstLegalGrant(string second, string fourth, bool validSecond)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData
            {
                Class = "Fighter",
                ClassFeatLevel2 = second,
                ClassFeatLevel4 = fourth,
                AncestryFeatLevel5 = "CFWolfStance",
            });
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            Assert.That(xp.ClassFeatLevel2, Is.EqualTo(validSecond ? second : null));
            Assert.That(xp.Build!.ClassFeatLevel4, Is.Null);
            Assert.That(xp.Build.AncestryFeatLevel5, Is.Null);
            SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, 4 * CFExperienceComponent.XpPerLevel);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.DoubleSlice, Is.EqualTo(validSecond));
            Assert.That(options.TacticalReflexes, Is.False);
            Assert.That(SEntMan.System<CFCharacterFeatureSystem>().HasFeat(hero, "CFWolfStance"), Is.False);
        });
    }

    [Test]
    public async Task TakingALevelReadsOnlyThatLevelsPicks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData { Class = "Fighter" });
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var sent = xp.Build!.Clone();

            var classFeat = CFLevelUp.FeatOptions(Protos, sent, xp.AncestryId, CFLevelSlot.ClassFeat, 2).First(feat => feat.Choices.Count == 0);
            var skillFeat = CFLevelUp.FeatOptions(Protos, sent, xp.AncestryId, CFLevelSlot.SkillFeat, 2).First(feat => feat.Choices.Count == 0);
            CFLevelUp.SetPick(sent, CFLevelSlot.ClassFeat, 2, classFeat.ID);
            CFLevelUp.SetPick(sent, CFLevelSlot.SkillFeat, 2, skillFeat.ID);
            sent.SkillIncreaseLevel3 = "Athletics";
            sent.ClassFeatLevel4 = classFeat.ID;

            var experience = SEntMan.System<CFExperienceSystem>();
            experience.AddXp(hero, CFExperienceComponent.XpPerLevel);
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.Multiple(() =>
            {
                Assert.That(xp.ClassFeatLevel2, Is.EqualTo(classFeat.ID));
                Assert.That(xp.SkillFeatLevel2, Is.EqualTo(skillFeat.ID));
                Assert.That(xp.Build!.SkillIncreaseLevel3, Is.Null, "Level 3's pick waits for level 3.");
                Assert.That(xp.Build.ClassFeatLevel4, Is.Null, "Level 4's too.");
                Assert.That(CFLevelUp.Unfilled(Protos, xp.Build, xp.AncestryId, 2, new Dictionary<CFAbility, int>()), Is.Zero);
            });
        });
    }

    /// <summary>
    /// A Sorcerer reached level 5 with an Intelligence boost but no language left to learn, and the sheet still asked for
    /// one. A slot with nothing to pick never counts.
    /// </summary>
    [Test]
    public async Task ALanguageWithNothingLeftToLearnIsNotAPickLeft()
    {
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Sorcerer",
                AbilityBoostsLevel5 = new List<CFAbility> { CFAbility.Intelligence },
            };
            var modifiers = new Dictionary<CFAbility, int> { [CFAbility.Intelligence] = 0 };
            Assert.That(CFLevelUp.NeedsLanguage(build, 5, modifiers), "The boost raises Intelligence.");

            var all = CFLevelUp.LanguageOptions(Protos, build, null, modifiers)
                .Select(language => new ProtoId<CFLanguagePrototype>(language.ID))
                .ToList();
            Assert.That(all, Is.Not.Empty);

            bool AsksForLanguage(IReadOnlyCollection<ProtoId<CFLanguagePrototype>> known)
            {
                return CFLevelUp.UnfilledSlots(Protos, build, null, 5, modifiers, known)
                    .Any(slot => slot.StartsWith(nameof(CFLevelSlot.Language)));
            }

            Assert.Multiple(() =>
            {
                Assert.That(AsksForLanguage(null), "With languages left, it is a pick.");
                Assert.That(AsksForLanguage(all), Is.False, "Knowing them all already, there is nothing to pick.");
            });

            build.Languages.Add(all[0]);
            Assert.That(AsksForLanguage(null), Is.False, "Picked.");
        });
    }

    [Test]
    public async Task TakingALevelWithPicksOpenWritesAReport()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        string file = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var hero = Hero(new CFCharacterBuildData { Class = "Fighter" });
                var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
                var experience = SEntMan.System<CFExperienceSystem>();
                var reports = SEntMan.System<CFLevelUpReportSystem>();
                var name = System.Guid.NewGuid().ToString("N");
                SEntMan.System<MetaDataSystem>().SetEntityName(hero, name);

                experience.AddXp(hero, CFExperienceComponent.XpPerLevel);
                Assert.That(experience.TryLevelUp(hero, xp.Build!.Clone()), "Open picks do not stop the level.");
                Assert.That(Level(hero), Is.EqualTo(2));

                var folder = reports.ReportFolder();
                Assert.That(System.IO.Directory.Exists(folder), folder);
                file = System.IO.Directory.GetFiles(folder, $"*_{name}_level2.json").SingleOrDefault();
                Assert.That(file, Is.Not.Null, "A report is written.");

                var report = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(file!))!;
                Assert.Multiple(() =>
                {
                    Assert.That(report["toLevel"]!.GetValue<int>(), Is.EqualTo(2));
                    Assert.That(report["unfilled"]!.AsArray().Select(node => node!.GetValue<string>()),
                        Has.Some.StartsWith(nameof(CFLevelSlot.ClassFeat)));
                    Assert.That(report["slots"]![nameof(CFLevelSlot.ClassFeat)]!["options"]!.AsArray(), Is.Not.Empty);
                    Assert.That(report["buildAfter"], Is.Not.Null);
                });
            });
        }
        finally
        {
            if (file != null && System.IO.File.Exists(file))
                System.IO.File.Delete(file);
        }
    }

    [Test]
    public async Task ATakenLevelWithEveryPickMadeWritesNoReport()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData { Class = "Fighter" });
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var sent = xp.Build!.Clone();
            CFLevelUp.SetPick(sent, CFLevelSlot.ClassFeat, 2, CFLevelUp.FeatOptions(Protos, sent, xp.AncestryId, CFLevelSlot.ClassFeat, 2).First(feat => feat.Choices.Count == 0).ID);
            CFLevelUp.SetPick(sent, CFLevelSlot.SkillFeat, 2, CFLevelUp.FeatOptions(Protos, sent, xp.AncestryId, CFLevelSlot.SkillFeat, 2).First(feat => feat.Choices.Count == 0).ID);

            var unfilled = CFLevelUp.UnfilledSlots(Protos, sent, xp.AncestryId, 2, new Dictionary<CFAbility, int>());
            Assert.That(unfilled, Is.Empty);
            Assert.That(SEntMan.System<CFLevelUpReportSystem>()
                .Report(hero, 2, unfilled, xp.Build, sent, sent, xp.AncestryId, new Dictionary<CFAbility, int>()), Is.Null);
        });
    }

    [Test]
    public async Task ACasterFillsTheSlotsItsLevelBrings()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData { Class = "Sorcerer" });
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var sent = xp.Build!.Clone();

            var slots = CFLevelUp.NewSpellSlots(Protos, sent, 2);
            Assert.That(slots, Is.Not.Empty, "A sorcerer gains a slot at level 2.");
            var picked = new List<string>();
            var tradition = CFSpellSlots.TraditionOf(Protos, sent);
            foreach (var slot in slots)
            {
                // A spell of the character's own tradition: the catalog's order is not fixed, and it also holds focus spells.
                var spell = Protos.EnumeratePrototypes<CFSpellPrototype>()
                    .First(spell => spell.Rank == slot.Rank
                                    && tradition != null
                                    && spell.HasTradition(tradition.Value)
                                    && Protos.HasIndex<EntityPrototype>("CF" + spell.ID)
                                    && !picked.Contains(spell.ID));
                picked.Add(spell.ID);
                sent.Spells.Add(new CFSpellPick { Rank = slot.Rank, Index = slot.Index, Spell = spell.ID });
            }

            var experience = SEntMan.System<CFExperienceSystem>();
            experience.AddXp(hero, CFExperienceComponent.XpPerLevel);
            Assert.That(experience.TryLevelUp(hero, sent));
            Assert.That(xp.SpellPicks.Select(pick => pick.Spell.Id), Is.SupersetOf(picked));
        });
    }

    [Test]
    public async Task TheSheetHasALevelUpTabAndGhostsCanRespawn()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new Content.Client.UserInterface.Systems.Character.Windows.CharacterWindow();
            Assert.That(window.LevelUpTab.Parent, Is.EqualTo(window.Tabs));
            _ = new Content.Client.UserInterface.Systems.Ghost.Widgets.GhostGui();
        });
    }

    [Test]
    public async Task TheLobbyOffersLevelOneSlotsOnly()
    {
        await Server.WaitAssertion(() =>
        {
            var wizard = Protos.Index(new ProtoId<CFClassPrototype>("Wizard"));
            var casting = wizard.Spellcasting!;
            var ranks = CFSpellSlots.ForClass(wizard);
            Assert.Multiple(() =>
            {
                Assert.That(ranks.Max(rank => rank.Rank), Is.EqualTo(1), "Only cantrips and rank 1 at level 1.");
                Assert.That(ranks.Single(rank => rank.Rank == 1).Count, Is.EqualTo(casting.SlotsAt(1)[0]));
            });
        });
    }
}
