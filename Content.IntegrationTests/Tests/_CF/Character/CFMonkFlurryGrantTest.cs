using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFMonkFlurryGrantTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Feat = "CFFlurryofManeuvers";
    private const string Opening = "CFActFlurryManeuvers";
    private const string Followup = "CFActFlurryFollowup";
    private const string ManeuverOnly = "CFActFlurryFollowupManeuverOnly";

    private static CFCharacterBuildData Monk() => new()
    {
        Class = "Monk",
        ClassTrainedSkills = { "Athletics", "Acrobatics", "Medicine", "Stealth" },
    };

    [Test]
    public async Task BuilderRequiresExpertAthleticsAtTheLevelOfThePick()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var build = Monk();
            bool Offered(int level) => CFLevelUp.FeatOptions(prototypes, build, "Human", CFLevelSlot.ClassFeat, level)
                .Any(feat => feat.ID == Feat);

            Assert.That(Offered(4), Is.False);
            build.SkillIncreaseLevel5 = "Athletics";
            build.ClassFeatLevel4 = Feat;
            CFSkills.DropUnqualifiedFeats(prototypes, build, "Human");
            Assert.That(build.ClassFeatLevel4, Is.Null, "A later increase cannot qualify an earlier pick.");
            build.SkillIncreaseLevel5 = null;
            build.SkillIncreaseLevel3 = "Athletics";
            Assert.That(Offered(3), Is.False);
            Assert.That(Offered(4), Is.True);
            build.ClassFeatLevel4 = Feat;
            Assert.That(Offered(6), Is.False);
            build.Class = "Wizard";
            CFSkills.DropUnqualifiedFeats(prototypes, build, "Human");
            Assert.That(build.ClassFeatLevel4, Is.Null);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyAnExpertGainsTheActionAndRebuildingRetiresMonkFeatures(bool expert)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var experience = SEntMan.System<CFExperienceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            int Count(string id) => actions.GetActions(hero).Count(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == id);

            spawn.ApplyBuild(hero, profile.WithCFBuild(Monk()));
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var sent = Monk();
            sent.ClassFeatLevel2 = "CFStunningBlows";
            sent.SkillIncreaseLevel3 = expert ? "Athletics" : "Acrobatics";
            sent.ClassFeatLevel4 = Feat;
            experience.AddXp(hero, 3 * CFExperienceComponent.XpPerLevel);
            Assert.That(experience.TryLevelUp(hero, sent), Is.True);
            Assert.That(experience.TryLevelUp(hero, sent), Is.True);
            Assert.That(options.StunningBlows, Is.True);
            Assert.That(Count(Opening), Is.Zero);
            Assert.That(CFDefense.PermanentSkillRank(Server.ProtoMan, combat, "Athletics"),
                Is.EqualTo(expert ? CFProficiencyRank.Expert : CFProficiencyRank.Trained));

            Assert.That(experience.TryLevelUp(hero, sent), Is.True);
            Assert.That(combat.Level, Is.EqualTo(4));
            Assert.That(xp.Build!.ClassFeatLevel4?.Id, Is.EqualTo(expert ? Feat : null));
            Assert.That(features.HasFeat(hero, Feat), Is.EqualTo(expert));
            Assert.That(Count(Opening), Is.EqualTo(expert ? 1 : 0));
            Assert.That(Count("CFActFlurry"), Is.EqualTo(1));
            Assert.That(Count(Followup) + Count(ManeuverOnly), Is.Zero);

            spawn.ApplyBuild(hero, profile.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(Count(Opening) + Count("CFActFlurry"), Is.Zero);
            Assert.That(options.Flurry || options.PowerfulFist || options.StunningBlows, Is.False);
            Assert.That(features.HasFeat(hero, Feat), Is.False);
            Assert.That(features.HasFeat(hero, "CFStunningBlows"), Is.False);

            spawn.ApplyBuild(hero, profile.WithCFBuild(Monk()));
            Assert.That(options.Flurry && options.PowerfulFist, Is.True);
            Assert.That(options.StunningBlows, Is.False);
            Assert.That(Count("CFActFlurry"), Is.EqualTo(1));
            Assert.That(Count(Opening), Is.Zero);
        });
    }

    [Test]
    public async Task OnlyTheOpeningCostsAnActionAndTheSecondMenuCanExcludeStrike()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var pool = SEntMan.System<CFActionPoolSystem>();
            foreach (var id in new[] { Opening, Followup, ManeuverOnly })
            {
                var action = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
                var followup = id != Opening;
                Assert.That(SEntMan.GetComponent<ActionComponent>(action).Temporary, Is.EqualTo(followup));
                Assert.That(SEntMan.HasComponent<CFFlourishComponent>(action), Is.EqualTo(!followup));
                Assert.That(SEntMan.GetComponent<CFFlurryManeuversComponent>(action).Followup, Is.EqualTo(followup));
                Assert.That(pool.ActionCount(action), Is.EqualTo(followup ? 0 : 1));
                var choices = SEntMan.GetComponent<CFModeChoiceComponent>(action).Modes;
                Assert.That(choices.Select(mode => mode.Value), Is.EqualTo(id == ManeuverOnly
                    ? new byte[] { 2, 3, 4, 5 }
                    : new byte[] { 1, 2, 3, 4, 5 }));
            }
        });
    }
}
