using System.Collections.Generic;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.GOAP;

// Plain math with no game running, so prototypes are built by hand here.
#pragma warning disable RA0039

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>Response curves and the considerations they feed into a target's score. Plain math.</summary>
[TestFixture]
[TestOf(typeof(CFGOAPCurve))]
public sealed class CFGOAPCurveTest
{
    private static CFGOAPCurve Curve(CFGOAPCurveKind kind, float slope = 1f, float exponent = 2f, float xShift = 0f, float yShift = 0f)
    {
        return new CFGOAPCurve { Kind = kind, Slope = slope, Exponent = exponent, XShift = xShift, YShift = yShift };
    }

    [Test]
    public void LinearIsTheInput()
    {
        var curve = Curve(CFGOAPCurveKind.Linear);
        Assert.That(curve.Evaluate(0.3f), Is.EqualTo(0.3f).Within(0.001f));
        Assert.That(Curve(CFGOAPCurveKind.Linear, slope: -1f, yShift: 1f).Evaluate(0.3f), Is.EqualTo(0.7f).Within(0.001f),
            "A falling line is how near counts more than far.");
    }

    [Test]
    public void QuadraticBends()
    {
        Assert.That(Curve(CFGOAPCurveKind.Quadratic).Evaluate(0.5f), Is.EqualTo(0.25f).Within(0.001f));
    }

    /// <summary>Flat at first, steep at the end: a little missing counts for little.</summary>
    [Test]
    public void ExponentialIsFlatThenSteep()
    {
        var curve = Curve(CFGOAPCurveKind.Exponential, exponent: 3f);
        Assert.That(curve.Evaluate(0.2f), Is.LessThan(0.1f));
        Assert.That(curve.Evaluate(0.9f), Is.GreaterThan(0.6f));
        Assert.That(curve.Evaluate(1f), Is.EqualTo(1f).Within(0.001f));
        Assert.That(curve.Evaluate(0f), Is.EqualTo(0f).Within(0.001f));
    }

    /// <summary>The cleric's curve: an ally at 10% Hit Points counts about 0.95, one at 80% about 0.1.</summary>
    [Test]
    public void TheClericsMissingHpCurve()
    {
        var curve = Curve(CFGOAPCurveKind.Logistic, exponent: 1.5f);
        Assert.That(curve.Evaluate(0.9f), Is.EqualTo(0.95f).Within(0.02f), "At 10% Hit Points.");
        Assert.That(curve.Evaluate(0.2f), Is.LessThan(0.15f), "At 80% Hit Points.");
    }

    [Test]
    public void LogisticIsHalfInTheMiddle()
    {
        var curve = Curve(CFGOAPCurveKind.Logistic);
        Assert.That(curve.Evaluate(0.5f), Is.EqualTo(0.5f).Within(0.001f));
        Assert.That(curve.Evaluate(0.9f), Is.GreaterThan(0.9f));
        Assert.That(curve.Evaluate(0.1f), Is.LessThan(0.1f));
    }

    [Test]
    public void StepSwitches()
    {
        var curve = Curve(CFGOAPCurveKind.Step, xShift: 0.5f);
        Assert.That(curve.Evaluate(0.49f), Is.EqualTo(0f));
        Assert.That(curve.Evaluate(0.5f), Is.EqualTo(1f));
    }

    [Test]
    public void EverythingIsClamped()
    {
        var curve = Curve(CFGOAPCurveKind.Linear, slope: 3f);
        Assert.That(curve.Evaluate(0.9f), Is.EqualTo(1f));
        Assert.That(curve.Evaluate(-5f), Is.EqualTo(0f));
        Assert.That(Curve(CFGOAPCurveKind.Linear).Evaluate(7f), Is.EqualTo(1f), "The input is clamped too.");
    }

    private static CFGOAPTargetView Plain(IReadOnlyDictionary<CFGOAPInput, float> inputs = null)
    {
        return new CFGOAPTargetView(3f, 1f, 0.6f, false, false, false, false, false, inputs);
    }

    [Test]
    public void AConsiderationAddsToTheScore()
    {
        var tactics = new CFGOAPTacticsPrototype();
        tactics.Considerations.Add(new CFGOAPConsideration
        {
            Input = CFGOAPInput.MissingHp,
            Curve = Curve(CFGOAPCurveKind.Linear),
            Weight = 0.5f,
        });

        var plain = CFGOAPTargetScore.Score(tactics, Plain());
        var wounded = CFGOAPTargetScore.Score(tactics, Plain(new Dictionary<CFGOAPInput, float> { [CFGOAPInput.MissingHp] = 0.8f }));
        Assert.That(wounded - plain, Is.EqualTo(0.4f).Within(0.001f));
    }

    [Test]
    public void NoConsiderationsScoresAsBefore()
    {
        var tactics = new CFGOAPTacticsPrototype();
        var inputs = new Dictionary<CFGOAPInput, float> { [CFGOAPInput.MissingHp] = 0.8f };
        Assert.That(CFGOAPTargetScore.Score(tactics, Plain(inputs)), Is.EqualTo(CFGOAPTargetScore.Score(tactics, Plain())));
    }
}
