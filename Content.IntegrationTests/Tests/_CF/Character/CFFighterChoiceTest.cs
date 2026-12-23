using System.Linq;
using System.Text.Json;
using Content.Client.CF.Character;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.Database;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFClassChoices))]
public sealed class CFFighterChoiceTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task FighterOffersRequireTheRightLevelSkillAndEarlierFeat()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var build = new CFCharacterBuildData { Class = "Fighter", ClassChoices = { "FighterAcrobatics" } };
            bool Offered(string id, int level) =>
                CFLevelUp.FeatOptions(prototypes, build, "Human", CFLevelSlot.ClassFeat, level)
                    .Any(feat => feat.ID == id);

            Assert.That(Offered("CFSlamDown", 4), Is.False);
            Assert.That(Offered("CFBarrelingChargeFighter", 4), Is.False);
            Assert.That(Offered("CFDisarmingStance", 6), Is.False);
            Assert.That(Offered("CFDisarmingTwist", 10), Is.False);
            Assert.That(Offered("CFQuickShieldBlock", 6), Is.False);
            Assert.That(Offered("CFQuickShieldBlock", 8));
            Assert.That(Offered("CFTacticalReflexes", 8), Is.False);
            Assert.That(Offered("CFTacticalReflexes", 10));
            CFClassChoices.Assign(prototypes, build, "FighterAthletics");
            Assert.That(Offered("CFSlamDown", 4));
            Assert.That(Offered("CFBarrelingChargeFighter", 4));
            Assert.That(Offered("CFDisarmingStance", 6));
            Assert.That(Offered("CFDisarmingTwist", 10));
            Assert.That(Offered("CFCrashingSlam", 10), Is.False);
            build.ClassFeatLevel4 = "CFSlamDown";
            Assert.That(Offered("CFCrashingSlam", 10));
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 6, "CFDisarmingStance");
            Assert.That(Offered("CFDisarmingStance", 8), Is.False);
        });
    }

    [Test]
    public async Task BuilderOffersTwoIndependentFighterSlots()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ProtoMan;
            var fighter = prototypes.Index<CFClassPrototype>("Fighter");
            Assert.That(CFOptionText.ClassKeyAbilities(prototypes, fighter), Does.Contain("Strength").And.Contain("Dexterity"));
            var slots = CFClassChoices.Slots(prototypes, fighter.ID);
            Assert.That(slots.Select(slot => slot.Id), Is.EquivalentTo(new[]
            {
                "cf-class-choice-fighter-key", "cf-class-choice-fighter-skill",
            }));
            var build = new CFCharacterBuildData { Class = "Fighter" };
            CFClassChoices.Assign(prototypes, build, "FighterStrength");
            CFClassChoices.Assign(prototypes, build, "FighterAthletics");
            CFClassChoices.Assign(prototypes, build, "FighterDexterity");
            Assert.That(CFClassChoices.TrainedSkills(prototypes, build), Is.EquivalentTo(new[] { "Athletics" }));
            CFClassChoices.Assign(prototypes, build, "FighterAcrobatics");
            Assert.That(CFClassChoices.KeyAbility(prototypes, build, fighter), Is.EqualTo(CFAbility.Dexterity));
            Assert.That(CFClassChoices.TrainedSkills(prototypes, build), Is.EquivalentTo(new[] { "Acrobatics" }));
            build.Class = "Wizard";
            CFClassChoices.Sanitize(prototypes, build);
            Assert.That(build.ClassChoices, Is.Empty);
        });
    }

    [TestCase("FighterStrength", CFAbility.Strength, "FighterAthletics", 0)]
    [TestCase("FighterDexterity", CFAbility.Dexterity, "FighterAcrobatics", 1)]
    public async Task SavedFighterUsesChosenBoostClassDcAndBackgroundReplacement(
        string key, CFAbility ability, string skill, int replacements)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var fighter = prototypes.Index<CFClassPrototype>("Fighter");
            var build = new CFCharacterBuildData
            {
                Class = fighter.ID,
                Background = "cf-background-acrobat",
                ClassChoices = { key, skill },
                ClassTrainedSkills = { "Medicine", "Society", "Nature" },
            };
            if (replacements > 0)
                build.ClassTrainedSkills.Add("Survival");

            var serialization = Server.ResolveDependency<ISerializationManager>();
            var node = serialization.WriteValue(build, alwaysWrite: true, notNullableOverride: true);
            using var document = JsonSerializer.SerializeToDocument(node.ToJsonNode());
            var loaded = serialization.Read<CFCharacterBuildData>(document.RootElement.ToDataNode(), notNullableOverride: true);
            Assert.That(loaded, Is.EqualTo(build));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(loaded);
            profile.EnsureValid(ServerSession!, IoCManager.Instance!);
            var training = CFSkills.ClassTraining(prototypes, profile.CFBuild, "Human", fighter);
            Assert.That(training.Replacements, Is.EqualTo(replacements));
            Assert.That(training.Slots, Is.EqualTo(3 + replacements));
            Assert.That(training.Picks, Is.EqualTo(build.ClassTrainedSkills));
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, profile);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(hero);
            Assert.That(combat.KeyAbility, Is.EqualTo(ability));
            Assert.That(scores.GetModifier(ability), Is.EqualTo(1));
            Assert.That(scores.GetModifier(ability == CFAbility.Strength ? CFAbility.Dexterity : CFAbility.Strength), Is.Zero);
            Assert.That(CFCasting.ClassDc(prototypes, combat, scores).Dc, Is.EqualTo(14));
            Assert.That(combat.TrainedSkills.Count(id => id == "Acrobatics"), Is.EqualTo(1));
            Assert.That(combat.TrainedSkills.Contains("Athletics"), Is.EqualTo(replacements == 0));
            Assert.That(combat.TrainedSkills.Contains("Survival"), Is.EqualTo(replacements == 1));
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(hero).ClassChoices, Is.EquivalentTo(new[] { key, skill }));
        });
    }

    [Test]
    public async Task DuplicatePicksCannotStackAndNegativeIntelligenceReducesFreeTraining()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var fighter = prototypes.Index<CFClassPrototype>("Fighter");
            var build = new CFCharacterBuildData
            {
                Class = fighter.ID,
                ClassChoices = { "FighterDexterity", "FighterStrength", "FighterAthletics", "FighterAcrobatics" },
                ClassTrainedSkills = { "Medicine", "Nature", "Society" },
            };
            CFClassChoices.Sanitize(prototypes, build);
            Assert.That(build.ClassChoices.Select(id => id.Id), Is.EquivalentTo(new[] { "FighterDexterity", "FighterAthletics" }));
            var training = CFSkills.ClassTraining(prototypes, build, "Lizardfolk", fighter);
            Assert.That(training.Slots, Is.EqualTo(2));
            Assert.That(training.Picks.Select(id => id.Id), Is.EquivalentTo(new[] { "Medicine", "Nature" }));
            Assert.That(training.Fixed, Does.Contain("Athletics").And.Not.Contain("Acrobatics"));
        });
    }
}
