using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFSkills))]
public sealed class CFBackgroundTrainingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string TestBackground = @"
- type: cfBackground
  id: CFBackgroundTrainingTestGrant
  name: cf-background-acolyte
  description: cf-background-description-acolyte
  trainedSkills: [ Religion, Medicine ]
  grants:
    - !type:CFGrantLore
      lore: Scribing
";

    [Test]
    public async Task ClericAcolyteReplacementSurvivesOnlyWhileTheSkillsOverlap()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var build = new CFCharacterBuildData
            {
                Class = "Cleric",
                Background = "cf-background-acolyte",
                // Older profiles could freely replace fixed background skills and send extra class picks.
                BackgroundTrainedSkills = new() { "Deception", "Intimidation", "Performance" },
                ClassTrainedSkills = new() { "Religion", "Lore", "Athletics", "Athletics", "Society", "Diplomacy", "Thievery" },
            };
            var cleric = prototypes.Index(new ProtoId<CFClassPrototype>("Cleric"));
            var training = CFSkills.ClassTraining(prototypes, build, "Human", cleric);
            Assert.That(training.Replacements, Is.EqualTo(1));
            Assert.That(training.Picks.Select(skill => skill.Id), Is.EqualTo(new[] { "Athletics", "Society", "Diplomacy" }));
            Assert.That(CFSkills.BuildRank(prototypes, build, "Human", "Religion", 1), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFSkills.BuildRank(prototypes, build, "Human", "Diplomacy", 1), Is.EqualTo(CFProficiencyRank.Trained));

            spawn.ApplyBuild(hero, profile.WithCFBuild(build));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(combat.TrainedSkills, Is.EquivalentTo(new[] { "Religion", "Lore", "Athletics", "Society", "Diplomacy" }));
            Assert.That(CFDefense.SkillRank(prototypes, combat, "Religion"), Is.EqualTo(CFProficiencyRank.Trained));

            build.Background = "cf-background-acrobat";
            training = CFSkills.ClassTraining(prototypes, build, "Human", cleric);
            Assert.That(training.Replacements, Is.Zero);
            spawn.ApplyBuild(hero, profile.WithCFBuild(build));
            Assert.That(combat.TrainedSkills, Is.EquivalentTo(new[] { "Religion", "Lore", "Acrobatics", "Athletics", "Society" }));
            Assert.That(CFSkills.BuildRank(prototypes, build, "Human", "Diplomacy", 1), Is.EqualTo(CFProficiencyRank.Untrained));
        });
    }

    [Test]
    public async Task ClassAndDeityEachReplaceARepeatedTrainingAndLoreStaysLore()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var cleric = prototypes.Index(new ProtoId<CFClassPrototype>("Cleric"));
            var build = new CFCharacterBuildData
            {
                Class = "Cleric",
                Deity = "Solhara",
                Background = "CFBackgroundTrainingTestGrant",
            };
            var training = CFSkills.ClassTraining(prototypes, build, "Human", cleric);
            Assert.That(training.Replacements, Is.EqualTo(2));
            Assert.That(training.Slots, Is.EqualTo(4));
            Assert.That(training.Fixed, Is.EquivalentTo(new[] { "Medicine", "Religion", "Lore" }));
            Assert.That(CFSkills.BuildRank(prototypes, build, "Human", "Lore", 1), Is.EqualTo(CFProficiencyRank.Trained));

            build.Class = "Animist";
            build.ClassChoices = new() { "PracticeSeer", "PrimaryCustodian", "SecondVanguard" };
            build.Background = "cf-background-acolyte";
            var animist = prototypes.Index(new ProtoId<CFClassPrototype>("Animist"));
            var apparitions = CFSkills.ClassTraining(prototypes, build, "Human", animist);
            Assert.That(apparitions.Replacements, Is.EqualTo(1), "Only Religion overlaps. Lore specialties share a row.");
            Assert.That(apparitions.Fixed.Count(id => id == "Lore"), Is.EqualTo(1));
        });
    }
}
