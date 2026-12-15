using Content.Shared.CF.Character;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The XP tables: creatures and quests by relative level, and the share each character gets in a party larger than
/// the Player Core's four.
/// </summary>
[TestFixture]
[TestOf(typeof(CFExperienceAwards))]
public sealed class CFExperienceAwardsTest
{
    [Test]
    public void CreaturesFollowTheRelativeLevelTable()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFExperienceAwards.CreatureXp(-5), Is.EqualTo(0), "Trivial: more than 4 below.");
            Assert.That(CFExperienceAwards.CreatureXp(-4), Is.EqualTo(10));
            Assert.That(CFExperienceAwards.CreatureXp(-3), Is.EqualTo(15));
            Assert.That(CFExperienceAwards.CreatureXp(-2), Is.EqualTo(20));
            Assert.That(CFExperienceAwards.CreatureXp(-1), Is.EqualTo(30));
            Assert.That(CFExperienceAwards.CreatureXp(0), Is.EqualTo(40));
            Assert.That(CFExperienceAwards.CreatureXp(1), Is.EqualTo(60));
            Assert.That(CFExperienceAwards.CreatureXp(2), Is.EqualTo(80));
            Assert.That(CFExperienceAwards.CreatureXp(3), Is.EqualTo(120));
            Assert.That(CFExperienceAwards.CreatureXp(4), Is.EqualTo(160));
            Assert.That(CFExperienceAwards.CreatureXp(7), Is.EqualTo(160), "Clamped at +4.");

            Assert.That(CFExperienceAwards.TryAdversary(5, out _), Is.False,
                "Encounter building still reads anything past +4 as no fit.");
        });
    }

    [Test]
    public void QuestsScaleTheirTierByLevel()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Minor, 0), Is.EqualTo(100));
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Moderate, 0), Is.EqualTo(300));
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Major, 0), Is.EqualTo(800));
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Moderate, 2), Is.EqualTo(600), "Twice as hard as even.");
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Moderate, -2), Is.EqualTo(150), "Half of even.");
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Moderate, -9), Is.EqualTo(75), "Clamped at -4: a quarter.");
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Major, 9), Is.EqualTo(3200), "Clamped at +4: four times.");
            Assert.That(CFExperienceAwards.QuestXp(CFQuestTier.Minor, -3), Is.EqualTo(38), "37.5, rounded away from zero.");
        });
    }

    [Test]
    public void FourIsTheBaselineAndLargerPartiesShareLess()
    {
        Assert.Multiple(() =>
        {
            for (var size = 1; size <= 4; size++)
            {
                Assert.That(CFExperienceAwards.PartySizeMultiplier(size, CFPartyScaling.Pf2e), Is.EqualTo(1),
                    $"A party of {size} is not paid more than four.");
            }

            Assert.That(CFExperienceAwards.PartySizeMultiplier(5, CFPartyScaling.Pf2e), Is.EqualTo(0.8).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(6, CFPartyScaling.Pf2e), Is.EqualTo(4 / 6.0).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(8, CFPartyScaling.Pf2e), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(60, CFPartyScaling.Pf2e), Is.EqualTo(0.1).Within(1e-9),
                "Never below the floor.");

            Assert.That(CFExperienceAwards.PartySizeMultiplier(5, CFPartyScaling.Flat), Is.EqualTo(0.8).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(6, CFPartyScaling.Flat), Is.EqualTo(0.6).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(6, CFPartyScaling.Flat, flatPercent: 10),
                Is.EqualTo(0.8).Within(1e-9));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(20, CFPartyScaling.Flat), Is.EqualTo(0.1).Within(1e-9));

            Assert.That(CFExperienceAwards.PartySizeMultiplier(9, CFPartyScaling.None), Is.EqualTo(1));
            Assert.That(CFExperienceAwards.PartySizeMultiplier(6, CFPartyScaling.Pf2e, baseline: 6), Is.EqualTo(1));

            Assert.That(CFExperienceAwards.Scale(40, 4 / 6.0), Is.EqualTo(27));
            Assert.That(CFExperienceAwards.Scale(10, 0.01), Is.EqualTo(1), "Something stays worth something.");
            Assert.That(CFExperienceAwards.Scale(0, 1), Is.EqualTo(0));

            Assert.That(CFExperienceAwards.ParseScaling("FLAT"), Is.EqualTo(CFPartyScaling.Flat));
            Assert.That(CFExperienceAwards.ParseScaling("nonsense"), Is.EqualTo(CFPartyScaling.Pf2e));
        });
    }
}
