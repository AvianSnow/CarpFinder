using System.Linq;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>
/// What a GM's gift may be, and what an edit clears before the character is rebuilt: a new class takes the old
/// class's picks with it, and a new ancestry the heritage that no longer fits.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGameMasterRules))]
public sealed class CFGameMasterRulesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private IPrototypeManager Prototypes => Server.ResolveDependency<IPrototypeManager>();

    private static CFCharacterBuildData Fighter()
    {
        var build = new CFCharacterBuildData
        {
            Class = "Fighter",
            Background = "cf-background-acrobat",
            Heritage = "SkilledHuman",
            ClassFeat = "CFAggressiveBlockFighter",
            ClassFeatLevel2 = "CFAggressiveBlockFighter",
            ClassTrainedSkills = new() { "Athletics" },
            Level = 3,
        };
        build.LaterPicks[6] = new Dictionary<CFLevelSlot, string> { [CFLevelSlot.ClassFeat] = "CFAggressiveBlockFighter" };
        build.OptionPicks.Add(new CFOptionPick { Source = "CFAggressiveBlockFighter", Slot = 0, Value = "x" });
        build.OptionPicks.Add(new CFOptionPick { Source = "SkilledHuman", Slot = 0, Value = "Stealth" });
        return build;
    }

    [Test]
    public void ClampsGiftsToTheirCaps()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFGameMasterRules.ClampXp(-5), Is.EqualTo(0));
            Assert.That(CFGameMasterRules.ClampXp(50), Is.EqualTo(50));
            Assert.That(CFGameMasterRules.ClampXp(999999), Is.EqualTo(10000));
            Assert.That(CFGameMasterRules.ClampCopper(0), Is.EqualTo(0));
            Assert.That(CFGameMasterRules.ClampCopper(999999), Is.EqualTo(100000));
        });
    }

    [Test]
    public async Task ChangingClassClearsTheClassPicks()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            var edited = current.Clone();
            edited.Class = "Wizard";

            var result = CFGameMasterRules.PrepareEdit(Prototypes, current, edited, "Human", "Human");

            Assert.Multiple(() =>
            {
                Assert.That(result.Class?.Id, Is.EqualTo("Wizard"));
                Assert.That(result.ClassFeat, Is.Null);
                Assert.That(result.ClassFeatLevel2, Is.Null);
                Assert.That(result.LaterPicks, Is.Empty);
                Assert.That(result.OptionPicks.Exists(p => p.Source == "CFAggressiveBlockFighter"), Is.False);
                Assert.That(result.OptionPicks.Exists(p => p.Source == "SkilledHuman"), Is.True, "Heritage picks stay.");
                Assert.That(result.Background?.Id, Is.EqualTo("cf-background-acrobat"));
                Assert.That(result.Heritage?.Id, Is.EqualTo("SkilledHuman"));
                Assert.That(edited.ClassFeat, Is.Not.Null, "The edit passed in is not changed.");
            });
        });
    }

    [Test]
    public async Task PicksMadeForTheNewClassStay()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            current.ClassChoices = new() { "FighterStrength", "FighterAthletics" };
            var edited = current.Clone();
            edited.Class = "Wizard";
            edited.ClassChoices = new() { "FighterStrength", "SchoolBattleMagic", "ThesisSpellBlending" };
            edited.ClassTrainedSkills = new() { "Arcana" };

            var result = CFGameMasterRules.PrepareEdit(Prototypes, current, edited, "Human", "Human");

            Assert.Multiple(() =>
            {
                Assert.That(result.ClassChoices.Select(c => c.Id), Is.EquivalentTo(new[] { "SchoolBattleMagic", "ThesisSpellBlending" }),
                    "The Wizard's options stay; the Fighter's go.");
                Assert.That(result.ClassTrainedSkills.Select(s => s.Id), Is.EqualTo(new[] { "Arcana" }), "Skills the GM picked anew stay.");
                Assert.That(result.ClassFeat, Is.Null, "The Fighter's feat goes.");
            });
        });
    }

    [Test]
    public async Task TheOverlayCarriesBoostsSkillsTheAncestryFeatAndSpells()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            var edited = current.Clone();
            edited.AncestryFeat = "CFCooperativeNature";
            edited.AncestryFreeBoosts = new() { CFAbility.Strength };
            edited.BackgroundBoost = CFAbility.Dexterity;
            edited.BackgroundFreeBoost = CFAbility.Wisdom;
            edited.FreeBoosts = new() { CFAbility.Strength, CFAbility.Dexterity, CFAbility.Constitution, CFAbility.Wisdom };
            edited.BackgroundTrainedSkills = new() { "Acrobatics" };
            edited.ClassTrainedSkills = new() { "Intimidation" };
            edited.Spells = new() { new CFSpellPick { Rank = 0, Index = 0, Spell = "Light" } };

            var result = CFGameMasterRules.Overlay(current, edited);

            Assert.Multiple(() =>
            {
                Assert.That(result.AncestryFeat?.Id, Is.EqualTo("CFCooperativeNature"));
                Assert.That(result.AncestryFreeBoosts, Is.EqualTo(new[] { CFAbility.Strength }));
                Assert.That(result.BackgroundBoost, Is.EqualTo(CFAbility.Dexterity));
                Assert.That(result.BackgroundFreeBoost, Is.EqualTo(CFAbility.Wisdom));
                Assert.That(result.FreeBoosts, Has.Count.EqualTo(4));
                Assert.That(result.BackgroundTrainedSkills.Select(s => s.Id), Is.EqualTo(new[] { "Acrobatics" }));
                Assert.That(result.ClassTrainedSkills.Select(s => s.Id), Is.EqualTo(new[] { "Intimidation" }));
                Assert.That(result.Spells.Select(s => s.Spell.Id), Is.EqualTo(new[] { "Light" }));
            });
        });
    }

    [Test]
    public async Task ANewAncestryDropsItsOldFeatAndBoosts()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            current.AncestryFeat = "CFCooperativeNature";
            current.AncestryFreeBoosts = new() { CFAbility.Strength, CFAbility.Dexterity };

            var result = CFGameMasterRules.PrepareEdit(Prototypes, current, current.Clone(), "Human", "Elf");

            Assert.That(result.AncestryFeat, Is.Null, "A human feat does not go with an elf.");
            Assert.That(result.AncestryFreeBoosts, Is.Empty, "The new ancestry's boosts are picked again.");

            var same = CFGameMasterRules.PrepareEdit(Prototypes, current, current.Clone(), "Human", "Human");
            Assert.That(same.AncestryFeat?.Id, Is.EqualTo("CFCooperativeNature"), "The same ancestry keeps them.");
        });
    }

    [Test]
    public async Task KeepingTheClassKeepsLaterPicks()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            var edited = current.Clone();
            edited.Background = "cf-background-acolyte";

            var result = CFGameMasterRules.PrepareEdit(Prototypes, current, edited, "Human", "Human");

            Assert.Multiple(() =>
            {
                Assert.That(result.ClassFeat?.Id, Is.EqualTo("CFAggressiveBlockFighter"));
                Assert.That(result.LaterPicks, Contains.Key(6));
                Assert.That(result.Background?.Id, Is.EqualTo("cf-background-acolyte"));
            });
        });
    }

    [Test]
    public async Task AHeritageOfAnotherAncestryIsCleared()
    {
        await Server.WaitAssertion(() =>
        {
            var current = Fighter();
            var elf = CFGameMasterRules.PrepareEdit(Prototypes, current, current.Clone(), "Human", "Elf");
            Assert.That(elf.Heritage, Is.Null);
            Assert.That(elf.OptionPicks.Exists(p => p.Source == "SkilledHuman"), Is.False, "Its picks go with it.");

            var versatile = current.Clone();
            versatile.Heritage = "Nephilim";
            var kept = CFGameMasterRules.PrepareEdit(Prototypes, versatile, versatile.Clone(), "Human", "Elf");
            Assert.That(kept.Heritage?.Id, Is.EqualTo("Nephilim"), "A versatile heritage fits any ancestry.");
        });
    }

    [Test]
    public void LevelsToRetakeIsLevelMinusOne()
    {
        Assert.That(CFGameMasterRules.LevelsToRetake(3), Is.EqualTo(2));
        Assert.That(CFGameMasterRules.LevelsToRetake(1), Is.EqualTo(0));
    }

    [Test]
    public void CoinsAddUpWithoutOverflowing()
    {
        Assert.That(CFGameMasterRules.CopperFrom(1, 2, 3, 4), Is.EqualTo(1234));
        Assert.That(CFGameMasterRules.CopperFrom(int.MaxValue, int.MaxValue, 1, 1), Is.EqualTo(CFGameMasterRules.MaxCopperGift),
            "Four big fields add up past an int; the gift is the cap, not nothing.");
        Assert.That(CFGameMasterRules.CopperFrom(-5, 0, 0, 0), Is.EqualTo(0));
    }

    [Test]
    public async Task TheEditMessageSaysWhatChangedAndCountsNoLevels()
    {
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            var none = loc.GetString("cf-gm-edited", ("levels", 0), ("class", "Wizard"));
            Assert.That(none, Does.Contain("Wizard"));
            Assert.That(none, Does.Not.Contain("0 level"), "A level 1 character has nothing to take again.");
            Assert.That(loc.GetString("cf-gm-edited", ("levels", 2), ("class", "Wizard")), Does.Contain("2 levels"));
        });
    }
}
