using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFAncestryOptionRebuildTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task ReplacingHumanFeatWithdrawsOnlyItsOwnBenefit()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            void Pick(string id) => spawn.ApplyBuild(hero, human.WithCFBuild(new CFCharacterBuildData { AncestryFeat = id }));

            Pick("CFCooperativeNature");
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.CooperativeNature);
            Pick("CFHaughtyObstinacy");
            Assert.That(options.CooperativeNature, Is.False);
            Assert.That(options.HaughtyObstinacy);
            Pick("CFCooperativeNature");
            Assert.That(options.CooperativeNature);
            Assert.That(options.HaughtyObstinacy, Is.False);

            SEntMan.System<CFCharacterFeatureSystem>().SetOption(hero, CFCombatOption.CooperativeNature, "other");
            Pick("CFHaughtyObstinacy");
            Assert.That(options.CooperativeNature, "An independent source still grants the option.");

            var build = new CFCharacterBuildData { AncestryFeat = "CFUnconventionalWeaponry" };
            build.OptionPicks.Add(new CFOptionPick { Source = "CFUnconventionalWeaponry", Value = "pick:CFClanDagger" });
            spawn.ApplyBuild(hero, human.WithCFBuild(build.Clone()));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(combat.UnconventionalWeapon?.Id, Is.EqualTo("CFClanDagger"));
            build.OptionPicks[0].Value = "pick:CFDogslicer";
            spawn.ApplyBuild(hero, human.WithCFBuild(build.Clone()));
            Assert.That(combat.UnconventionalWeapon?.Id, Is.EqualTo("CFDogslicer"));
            Pick("CFCooperativeNature");
            Assert.That(combat.UnconventionalWeapon, Is.Null);
        });
    }
}
