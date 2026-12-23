using System.Linq;
using Content.Client.CF.Character;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFAttributeMath))]
public sealed class CFBackgroundBoostTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [TestCase("cf-background-acrobat", CFAbility.Strength, CFAbility.Dexterity)]
    [TestCase("cf-background-acolyte", CFAbility.Intelligence, CFAbility.Wisdom)]
    public async Task BothRestrictedChoicesAndADifferentFreeBoostReachTheBody(
        string id, CFAbility first, CFAbility second)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var background = prototypes.Index<CFBackgroundPrototype>(id);
            Assert.That(CFAttributeMath.BackgroundBoostChoices(background), Is.EquivalentTo(new[] { first, second }));
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            foreach (var restricted in new[] { first, second })
            {
                var build = new CFCharacterBuildData
                {
                    Background = id,
                    BackgroundBoost = restricted,
                    BackgroundFreeBoost = CFAbility.Charisma,
                };
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build);
                profile.EnsureValid(ServerSession!, IoCManager.Instance!);
                var sheet = CFAttributeMath.Snapshot(prototypes, profile);
                Assert.That(sheet.Modifiers[restricted], Is.EqualTo(1));
                Assert.That(sheet.Modifiers[CFAbility.Charisma], Is.EqualTo(1));
                Assert.That(sheet.Modifiers.Values.Sum(), Is.EqualTo(2));
                spawn.ApplyBuild(hero, profile);
                Assert.That(SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers, Is.EqualTo(sheet.Modifiers));
            }
        });
    }

    [Test]
    public async Task IllegalRestrictedBoostAndRepeatedOrUnknownFreeBoostAreIgnoredBeforeAndAfterValidation()
    {
        await Server.WaitAssertion(() =>
        {
            void Check(CFAbility restricted, CFAbility free, CFAbility? expectedRestricted, CFAbility? expectedFree)
            {
                var build = new CFCharacterBuildData
                {
                    Background = "cf-background-acolyte",
                    BackgroundBoost = restricted,
                    BackgroundFreeBoost = free,
                };
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build);
                var expected = CFAttributeMath.EmptyModifiers();
                if (expectedRestricted is { } chosen)
                    expected[chosen]++;
                if (expectedFree is { } extra)
                    expected[extra]++;
                Assert.That(CFAttributeMath.Snapshot(Server.ProtoMan, profile).Modifiers, Is.EqualTo(expected));
                profile.EnsureValid(ServerSession!, IoCManager.Instance!);
                Assert.That(profile.CFBuild.BackgroundBoost, Is.EqualTo(expectedRestricted));
                Assert.That(profile.CFBuild.BackgroundFreeBoost, Is.EqualTo(expectedFree));
                Assert.That(CFAttributeMath.Snapshot(Server.ProtoMan, profile).Modifiers, Is.EqualTo(expected));
            }

            Check(CFAbility.Charisma, CFAbility.Strength, null, CFAbility.Strength);
            Check(CFAbility.Wisdom, CFAbility.Wisdom, CFAbility.Wisdom, null);
            Check(CFAbility.Intelligence, CFAbility.Wisdom, CFAbility.Intelligence, CFAbility.Wisdom);
            Check((CFAbility) 999, (CFAbility) 999, null, null);
        });
    }

    [Test]
    public async Task JournalTracksBackgroundCardTrainingLoreAndFeat()
    {
        await Client.WaitAssertion(() =>
        {
            var sheet = new CFCharacterSheetTab();
            var hero = CEntMan.Spawn(null);
            var combat = CEntMan.AddComponent<CFCombatantComponent>(hero);
            var benefits = sheet.FindControl<Label>("BackgroundBenefits");
            void Check(string id, string skill, string lore, string feat, string first, string second)
            {
                combat.BackgroundId = id;
                sheet.Update(hero);
                var background = Client.ProtoMan.Index<CFBackgroundPrototype>(id);
                var boosts = CFBackgroundText.Boosts(background);
                Assert.That(boosts, Does.Contain(first).And.Contain(second).And.Contain("free boost"));
                Assert.That(benefits.Visible);
                Assert.That(benefits.Text, Does.Contain(skill).And.Contain(lore).And.Contain(feat));
                Assert.That(benefits.ToolTip, Does.Contain(boosts));
            }

            Check("cf-background-acrobat", "Acrobatics", "Circus Lore", "Steady Balance", "Strength", "Dexterity");
            Check("cf-background-acolyte", "Religion", "Scribing Lore", "Student of the Canon", "Intelligence", "Wisdom");
            Assert.That(benefits.Text, Does.Not.Contain("Circus").And.Not.Contain("Diplomacy"));
            combat.BackgroundId = null;
            sheet.Update(hero);
            Assert.That(benefits.Visible, Is.False);
            CEntMan.DeleteEntity(hero);
        });
    }
}
