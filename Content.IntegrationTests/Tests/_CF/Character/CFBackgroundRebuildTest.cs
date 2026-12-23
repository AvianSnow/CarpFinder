using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFBackgroundRebuildTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string TestBackground = @"
- type: cfBackground
  id: CFBackgroundTestFreeFeat
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFSteadyBalance ]
";

    [Test]
    public async Task FreeFeatBypassesTrainingAndCannotConsumeAPaidSlot()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var build = new CFCharacterBuildData
            {
                Background = "CFBackgroundTestFreeFeat",
                SkillFeatLevel2 = "CFSteadyBalance",
            };
            CFSkills.DropUnqualifiedFeats(Server.ProtoMan, build, "Human");
            Assert.That(build.SkillFeatLevel2, Is.Null);
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero,
                HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(combat.TrainedSkills, Does.Not.Contain("Acrobatics"));
            Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).SteadyBalance);
        });
    }

    [Test]
    public async Task ChangingBackgroundReplacesLoreAndFreeFeat()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");

            void Check(bool acrobat)
            {
                var build = new CFCharacterBuildData
                {
                    Class = "Fighter",
                    Background = acrobat ? "cf-background-acrobat" : "cf-background-acolyte",
                };
                spawn.ApplyBuild(hero, human.WithCFBuild(build));
                var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
                var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
                var walker = SEntMan.GetComponent<CFTerrainWalkerComponent>(hero);
                Assert.That(combat.BackgroundId, Is.EqualTo(build.Background!.Value.Id));
                Assert.That(combat.LoreNames, Is.EqualTo(new[] { acrobat ? "Circus" : "Scribing" }));
                Assert.That(combat.TrainedSkills.Count(skill => skill == "Lore"), Is.EqualTo(1));
                Assert.That(combat.TrainedSkills, Does.Contain(acrobat ? "Acrobatics" : "Religion"));
                Assert.That(combat.TrainedSkills, Does.Not.Contain(acrobat ? "Religion" : "Acrobatics"));
                Assert.That(features.HasFeat(hero, "CFSteadyBalance"), Is.EqualTo(acrobat));
                Assert.That(features.HasFeat(hero, "CFStudentOfTheCanon"), Is.EqualTo(!acrobat));
                Assert.That(options.StudentOfTheCanon, Is.EqualTo(!acrobat));
                Assert.That(CFTerrainSystem.BalanceResult(walker, CFTerrainCause.Stone, CFDegree.Success),
                    Is.EqualTo(acrobat ? CFDegree.CriticalSuccess : CFDegree.Success));
                Assert.That(build.SkillFeatLevel2, Is.Null);
            }

            Check(true);
            Check(true);
            Check(false);
            Check(false);
            Check(true);
            Check(false);
        });
    }

    [Test]
    public async Task UncannyAgilityKeepsSteadyBalanceUntilBothSourcesAreGone()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var species = Server.ProtoMan.Index<CFAncestryPrototype>("Tengu").Species;
            var tengu = HumanoidCharacterProfile.DefaultWithSpecies(species);
            var build = new CFCharacterBuildData
            {
                Background = "cf-background-acrobat",
                AncestryFeat = "CFUncannyAgility",
            };
            spawn.ApplyBuild(hero, tengu.WithCFBuild(build.Clone()));
            var walker = SEntMan.GetComponent<CFTerrainWalkerComponent>(hero);
            Assert.That(walker.SteadyBalance);
            build.Background = null;
            spawn.ApplyBuild(hero, tengu.WithCFBuild(build.Clone()));
            Assert.That(walker.SteadyBalance);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).LoreNames, Is.Empty);
            build.AncestryFeat = null;
            spawn.ApplyBuild(hero, tengu.WithCFBuild(build.Clone()));
            Assert.That(walker.SteadyBalance, Is.False);
            build.AncestryFeat = "CFUncannyAgility";
            spawn.ApplyBuild(hero, tengu.WithCFBuild(build.Clone()));
            Assert.That(walker.SteadyBalance);
        });
    }
}
