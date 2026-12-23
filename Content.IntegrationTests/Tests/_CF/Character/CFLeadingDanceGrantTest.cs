using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFLeadingDanceGrantTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Feat = "CFLeadingDance";
    private const string Dance = "CFActLeadingDance";
    private const string Destination = "CFActLeadingDanceDestination";

    [TestCase("StyleBattledancer", false)]
    [TestCase("StyleGymnast", true)]
    [TestCase("StyleGymnast", false)]
    public async Task AnyStyleCanLearnLeadingDanceWithPerformanceTraining(string style, bool trainPerformance)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var build = new CFCharacterBuildData
            {
                Class = "Swashbuckler",
                ClassChoices = { style },
                ClassTrainedSkills = { "Medicine", "Society", "Survival" },
            };
            build.ClassTrainedSkills.Add(trainPerformance ? "Performance" : "Thievery");
            var eligible = trainPerformance || style == "StyleBattledancer";
            bool Offered(int level) => CFLevelUp.FeatOptions(Server.ProtoMan, build, "Human", CFLevelSlot.ClassFeat, level)
                .Any(feat => feat.ID == Feat);
            Assert.That(Offered(2), Is.False);
            Assert.That(Offered(4), Is.EqualTo(eligible));

            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var experience = SEntMan.System<CFExperienceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            EntityUid[] Owned(string id) => actions.GetActions(hero)
                .Where(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id)
                .Select(a => a.Owner).ToArray();

            spawn.ApplyBuild(hero, human.WithCFBuild(build.Clone()));
            // Even the untrained character sends this pick, exercising server validation.
            build.ClassFeatLevel4 = Feat;
            experience.AddXp(hero, 3 * CFExperienceComponent.XpPerLevel);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(Owned(Dance), Is.Empty);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(features.HasFeat(hero, Feat), Is.EqualTo(eligible));
            Assert.That(Owned(Dance), Has.Length.EqualTo(eligible ? 1 : 0));
            Assert.That(Owned(Destination), Is.Empty);
            if (eligible)
            {
                var action = Owned(Dance).Single();
                Assert.That(SEntMan.System<CFActionPoolSystem>().ActionCount(action), Is.EqualTo(1));
                Assert.That(actions.GetEvent(action), Is.TypeOf<CFActivityTargetEvent>());
                var traits = SEntMan.GetComponent<CFTraitComponent>(action);
                Assert.That(traits.HasTrait("Bravado"), Is.True);
                Assert.That(traits.HasTrait("Move"), Is.True);
                Assert.That(SEntMan.HasComponent<CFFlourishComponent>(action), Is.False);
            }

            spawn.ApplyBuild(hero, human.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(features.HasFeat(hero, Feat), Is.False);
            Assert.That(Owned(Dance), Is.Empty);
        });
    }

    [Test]
    public async Task DestinationIsAFreeTemporaryPointChoiceAndDeletesOnRemoval()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var actions = SEntMan.System<SharedActionsSystem>();
            SEntMan.System<CFCharacterFeatureSystem>().GrantAction(hero, Destination);
            var point = actions.GetActions(hero).Single(a => SEntMan.HasComponent<CFLeadingDanceDestinationComponent>(a.Owner));
            Assert.That(point.Comp.Temporary, Is.True);
            Assert.That(SEntMan.System<CFActionPoolSystem>().ActionCount(point.Owner), Is.Zero);
            Assert.That(SEntMan.GetComponent<CFTargetingComponent>(point.Owner).Delivery, Is.EqualTo(CFDelivery.Point));
            Assert.That(actions.GetEvent(point.Owner), Is.TypeOf<CFLeadingDanceDestinationEvent>());
            actions.RemoveAction(hero, point.Owner);
            Assert.That(actions.GetActions(hero).Any(a => a.Owner == point.Owner), Is.False);
            Assert.That(SEntMan.Deleted(point.Owner) || SEntMan.IsQueuedForDeletion(point.Owner), Is.True);
        });
    }
}
