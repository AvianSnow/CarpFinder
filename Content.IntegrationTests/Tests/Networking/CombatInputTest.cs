using Content.IntegrationTests.Fixtures;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests.Networking;

public sealed class CombatInputTest : GameTest
{
    [Test]
    public async Task ReliableByDefaultWithClientOverride()
    {
        await Client.WaitAssertion(() =>
        {
            var config = Client.ResolveDependency<IConfigurationManager>();
            Assert.That(config.GetCVar(CVars.NetInputRedundant), Is.False);
            try
            {
                config.SetCVar(CVars.NetInputRedundant, true);
                Assert.That(config.GetCVar(CVars.NetInputRedundant), Is.True);
            }
            finally
            {
                config.SetCVar(CVars.NetInputRedundant, false);
            }
        });
    }
}
