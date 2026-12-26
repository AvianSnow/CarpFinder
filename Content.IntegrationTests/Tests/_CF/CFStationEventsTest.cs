using Content.IntegrationTests.Fixtures;
using Content.Server.StationEvents;
using Content.Shared.CCVar;

namespace Content.IntegrationTests.Tests.CF;

/// <summary>Stock's random station events never start by themselves. They are kept only as reference for our own.</summary>
[TestFixture]
public sealed class CFStationEventsTest : GameTest
{
    [Test]
    public async Task StockEventsAreOff()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(CCVars.EventsEnabled.DefaultValue, Is.False);
            Assert.That(SEntMan.System<EventManagerSystem>().EventsEnabled, Is.False);
        });
    }
}
