using System;
using Content.IntegrationTests.Fixtures;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>The Villain job is closed to a player with less than 24 hours on the server.</summary>
[TestFixture]
public sealed class CFVillainPlaytimeTest : GameTest
{
    private static readonly ProtoId<JobPrototype> Villain = "CFVillain";
    private static readonly ProtoId<JobPrototype> Adventurer = "CFAdventurer";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task TheVillainNeedsADayOfPlay()
    {
        var session = Pair.Player!;
        var playTime = Server.ResolveDependency<PlayTimeTrackingManager>();
        var system = Server.System<PlayTimeTrackingSystem>();

        await Server.WaitAssertion(() =>
        {
            // Tests run with role timers off.
            Server.CfgMan.SetCVar(CCVars.GameRoleTimers, true);
            try
            {
                Assert.That(system.IsAllowed(session, Villain), Is.False, "A new player could join as the Villain");
                Assert.That(system.IsAllowed(session, Adventurer), Is.True, "A new player could not be an Adventurer");
                Assert.That(system.GetDisallowedJobs(session), Does.Contain(Villain));

                playTime.AddTimeToOverallPlaytime(session, TimeSpan.FromHours(23));
                Assert.That(system.IsAllowed(session, Villain), Is.False, "23 hours were enough");

                playTime.AddTimeToOverallPlaytime(session, TimeSpan.FromHours(1));
                Assert.That(system.IsAllowed(session, Villain), Is.True, "24 hours were not enough");
            }
            finally
            {
                Server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            }
        });
    }
}
