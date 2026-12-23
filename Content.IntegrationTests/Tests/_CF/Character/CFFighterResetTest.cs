using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFFighterResetTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task ReplacingAndRestoringWarriorAndroidKeepsSeparateWeaponTraining()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var species = Server.ProtoMan.Index<CFAncestryPrototype>("Android").Species;
            var android = HumanoidCharacterProfile.DefaultWithSpecies(species);
            var build = new CFCharacterBuildData { Heritage = "WarriorAndroid" };
            spawn.ApplyBuild(hero, android.WithCFBuild(build.Clone()));
            var ranks = SEntMan.GetComponent<CFCombatantComponent>(hero).ProficiencyRanks;
            Assert.That(ranks["MartialWeapons"], Is.EqualTo(CFProficiencyRank.Trained));
            SEntMan.System<CFCharacterFeatureSystem>().RaiseProficiency(hero, "SimpleWeapons", CFProficiencyRank.Expert);
            spawn.ApplyBuild(hero, android.WithCFBuild(new CFCharacterBuildData()));
            Assert.That(ranks.ContainsKey("MartialWeapons"), Is.False);
            Assert.That(ranks["SimpleWeapons"], Is.EqualTo(CFProficiencyRank.Expert));
            spawn.ApplyBuild(hero, android.WithCFBuild(build));
            Assert.That(ranks["MartialWeapons"], Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(ranks["SimpleWeapons"], Is.EqualTo(CFProficiencyRank.Expert));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task SwitchingClassRetiresOnlyFighterGrants(bool independent, bool externalFirst)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var prototypes = Server.ProtoMan;
            var fighter = prototypes.Index<CFClassPrototype>("Fighter");
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var fighterProfile = human.WithCFBuild(new CFCharacterBuildData
            {
                Class = fighter.ID,
                ClassChoices = { "FighterStrength", "FighterAthletics" },
            });

            void GrantIndependentBenefits()
            {
                features.SetOption(hero, CFCombatOption.ShieldBlock, "external");
                // This rank matters even if it is granted while Battle Hardened already gives Master.
                features.Apply(hero, new CFGrant[]
                {
                    new CFGrantProficiency { Proficiencies = { "Fortitude" }, Rank = CFProficiencyRank.Expert },
                }, "external");
            }

            void CheckReactions(bool strike, bool block)
            {
                var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
                Assert.That(options.ReactiveStrike, Is.EqualTo(strike));
                Assert.That(options.ShieldBlock, Is.EqualTo(block));
                var entries = SEntMan.GetComponentOrNull<CFReactionOrderComponent>(hero)?.Entries;
                Assert.That(entries?.Count(entry => entry.Key == CFReactionSystem.ReactiveStrikeKey) ?? 0,
                    Is.EqualTo(strike ? 1 : 0));
                Assert.That(entries?.Count(entry => entry.Key == CFReactionSystem.ShieldBlockKey) ?? 0,
                    Is.EqualTo(block ? 1 : 0));
            }

            CFProficiencyRank Fortitude() =>
                CFDefense.SaveRank(prototypes, SEntMan.GetComponent<CFCombatantComponent>(hero), "Fortitude");

            if (independent && externalFirst)
                GrantIndependentBenefits();
            spawn.ApplyBuild(hero, fighterProfile);
            CheckReactions(true, true);
            features.ApplyClassFeatures(hero, fighter, 9);
            if (independent && !externalFirst)
                GrantIndependentBenefits();
            Assert.That(Fortitude(), Is.EqualTo(CFProficiencyRank.Master));

            spawn.ApplyBuild(hero, human.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            CheckReactions(false, independent);
            Assert.That(Fortitude(), Is.EqualTo(independent ? CFProficiencyRank.Expert : CFProficiencyRank.Trained));

            spawn.ApplyBuild(hero, fighterProfile);
            spawn.ApplyBuild(hero, fighterProfile);
            CheckReactions(true, true);
            Assert.That(Fortitude(), Is.EqualTo(CFProficiencyRank.Expert));
            features.ApplyClassFeatures(hero, fighter, 9);
            Assert.That(Fortitude(), Is.EqualTo(CFProficiencyRank.Master));
            CheckReactions(true, true);
        });
    }
}
