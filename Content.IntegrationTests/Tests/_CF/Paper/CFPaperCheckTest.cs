using Content.Shared.CF.Paper;

namespace Content.IntegrationTests.Tests.CF.Paper;

/// <summary>A box on paper cycles empty, ticked, crossed, and only the one clicked changes.</summary>
[TestFixture]
[TestOf(typeof(CFPaperChecks))]
public sealed class CFPaperCheckTest
{
    [Test]
    public void ABoxCyclesEmptyTickedCrossed()
    {
        Assert.That(CFPaperChecks.Cycle("a [check] b", 0), Is.EqualTo("a [check=done] b"));
        Assert.That(CFPaperChecks.Cycle("a [check=done] b", 0), Is.EqualTo("a [check=cross] b"));
        Assert.That(CFPaperChecks.Cycle("a [check=cross] b", 0), Is.EqualTo("a [check] b"));
    }

    [Test]
    public void OnlyTheBoxClickedChanges()
    {
        const string text = "[check] one\n[tick] quest\n[check=done] two\n[check] three";
        Assert.That(CFPaperChecks.Cycle(text, 2), Is.EqualTo("[check] one\n[tick] quest\n[check=done] two\n[check=done] three"),
            "A quest paper's ticks are not boxes a player can click, so they are not counted.");
        Assert.That(CFPaperChecks.Cycle(text, 3), Is.Null, "There is no fourth box.");
        Assert.That(CFPaperChecks.Cycle(text, -1), Is.Null);
    }
}
