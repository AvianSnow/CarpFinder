using System.Collections.Generic;
using System.Linq;
using Content.Server.CF.GOAP.Tactics;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// The turn planner: the best sequence of parts for one full pool, with Multiple Attack Penalty taken in order.
/// No game: the planner is plain arithmetic.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPTurnPlanner))]
public sealed class CFGOAPTurnPlannerTest
{
    private static CFGOAPTurnOption Strike(float first, float second, float third)
    {
        return new CFGOAPTurnOption(CFGOAPTurnPart.Strike, first, second, third, Attack: true);
    }

    private static CFGOAPTurnOption Flat(CFGOAPTurnPart part, float value, bool once = true, bool needsStrikeAfter = false, bool last = false)
    {
        return new CFGOAPTurnOption(part, value, value, value, Once: once, NeedsStrikeAfter: needsStrikeAfter, Last: last);
    }

    private static List<CFGOAPTurnPart> Plan(int actions, int stage, params CFGOAPTurnOption[] options)
    {
        var parts = new List<CFGOAPTurnOption>();
        CFGOAPTurnPlanner.TryPlan(actions, stage, options, parts, out _);
        return parts.ConvertAll(p => p.Part);
    }

    [Test]
    public void ThreeGoodStrikesFillThePool()
    {
        Assert.That(Plan(3, 0, Strike(1f, 0.6f, 0.3f)),
            Is.EqualTo(new[] { CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike }));
    }

    [Test]
    public void AStrikeBelowItsWorthIsLeftOut()
    {
        Assert.That(Plan(3, 0, Strike(1f, 0.5f, 0f)),
            Is.EqualTo(new[] { CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike }),
            "A third Strike at -10 that is worth nothing is not made: the pool waits for the next turn.");
    }

    [Test]
    public void AFeintOnlyCountsWithAStrikeAfterIt()
    {
        var strike = Strike(1f, 0.6f, 0.3f);
        var feint = Flat(CFGOAPTurnPart.Feint, 0.4f, needsStrikeAfter: true);
        Assert.That(Plan(3, 0, strike, feint),
            Is.EqualTo(new[] { CFGOAPTurnPart.Feint, CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike }),
            "A Feint costs no MAP, and the two Strikes after it are worth more than a third at -10.");
        Assert.That(Plan(1, 0, strike, feint), Is.EqualTo(new[] { CFGOAPTurnPart.Strike }),
            "With one action, a Feint has no Strike to help.");
    }

    [Test]
    public void TheShieldGoesUpLast()
    {
        var parts = Plan(3, 0, Strike(1f, 0.6f, 0.3f), Flat(CFGOAPTurnPart.RaiseShield, 0.35f, last: true));
        Assert.That(parts, Is.EqualTo(new[] { CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike, CFGOAPTurnPart.RaiseShield }));
    }

    [Test]
    public void OnceMeansOnce()
    {
        var parts = Plan(3, 0, Strike(0.5f, 0.2f, 0.1f), Flat(CFGOAPTurnPart.Demoralize, 0.7f));
        Assert.That(parts.FindAll(p => p == CFGOAPTurnPart.Demoralize), Has.Count.EqualTo(1));
        Assert.That(parts, Has.Count.EqualTo(3));
    }

    [Test]
    public void MapStartsWhereThePoolIs()
    {
        Assert.That(Plan(2, 1, Strike(1f, 0.5f, 0f)), Is.EqualTo(new[] { CFGOAPTurnPart.Strike }),
            "From the second stage the first Strike is at -5 and the next at -10, which is worth nothing.");
        Assert.That(Plan(2, 2, Strike(1f, 0.5f, 0.2f)), Is.EqualTo(new[] { CFGOAPTurnPart.Strike, CFGOAPTurnPart.Strike }),
            "The stage stops at -10.");
    }

    [Test]
    public void ASpellCostsWhatItTakes()
    {
        var heal = new CFGOAPTurnOption(CFGOAPTurnPart.Cast, 2.5f, 2.5f, 2.5f, Once: true, Cost: 2);
        Assert.That(Plan(3, 0, Strike(1f, 0.6f, 0.3f), heal), Is.EquivalentTo(new[] { CFGOAPTurnPart.Cast, CFGOAPTurnPart.Strike }),
            "A two-action spell and one Strike fill three actions.");
        Assert.That(Plan(1, 0, heal), Is.Empty, "It does not fit in one action.");
    }

