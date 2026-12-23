using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterSpawnSystem))]
public sealed class CFSpriteRebuildTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task BuilderDisplaysSpriteLevelAndPrerequisite()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ProtoMan;
            string Describe(string id) => Content.Client.CF.Character.CFOptionText.AncestryFeatDescription(
                prototypes, prototypes.Index<CFFeatPrototype>(id));
            var first = Describe("CFSpritesSpark");
            var later = Describe("CFElementalSpark");
            Assert.That(first, Does.Contain("Sprite").And.Contain("Level 1"));
            Assert.That(later, Does.Contain("Level 5").And.Contain("Sprite's Spark"));
        });
    }

    [Test]
    public async Task RebuildingTheSameSpriteReplacesHeritageAndFeatGrants()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var lights = SEntMan.System<SharedPointLightSystem>();
            var sprite = HumanoidCharacterProfile.DefaultWithSpecies("CF-Sprite");
            var build = new CFCharacterBuildData { Heritage = "LuminousSprite", AncestryFeat = "CFSpritesSpark" };
            void Apply() => spawn.ApplyBuild(hero, sprite.WithCFBuild(build.Clone()));
            int Count(string id) => SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .Count(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == id);

            Apply();
            Apply();
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            var senses = SEntMan.GetComponent<CFSensesComponent>(hero);
            var sizes = SEntMan.System<CFSizeSystem>();
            Assert.That(sizes.Size(hero), Is.EqualTo(CFSize.Tiny));
            Assert.That(movement.BaseWalkSpeed, Is.EqualTo(2f));
            Assert.That(senses.LowLightVision);
            Assert.That(lights.TryGetLight(hero, out var glow) && glow.Enabled);
            Assert.That(Count("CFActToggleGlow"), Is.EqualTo(1));
            Assert.That(Count("CFActChangeGlow"), Is.EqualTo(1));
            Assert.That(Count("CFActSpritesSpark"), Is.EqualTo(1));

            build.Heritage = "Pixie";
            Apply();
            Assert.That(sizes.Size(hero), Is.EqualTo(CFSize.Small));
            Assert.That(lights.TryGetLight(hero, out glow) && glow.Enabled, Is.False);
            Assert.That(Count("CFActToggleGlow"), Is.Zero);
            Assert.That(Count("CFActChangeGlow"), Is.Zero);
            Assert.That(senses.Darkvision, Is.False);
            Assert.That(senses.LowLightVision);

            build.Heritage = "Nyktera";
            Apply();
            Assert.That(sizes.Size(hero), Is.EqualTo(CFSize.Tiny));
            Assert.That(senses.Darkvision);
            var seek = SEntMan.GetComponent<CFSeekSenseComponent>(hero);
            Assert.That(seek.Hearing);
            Assert.That(seek.SeekBonus, Is.EqualTo(2));
            Assert.That(seek.RangeFeet, Is.EqualTo(30));
            Assert.That(Count("CFActSpritesSpark"), Is.EqualTo(1));

            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            xp.OptionPicks.Add(new CFOptionPick { Source = "CFElementalSpark", Value = "pick:Fire" });
            var upgrade = Server.ProtoMan.Index<CFFeatPrototype>("CFElementalSpark");
            features.ApplyFeat(hero, upgrade);
            features.ApplyFeat(hero, upgrade);
            Assert.That(Count("CFActElementalSparkFire"), Is.EqualTo(1));
            Assert.That(Count("CFActElementalSparkWater"), Is.Zero);

            build.Heritage = "LuminousSprite";
            build.AncestryFeat = null;
            Apply();
            Assert.That(senses.Darkvision, Is.False);
            Assert.That(senses.LowLightVision);
            Assert.That(SEntMan.HasComponent<CFSeekSenseComponent>(hero), Is.False);
            Assert.That(lights.TryGetLight(hero, out glow) && glow.Enabled);
            Assert.That(Count("CFActChangeGlow"), Is.EqualTo(1));
            Assert.That(Count("CFActSpritesSpark"), Is.Zero);
            Assert.That(Count("CFActElementalSparkFire"), Is.Zero);
            Assert.That(features.HasFeat(hero, "CFSpritesSpark"), Is.False);
            Assert.That(features.HasFeat(hero, "CFElementalSpark"), Is.False);

            build.AncestryFeat = "CFCharmedSleep";
            Apply();
            Assert.That(features.HasDream(hero, CFSpriteDream.CharmedSleep));
            build.AncestryFeat = "CFSpritesSpark";
            Apply();
            Assert.That(features.HasDream(hero, CFSpriteDream.CharmedSleep), Is.False);
            Assert.That(Count("CFActSpritesSpark"), Is.EqualTo(1));
            build.AncestryFeat = "CFCharmedSleep";
            Apply();
            Assert.That(features.HasDream(hero, CFSpriteDream.CharmedSleep));
            Assert.That(Count("CFActSpritesSpark"), Is.Zero);

            var stale = new CFCharacterBuildData { Heritage = "Pixie", AncestryFeat = "CFSpritesSpark" };
            spawn.ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(stale));
            Assert.That(sizes.Size(hero), Is.EqualTo(CFSize.Medium));
            Assert.That(Count("CFActSpritesSpark"), Is.Zero);
            Assert.That(movement.BaseWalkSpeed, Is.EqualTo(2.5f));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).SpeedFeet, Is.EqualTo(25));
            Assert.That(senses.LowLightVision, Is.False);
            Assert.That(Count("CFActChangeGlow"), Is.Zero);
            Assert.That(features.HasDream(hero, CFSpriteDream.CharmedSleep), Is.False);
        });
    }

    [Test]
    public async Task ElementalSparkRequiresEarlierSparkAndSpriteAncestry()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var build = new CFCharacterBuildData { Heritage = "Pixie" };
            bool Offered(string ancestry, int level) =>
                CFLevelUp.FeatOptions(prototypes, build, ancestry, CFLevelSlot.AncestryFeat, level)
                    .Any(feat => feat.ID == "CFElementalSpark");
            Assert.That(Offered("Sprite", 5), Is.False);
            build.AncestryFeat = "CFSpritesSpark";
            Assert.That(Offered("Sprite", 1), Is.False);
            Assert.That(Offered("Human", 5), Is.False);
            Assert.That(Offered("Sprite", 5));
            build.AncestryFeatLevel5 = "CFElementalSpark";
            build.AncestryFeat = null;
            CFSkills.DropUnqualifiedFeats(prototypes, build, "Sprite");
            Assert.That(build.AncestryFeatLevel5, Is.Null);
        });
    }
}
