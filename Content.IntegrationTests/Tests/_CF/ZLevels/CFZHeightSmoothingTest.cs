using Content.Client.CF.ZLevels.Core;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// How the client draws a height the server sends 30 times a second: it eases toward each new value instead of
/// stepping to it, and jumps when the gap is too large to be motion.
/// </summary>
[TestFixture]
[TestOf(typeof(CFZHeightSmoothing))]
public sealed class CFZHeightSmoothingTest
{
    private const float Frame = 1f / 60f;

    [Test]
    public void OneFrameMovesPartOfTheWay()
    {
        var visual = CFZHeightSmoothing.Step(0f, 1f, Frame);
        Assert.That(visual, Is.GreaterThan(0f).And.LessThan(1f));
    }

    [Test]
    public void HalfASecondArrives()
    {
        var visual = 0f;
        for (var i = 0; i < 30; i++)
        {
            visual = CFZHeightSmoothing.Step(visual, 1f, Frame);
        }

        Assert.That(visual, Is.EqualTo(1f).Within(0.01f));
    }

    /// <summary>Easing never quite arrives on its own; the last sliver is closed, so a landed body reads as landed.</summary>
    [Test]
    public void TheLastSliverIsClosed()
    {
        Assert.That(CFZHeightSmoothing.Step(0.0005f, 0f, Frame), Is.EqualTo(0f));
    }

    [Test]
    public void AGapOfMoreThanTwoLevelsIsNotEased()
    {
        Assert.That(CFZHeightSmoothing.Step(0f, 3f, Frame), Is.EqualTo(3f));
    }
}
