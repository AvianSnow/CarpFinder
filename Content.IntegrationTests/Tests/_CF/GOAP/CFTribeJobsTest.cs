using System.Collections.Generic;
using System.Numerics;
using Content.Server.CF.GOAP.Society;
using Content.Server.CF.GOAP.Society.Steps;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// The rules of a tribe's jobs: what each job does, which job a new member gets, and who gives one up. Plain code, so
/// these need no game running.
/// </summary>
[TestFixture]
[TestOf(typeof(CFTribeJobs))]
public sealed class CFTribeJobsTest
{
    [Test]
    public void EmptyJobsAreFilledInOrder()
    {
        var held = new Dictionary<CFTribeJob, int>();
        foreach (var expected in new[] { CFTribeJob.Farmer, CFTribeJob.Cook, CFTribeJob.Gatherer, CFTribeJob.Builder, CFTribeJob.Guard })
        {
            Assert.That(CFTribeJobs.Pick(held, false), Is.EqualTo(expected));
            held[expected] = 1;
        }
    }

    [Test]
    public void AFullTribeTakesAGuardOrWhoBringsFood()
    {
        var held = new Dictionary<CFTribeJob, int>
        {
            [CFTribeJob.Farmer] = 1,
            [CFTribeJob.Cook] = 1,
            [CFTribeJob.Gatherer] = 1,
            [CFTribeJob.Builder] = 1,
            [CFTribeJob.Guard] = 1,
        };

        Assert.That(CFTribeJobs.Pick(held, false), Is.EqualTo(CFTribeJob.Guard));
        Assert.That(CFTribeJobs.Pick(held, true), Is.EqualTo(CFTribeJob.Farmer), "A tie goes to the farmer.");

        held[CFTribeJob.Farmer] = 2;
        Assert.That(CFTribeJobs.Pick(held, true), Is.EqualTo(CFTribeJob.Gatherer));
    }

    [Test]
    public void AGuardIsSparedBeforeABuilder()
    {
        var held = new Dictionary<CFTribeJob, int> { [CFTribeJob.Builder] = 1, [CFTribeJob.Guard] = 1 };
        Assert.That(CFTribeJobs.Spare(held), Is.EqualTo(CFTribeJob.Guard));

        held[CFTribeJob.Guard] = 0;
        Assert.That(CFTribeJobs.Spare(held), Is.EqualTo(CFTribeJob.Builder));

        held[CFTribeJob.Builder] = 0;
        Assert.That(CFTribeJobs.Spare(held), Is.Null);
    }

    [Test]
    public void OnlyTheFarmerTendsCropsAndOnlyTheCookStoresWhatItWorked()
    {
        Assert.That(CFTribeJobs.Goals(CFTribeJob.Farmer), Does.Contain("TendCrops"));
        Assert.That(CFTribeJobs.Goals(CFTribeJob.Cook), Does.Not.Contain("TendCrops"));
        Assert.That(CFTribeJobs.Actions(CFTribeJob.Cook), Does.Contain("StoreFood").And.Not.Contain("DeliverFood"));
        Assert.That(CFTribeJobs.Actions(CFTribeJob.Gatherer), Does.Contain("DeliverFood").And.Not.Contain("StoreFood"));
        Assert.That(CFTribeJobs.AllGoals, Is.SupersetOf(CFTribeJobs.CommonGoals));
        Assert.That(CFTribeJobs.AllActions, Is.SupersetOf(CFTribeJobs.CommonActions));
        Assert.That(CFTribeJobs.Goals(CFTribeJob.None), Is.Empty);
        Assert.That(CFTribeJobs.Actions(CFTribeJob.Guard), Is.EquivalentTo(new[] { "Patrol" }));
    }

    [Test]
    public void PatrolPointsRingTheNest()
    {
        var nest = new Vector2(10, 10);
        var first = CFGOAPPatrolStepSystem.Point(nest, 4f, 0);
        Assert.That(first.X, Is.EqualTo(14f).Within(0.001f));
        Assert.That(first.Y, Is.EqualTo(10f).Within(0.001f));
        Assert.That(Vector2.Distance(CFGOAPPatrolStepSystem.Point(nest, 4f, 3), nest), Is.EqualTo(4f).Within(0.001f));

        var wrapped = CFGOAPPatrolStepSystem.Point(Vector2.Zero, 4f, CFGOAPPatrolStepSystem.Points);
        var start = CFGOAPPatrolStepSystem.Point(Vector2.Zero, 4f, 0);
        Assert.That(Vector2.Distance(wrapped, start), Is.LessThan(0.001f), "The ninth point is the first again.");
    }
}
