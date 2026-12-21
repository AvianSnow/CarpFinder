using Content.Client.CF.Network;

namespace Content.IntegrationTests.Tests.CF.Network;

[TestFixture]
[TestOf(typeof(CFLocalConnection))]
public sealed class CFLocalConnectionTest
{
    [TestCase("localhost", "127.0.0.1")]
    [TestCase("LOCALHOST:23421", "127.0.0.1:23421")]
    [TestCase("udp://localhost:1212/", "udp://127.0.0.1:1212/")]
    [TestCase("localhost.example:1212", "localhost.example:1212")]
    [TestCase("[::1]:23421", "[::1]:23421")]
    [TestCase("example.org", "example.org")]
    public void DirectAndLaunchConnectionsUseTheSameHost(string input, string expected)
    {
        Assert.That(CFLocalConnection.Address(input), Is.EqualTo(expected));
        var args = CFLocalConnection.LaunchArguments(["--connect", "--connect-address", input, "--username", "localhost"]);
        Assert.That(args, Is.EqualTo(new[] { "--connect", "--connect-address", expected, "--username", "localhost" }));
    }

    [Test]
    public void OnlyAnAutomaticConnectionNeedsADefaultAddress()
    {
        Assert.That(CFLocalConnection.LaunchArguments([]), Is.Empty);
        Assert.That(CFLocalConnection.LaunchArguments(["--connect"]),
            Is.EqualTo(new[] { "--connect", "--connect-address", "127.0.0.1" }));
    }
}
