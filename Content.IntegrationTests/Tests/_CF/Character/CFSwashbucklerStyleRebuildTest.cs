using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFSwashbucklerStyleRebuildTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task RebuildingWhilePanacheIsActiveKeepsOnlyCurrentSources()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            void Build(string style) => spawn.ApplyBuild(hero, profile.WithCFBuild(new CFCharacterBuildData
            {
                Class = "Swashbuckler",
                ClassChoices = { style },
                Background = "cf-background-entertainer",
            }));
            int Count(string id) => actions.GetActions(hero).Count(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == id);
            int Bonus(string skill) => bonuses.Total(hero, CFBonusStat.SkillChecks, skill: skill);

            Build("StyleBattledancer");
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.Battledancer, Is.True);
            Assert.That(Count("CFActFascinatingPerformance"), Is.EqualTo(1));
            SEntMan.System<CFConditionSystem>().GainPanache(hero);
            features.ApplyClassFeatures(hero, Server.ProtoMan.Index<CFClassPrototype>("Swashbuckler"), 3);
            Assert.That(Bonus("Performance"), Is.EqualTo(1));
            Assert.That(bonuses.Total(hero, CFBonusStat.Speed), Is.EqualTo(10));

            Build("StyleWit");
            Assert.That(options.Battledancer, Is.False);
            Assert.That(options.WitPanache, Is.True);
            Assert.That(Bonus("Performance"), Is.Zero);
            Assert.That(Bonus("Diplomacy"), Is.EqualTo(1));
            Assert.That(bonuses.Total(hero, CFBonusStat.Speed), Is.EqualTo(5));
            Assert.That(Count("CFActBonMot"), Is.EqualTo(1));
            Assert.That(Count("CFActFascinatingPerformance"), Is.EqualTo(1), "Entertainer still grants it.");

            Build("StyleFencer");
            Assert.That(Count("CFActBonMot"), Is.Zero);
            Assert.That(options.WitPanache, Is.False);
            Assert.That(options.PanacheDiversion, Is.True);
            Assert.That(Bonus("Deception"), Is.EqualTo(1));
            Build("StyleBraggart");
            Assert.That(options.PanacheDiversion, Is.False);
            Assert.That(Bonus("Deception"), Is.Zero);
            Assert.That(Bonus("Intimidation"), Is.EqualTo(1));

            spawn.ApplyBuild(hero, profile.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(options.PanacheStyle || options.Panache, Is.False);
            Assert.That(Bonus("Intimidation"), Is.Zero);
            Assert.That(bonuses.Total(hero, CFBonusStat.Speed), Is.Zero);
            Assert.That(Count("CFActFascinatingPerformance"), Is.Zero);
            Assert.That(SEntMan.GetComponent<CFWhileBonusesComponent>(hero).Bonuses
                .Any(b => b.While == CFBonusWhile.Panache), Is.False);
        });
    }

    [Test]
    public async Task ChangingStyleRetiresTheOldTrickAndPanacheBenefits()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            void Build(string style) => spawn.ApplyBuild(hero, profile.WithCFBuild(new CFCharacterBuildData
            {
                Class = "Swashbuckler",
                ClassChoices = { style },
            }));

            void Check(bool rascal)
            {
                var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
                var bonuses = SEntMan.GetComponent<CFWhileBonusesComponent>(hero).Bonuses;
                Assert.That(actions.GetActions(hero).Count(action =>
                    SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "CFActDirtyTrick"),
                    Is.EqualTo(rascal ? 1 : 0), "Dirty Trick should only come from the current style.");
                Assert.That(features.HasFeat(hero, "CFDirtyTrick"), Is.EqualTo(rascal));
                Assert.That(options.RascalPanache, Is.EqualTo(rascal));
                Assert.That(options.PanacheManeuvers, Is.EqualTo(!rascal));
                Assert.That(bonuses.Where(b => b.While == CFBonusWhile.Panache && b.Skill != null)
                    .Select(b => b.Skill), Is.EquivalentTo(new[] { "Acrobatics", rascal ? "Thievery" : "Athletics" }));
            }

            Build("StyleRascal");
            Check(true);
            Build("StyleGymnast");
            Check(false);
            Build("StyleRascal");
            Check(true);
        });
    }
}
