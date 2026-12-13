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

        var changed = CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, Start, Start + TimeSpan.FromHours(23.9));

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.False);
            Assert.That(xp, Is.EqualTo(1000));
            Assert.That(copper, Is.EqualTo(500));
            Assert.That(processed, Is.EqualTo(Start));
        });
    }

    [Test]
    public void EachFullDayTakesAHundredthMoreAndThePartDayCarriesOn()
    {
        long xp = 2250;
        long copper = 450;
        var processed = Start;
        var now = Start + TimeSpan.FromHours(49);

        var changed = CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, Start, now);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(xp, Is.EqualTo(2182), "2250, less 1% is 2227, less 2% is 2182.");
            Assert.That(copper, Is.EqualTo(436), "450, less 1% is 445, less 2% is 436.");
            Assert.That(CFPhylacteryRules.NextPercent(Start, processed), Is.EqualTo(3), "The third day takes 3%.");
            Assert.That(processed, Is.EqualTo(Start + TimeSpan.FromHours(48)), "Two whole days are paid for.");
            Assert.That(CFPhylacteryRules.UntilDecay(processed, now), Is.EqualTo(TimeSpan.FromHours(23)),
                "The hour into the third day still counts toward it.");
        });

        // Looking again at once takes nothing more.
        Assert.That(CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, Start, now), Is.False);
    }

    [Test]
    public void SoulDecayGrowsWhetherItIsLookedAtEachDayOrAllAtOnce()
    {
        // Looked at every day.
        long daily = 10000;
        long none = 0;
        var processed = Start;
        for (var day = 1; day <= 5; day++)
        {
            CFPhylacteryRules.ApplyLazyDecay(ref daily, ref none, ref processed, Start, Start + TimeSpan.FromDays(day));
        }

        // Left for five days and looked at once.
        long once = 10000;
        var onceProcessed = Start;
        CFPhylacteryRules.ApplyLazyDecay(ref once, ref none, ref onceProcessed, Start, Start + TimeSpan.FromDays(5));

        Assert.Multiple(() =>
        {
            Assert.That(daily, Is.EqualTo(8581), "1%, 2%, 3%, 4% and 5% in turn.");
            Assert.That(once, Is.EqualTo(daily));
            Assert.That(CFPhylacteryRules.NextPercent(Start, processed), Is.EqualTo(6));
        });

        // Restoring the timer puts it back to 1%.
        var restored = Start + TimeSpan.FromDays(5);
        Assert.That(CFPhylacteryRules.NextPercent(restored, restored), Is.EqualTo(1));

        // Left long enough, it takes everything, and no more than everything.
        long all = 10000;
        var allProcessed = Start;
        CFPhylacteryRules.ApplyLazyDecay(ref all, ref none, ref allProcessed, Start, Start + TimeSpan.FromDays(400));
        Assert.That(all, Is.EqualTo(0));
        Assert.That(CFPhylacteryRules.NextPercent(Start, allProcessed), Is.EqualTo(100));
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