    [Test]
    public void OneSpellFromASlotATurn()
    {
        var healA = new CFGOAPTurnOption(CFGOAPTurnPart.Cast, 2f, 2f, 2f, Once: true, Cost: 1, Slot: true);
        var healB = new CFGOAPTurnOption(CFGOAPTurnPart.Cast, 1.9f, 1.9f, 1.9f, Once: true, Cost: 2, Slot: true);
        Assert.That(Plan(3, 0, Strike(0.5f, 0.3f, 0.1f), healA, healB).Count(p => p == CFGOAPTurnPart.Cast), Is.EqualTo(1),
            "A turn never counts on two slots: the second might not be there.");
    }

    [Test]
    public void NothingWorthDoingIsNoPlan()
    {
        var parts = new List<CFGOAPTurnOption>();
        var options = new[] { Strike(0f, 0f, 0f), Flat(CFGOAPTurnPart.Feint, 0.5f, needsStrikeAfter: true) };
        Assert.That(CFGOAPTurnPlanner.TryPlan(3, 0, options, parts, out var score), Is.False);
        Assert.That(parts, Is.Empty);
        Assert.That(score, Is.EqualTo(0f));
    }

    private static CFGOAPTurnOption Shot()
    {
        return new CFGOAPTurnOption(CFGOAPTurnPart.Shoot, 1f, 0.6f, 0.3f, Attack: true);
    }

    [Test]
    public void AFreePartCostsNoAction()
    {
        var stride = new CFGOAPTurnOption(CFGOAPTurnPart.Stride, 0.3f, 0.3f, 0.3f, Once: true, Cost: 0, NeedsShotAfter: true);
        Assert.That(Plan(3, 0, Shot(), stride),
            Is.EqualTo(new[] { CFGOAPTurnPart.Stride, CFGOAPTurnPart.Shoot, CFGOAPTurnPart.Shoot, CFGOAPTurnPart.Shoot }),
            "A walk to cover takes no action, so three shots still follow it.");
    }

    [Test]
    public void StrideToCoverRequiresARangedSpellThatCanReachFromThere()
    {
        var stride = new CFGOAPTurnOption(CFGOAPTurnPart.Stride, 0.3f, 0.3f, 0.3f, Once: true, Cost: 0, NeedsShotAfter: true);
        var spell = new CFGOAPTurnOption(CFGOAPTurnPart.Cast, 2f, 2f, 2f, Once: true, Cost: 2);
        Assert.That(Plan(2, 0, spell, stride), Is.EqualTo(new[] { CFGOAPTurnPart.Cast }));
        Assert.That(Plan(2, 0, spell with { CastFromCover = true }, stride),
            Is.EqualTo(new[] { CFGOAPTurnPart.Stride, CFGOAPTurnPart.Cast }));
    }

    [Test]
    public void ACoveredStrideNeedsAShotAfter()
    {
        var stride = new CFGOAPTurnOption(CFGOAPTurnPart.Stride, 0.3f, 0.3f, 0.3f, Once: true, Cost: 0, NeedsShotAfter: true);
        Assert.That(Plan(3, 0, Strike(1f, 0.6f, 0.3f), stride), Has.None.EqualTo(CFGOAPTurnPart.Stride),
            "Cover is for shooting from: with no shot it is not worth the walk.");
    }

    [Test]
    public void AStepOnlyOpensATurn()
    {
        var step = new CFGOAPTurnOption(CFGOAPTurnPart.Step, 0.6f, 0.6f, 0.6f, Once: true, First: true);
        var plan = Plan(3, 0, Shot(), step);
        Assert.That(plan.First(), Is.EqualTo(CFGOAPTurnPart.Step), "It steps out of reach before it shoots, never after. " + string.Join(", ", plan));
        Assert.That(plan.Count(p => p == CFGOAPTurnPart.Step), Is.EqualTo(1));
    }

    [Test]
    public void NoStrikeFollowsAStep()
    {
        var step = new CFGOAPTurnOption(CFGOAPTurnPart.Step, 1f, 1f, 1f, Once: true, First: true, NeedsShotAfter: true);
        var shot = new CFGOAPTurnOption(CFGOAPTurnPart.Shoot, 0.3f, 0.2f, 0.1f, Attack: true);
        var plan = Plan(3, 0, Strike(0.9f, 0.6f, 0.3f), shot, step);
        var stepAt = plan.IndexOf(CFGOAPTurnPart.Step);
        Assert.That(stepAt < 0 || !plan.Skip(stepAt).Contains(CFGOAPTurnPart.Strike),
            "A Step leaves reach, so no Strike can follow it. " + string.Join(", ", plan));
    }
}
