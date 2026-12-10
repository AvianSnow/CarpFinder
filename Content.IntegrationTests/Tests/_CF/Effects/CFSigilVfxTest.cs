using System;
using System.Collections.Generic;
using Content.Client.CF.Effects;
using Content.Shared.CF.Effects;

namespace Content.IntegrationTests.Tests.CF.Effects;

/// <summary>A sigil draws itself in, holds, and comes apart at the end of its time, or sooner when it is ended.</summary>
[TestFixture]
[TestOf(typeof(CFSigilVfxVisualsSystem))]
public sealed class CFSigilVfxTest
{
    private static CFSigilVfxComponent Sigil(double ends)
    {
        return new CFSigilVfxComponent
        {
            Appear = new List<string> { "a1", "a2" },
            Hold = new List<string> { "h1", "h2" },
            Vanish = new List<string> { "v1", "v2" },
            FrameTime = 0.5f,
            HoldFrameTime = 1f,
            StartedAt = TimeSpan.FromSeconds(10),
            EndsAt = TimeSpan.FromSeconds(ends),
        };
    }

    private static string At(CFSigilVfxComponent sigil, double seconds)
    {
        return CFSigilVfxVisualsSystem.State(sigil, TimeSpan.FromSeconds(seconds), out _);
    }

    [Test]
    public void ItDrawsInHoldsAndComesApart()
    {
        var sigil = Sigil(20);
        Assert.Multiple(() =>
        {
            Assert.That(At(sigil, 9.9), Is.Null, "Not begun.");
            Assert.That(At(sigil, 10.1), Is.EqualTo("a1"));
            Assert.That(At(sigil, 10.6), Is.EqualTo("a2"));
            Assert.That(At(sigil, 11.1), Is.EqualTo("h1"));
            Assert.That(At(sigil, 12.1), Is.EqualTo("h2"));
            Assert.That(At(sigil, 13.1), Is.EqualTo("h1"), "Round again.");
            Assert.That(At(sigil, 19.1), Is.EqualTo("v1"));
            Assert.That(At(sigil, 19.6), Is.EqualTo("v2"));
            Assert.That(At(sigil, 20.1), Is.Null, "Gone.");
        });
    }

    [Test]
    public void EndedEarlyItComesApartAtOnce()
    {
        // Ended half a second in: it never finishes drawing itself.
        var sigil = Sigil(11.5);
        Assert.Multiple(() =>
        {
            Assert.That(At(sigil, 10.1), Is.EqualTo("a1"));
            Assert.That(At(sigil, 10.6), Is.EqualTo("v1"));
            Assert.That(At(sigil, 11.1), Is.EqualTo("v2"));
        });
    }
}
