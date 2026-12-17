using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>How large an airship is drawn through its climb: growing as it rises, shrinking back as it sinks.</summary>
[TestFixture]
[TestOf(typeof(CFAirshipClimbScale))]
public sealed class CFAirshipClimbScaleTest
{
    [TestCase(1, 0f, 1f)]
    [TestCase(1, 0.5f, 1.125f)]
    [TestCase(1, 1f, 1.25f)]
    [TestCase(1, 2f, 1.25f)]
    [TestCase(-1, 0f, 1.25f)]
    [TestCase(-1, 1f, 1f)]
    public void TheShipGrowsAsItRisesAndShrinksBackAsItSinks(int offset, float progress, float expected)
    {
        Assert.That(CFAirshipClimbScale.Factor(offset, progress), Is.EqualTo(expected).Within(0.0001f));
    }
    [TestCase(-1, 0f, 1f)]
    [TestCase(-1, 0.5f, 0.9f)]
    [TestCase(-1, 1f, 0.8f)]
    [TestCase(1, 1f, 1.25f)]
    public void ShrinkingInPlaceGoesBelowItsOwnSize(int offset, float progress, float expected)
    {
        Assert.That(CFAirshipClimbScale.Factor(offset, progress, shrinkInPlace: true), Is.EqualTo(expected).Within(0.0001f));
    }
}
