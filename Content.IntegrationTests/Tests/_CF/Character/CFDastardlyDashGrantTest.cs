using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFModeRequirements))]
public sealed class CFDastardlyDashGrantTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("StyleGymnast", false)]
    [TestCase("StyleGymnast", true)]
    [TestCase("StyleRascal", false)]
    public async Task DashMenuUsesOnlyTheCharactersActualActions(string style, bool takeDirtyTrick)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            const string feat = "CFDastardlyDash";
            const string action = "CFActDastardlyDash";
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var experience = SEntMan.System<CFExperienceSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var build = new CFCharacterBuildData
            {
                Class = "Swashbuckler",
                ClassChoices = { style },
                ClassTrainedSkills = { "Medicine", "Society", "Survival" },
            };
            build.ClassTrainedSkills.Add(style == "StyleRascal" ? "Athletics" : "Thievery");
            bool Offered(int level) => CFLevelUp.FeatOptions(Server.ProtoMan, build, "Human", CFLevelSlot.ClassFeat, level)
                .Any(candidate => candidate.ID == feat);
            Assert.That(Offered(2), Is.False);
            Assert.That(Offered(4), Is.True);

            EntityUid[] Owned(string id) => actions.GetActions(hero)
                .Where(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id)
                .Select(a => a.Owner).ToArray();

            spawn.ApplyBuild(hero, profile.WithCFBuild(build.Clone()));
            if (takeDirtyTrick)
                build.SkillFeatLevel2 = "CFDirtyTrick";
            build.ClassFeatLevel4 = feat;
            experience.AddXp(hero, 3 * CFExperienceComponent.XpPerLevel);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(Owned(action), Is.Empty);
            Assert.That(experience.TryLevelUp(hero, build), Is.True);
            Assert.That(features.HasFeat(hero, feat), Is.True);
            var dash = Owned(action).Single();
            Assert.That(SEntMan.HasComponent<CFFlourishComponent>(dash), Is.True);
            Assert.That(SEntMan.System<CFActionPoolSystem>().ActionCount(dash), Is.EqualTo(1));
            var modes = SEntMan.GetComponent<CFModeChoiceComponent>(dash).Modes;
            Assert.That(modes.Select(mode => mode.Value), Is.EqualTo(new byte[] { 1, 2 }));
            Assert.That(CFModeRequirements.Met(SEntMan, hero, modes[0]), Is.True);
            var knowsTrick = takeDirtyTrick || style == "StyleRascal";
            Assert.That(CFModeRequirements.Met(SEntMan, hero, modes[1]), Is.EqualTo(knowsTrick));
            var tricks = Owned("CFActDirtyTrick");
            Assert.That(tricks.Length, Is.EqualTo(knowsTrick ? 1 : 0));
            Assert.That(CFModeRequirements.DirtyTrickAction(SEntMan, hero),
                Is.EqualTo(knowsTrick ? tricks.Single() : (EntityUid?) null));

            spawn.ApplyBuild(hero, profile.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(features.HasFeat(hero, feat), Is.False);
            Assert.That(Owned(action), Is.Empty);
        });
    }
}
