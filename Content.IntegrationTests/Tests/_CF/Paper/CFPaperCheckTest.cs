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

    [Test]
    public void ABlankSignatureOrDateIsFilledOneAtATime()
    {
        const string text = "Name: [form] Age: [form] Signed: [signature]";
        Assert.That(CFPaperChecks.FillNth(text, CFPaperChecks.FormTag, 1, "42"), Is.EqualTo("Name: [form] Age: 42 Signed: [signature]"));
        Assert.That(CFPaperChecks.FillNth(text, CFPaperChecks.FormTag, 2, "x"), Is.Null);
        Assert.That(CFPaperChecks.HasUnsigned(text));
        Assert.That(CFPaperChecks.HasUnsigned(CFPaperChecks.FillNth(text, CFPaperChecks.SignatureTag, 0, "Asha")!), Is.False);
    }

    [Test]
    public void WhatAReaderWritesCannotBeMarkup()
    {
        Assert.That(CFPaperChecks.CleanForm("[color=red]x[/color]"), Is.EqualTo(@"\[color=red]x\[/color]"), "Brackets are escaped, so they show as written.");
        Assert.That(CFPaperChecks.CleanForm("a\nb"), Is.EqualTo("a b"));
        Assert.That(CFPaperChecks.CleanForm("   "), Is.Null);
        Assert.That(CFPaperChecks.CleanForm(new string('x', 500))!.Length, Is.EqualTo(CFPaperChecks.MaxFormLength));
    }
}
