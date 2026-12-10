using System;
using Content.Shared.CF.Phylactery;

namespace Content.IntegrationTests.Tests.CF.Phylactery;

/// <summary>The Phylactery's numbers: the deposit fee, and decay worked out only when a vault is looked at.</summary>
[TestFixture]
[TestOf(typeof(CFPhylacteryRules))]
public sealed class CFPhylacteryRulesTest
{
    private static readonly DateTime Start = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public void TheFeeIsATenthRoundedAgainstThePlayer()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFPhylacteryRules.AfterFee(1000), Is.EqualTo(900));
            Assert.That(CFPhylacteryRules.Fee(1000), Is.EqualTo(100));
            Assert.That(CFPhylacteryRules.AfterFee(505), Is.EqualTo(454), "454.5 is rounded down.");
            Assert.That(CFPhylacteryRules.Fee(505), Is.EqualTo(51));
            Assert.That(CFPhylacteryRules.AfterFee(0), Is.EqualTo(0));
            Assert.That(CFPhylacteryRules.AfterFee(-5), Is.EqualTo(0));
        });
    }

    [Test]
    public void NothingDecaysBeforeAFullDay()
    {
        long xp = 1000;
        long copper = 500;
        var processed = Start;

        var changed = CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, Start + TimeSpan.FromHours(23.9));

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.False);
            Assert.That(xp, Is.EqualTo(1000));
            Assert.That(copper, Is.EqualTo(500));
            Assert.That(processed, Is.EqualTo(Start));
        });
    }

    [Test]
    public void EachFullDayTakesAHundredthAndThePartDayCarriesOn()
    {
        long xp = 2250;
        long copper = 450;
        var processed = Start;
        var now = Start + TimeSpan.FromHours(49);

        var changed = CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, now);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(xp, Is.EqualTo(2204), "2250, then 2227, then 2204.");
            Assert.That(copper, Is.EqualTo(440), "450, then 445, then 440.");
            Assert.That(processed, Is.EqualTo(Start + TimeSpan.FromHours(48)), "Two whole days are paid for.");
            Assert.That(CFPhylacteryRules.UntilDecay(processed, now), Is.EqualTo(TimeSpan.FromHours(23)),
                "The hour into the third day still counts toward it.");
        });

        // Looking again at once takes nothing more.
        Assert.That(CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, now), Is.False);
    }

    [Test]
    public void TotalXpCountsTheLevelsTaken()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFPhylacteryRules.TotalXp(1, 0, 1000), Is.EqualTo(0));
            Assert.That(CFPhylacteryRules.TotalXp(1, 250, 1000), Is.EqualTo(250));
            Assert.That(CFPhylacteryRules.TotalXp(3, 500, 1000), Is.EqualTo(2500));
        });
    }
}
