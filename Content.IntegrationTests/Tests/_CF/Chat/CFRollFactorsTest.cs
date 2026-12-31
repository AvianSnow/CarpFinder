using System.Collections.Generic;
using Content.Shared.CF.Checks;
using Content.Shared.CF.RollLog;

namespace Content.IntegrationTests.Tests.CF.Chat;

/// <summary>Which bonuses and penalties are said to have changed a roll. No game needed.</summary>
[TestFixture]
[TestOf(typeof(CFRollFactors))]
public sealed class CFRollFactorsTest
{
    private static readonly CFRollFactor Bless = new("Bless", 1);
    private static readonly CFRollFactor Flanking = new("Flanking", -2, OnDc: true);
    private static readonly CFRollFactor Frightened = new("Frightened", -1);
    private static readonly CFRollFactor Cover = new("Cover", 2, OnDc: true);

    private static CFRollSwing Judge(int d20, int modifier, int dc, bool helping, bool attack, params CFRollFactor[] factors)
    {
        return CFRollFactors.Judge(d20, modifier, dc, new List<CFRollFactor>(factors), helping, attack);
    }

    [Test]
    public void OnlyTheOneItNeededIsNamed()
    {
        // 15 against 14: a miss without Flanking, still a hit without Bless.
        var swing = Judge(10, 5, 14, true, true, Bless, Flanking);
        Assert.That(swing, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(swing.Needed, Is.EqualTo(new[] { Flanking }));
            Assert.That(swing.Helped, Is.Empty);
            Assert.That(swing.From, Is.EqualTo(CFDegree.Failure));
        });
    }

    [Test]
    public void BothAreNamedWhenEitherWouldHaveBeenMissed()
    {
        var swing = Judge(10, 5, 15, true, true, Bless, Flanking);
        Assert.That(swing.Needed, Is.EqualTo(new[] { Bless, Flanking }));
    }

    [Test]
    public void TwoSmallOnesCountTogether()
    {
        var aid = new CFRollFactor("Aid", 1);
        var swing = Judge(10, 5, 14, true, true, Bless, aid);
        Assert.Multiple(() =>
        {
            Assert.That(swing.Needed, Is.Empty);
            Assert.That(swing.Helped, Is.EqualTo(new[] { Bless, aid }));
            Assert.That(swing.From, Is.EqualTo(CFDegree.Failure));
        });
    }

    [Test]
    public void NothingIsSaidWhenNothingChanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Judge(10, 8, 12, true, true, Bless, Flanking), Is.Null, "A hit by plenty.");
            Assert.That(Judge(10, 5, 14, false, true, Bless, Flanking), Is.Null, "Nothing pulled the other way.");
            Assert.That(Judge(10, 5, 15, true, true), Is.Null);
        });
    }

    [Test]
    public void WhatHurtIsJudgedByItself()
    {
        var frightened = Judge(10, 4, 15, false, true, Bless, Frightened);
        var cover = Judge(10, 5, 17, false, true, Cover);
        Assert.Multiple(() =>
        {
            Assert.That(frightened.Needed, Is.EqualTo(new[] { Frightened }));
            Assert.That(frightened.From, Is.EqualTo(CFDegree.Success));
            Assert.That(cover.Needed, Is.EqualTo(new[] { Cover }));
        });
    }

    [Test]
    public void ACriticalMissIsOnlyAMissButACriticalFailureIsNot()
    {
        // 6 against 15 is a miss by 9, and 5 a critical failure.
        Assert.That(Judge(5, 0, 15, false, true, Frightened), Is.Null);
        var save = Judge(5, 0, 15, false, false, Frightened);
        Assert.That(save.From, Is.EqualTo(CFDegree.Failure));
    }

    [Test]
    public void TheDieAloneCanDecide()
    {
        // A natural 20 raises a result one step, with or without the bonus: 21 against 40 fails either way.
        Assert.That(Judge(20, 1, 40, true, true, Bless), Is.Null);
    }
}
