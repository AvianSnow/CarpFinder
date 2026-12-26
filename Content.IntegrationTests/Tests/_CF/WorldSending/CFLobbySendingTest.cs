using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.Planet;
using Content.Server.CF.WorldSending;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.GameTicking;
using Content.Shared.Weather;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization;

namespace Content.IntegrationTests.Tests.CF.WorldSending;

/// <summary>
/// A player in the lobby of a round on the Sky Castle is sent no map and no grid. They come as the player joins the
/// game, and go again with the round.
/// </summary>
[TestFixture]
[TestOf(typeof(CFWorldSendingSystem))]
public sealed class CFLobbySendingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true, Dirty = true };

    private bool ClientHas(EntityUid uid) => CEntMan.TryGetEntity(SEntMan.GetNetEntity(uid), out var there) && CEntMan.EntityExists(there);

    private List<EntityUid> World() => SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner)
        .Concat(SEntMan.AllEntities<MapComponent>().Select(m => m.Owner))
        .Concat(SEntMan.AllEntities<CFZMapNetworkComponent>().Select(n => n.Owner))
        .Distinct().ToList();

    private string[] Known(IEnumerable<EntityUid> uids) => uids.Where(ClientHas).Select(u => SEntMan.ToPrettyString(u).ToString()).ToArray();

    [Test]
    public async Task TheLobbyIsSentNoGrids()
    {
        // Integration tests turn range off, and every client is then sent everything.
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CVars.NetPVS, true);
            Server.CfgMan.SetCVar(CCVars.GameMap, "CFSkyCastle");
            Server.CfgMan.SetCVar(CFCVars.PlanetBelow, true);
        });

        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() => ticker.StartRound(true));
        for (var i = 0; i < 40; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() => Assert.That(Known(World()), Is.Empty, $"{i} ticks into the round, the lobby knows nothing of it."));
        }

        // What stock sends to everyone, and which would bring its map along.
        await Server.WaitAssertion(() =>
        {
            var world = World();
            Assert.That(world, Has.Count.GreaterThan(10), "The round has maps and grids to send.");
            var size = CFStateSize.Serialize(SEntMan, Server.ResolveDependency<IRobustSerializer>(), world);
            TestContext.Out.WriteLine($"{world.Count} maps, grids and networks: {size.Length / 1024}KB, {CFStateSize.Compress(size) / 1024f:0.0}KB compressed");

            var map = SEntMan.AllEntities<CFZMapNetworkComponent>().First().Comp.ZLevels[0];
            var id = SEntMan.GetComponent<MapComponent>(map).MapId;
            Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(id, "WeatherRain", out _));
            SEntMan.System<Content.Server.Explosion.EntitySystems.ExplosionSystem>()
                .QueueExplosion(new MapCoordinates(0, 0, id), "Default", 5, 1, 1, null);
        });
        for (var i = 0; i < 20; i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() => Assert.That(Known(World()), Is.Empty, "Neither rain nor an explosion brings the castle to the lobby."));
        }

        await Server.WaitPost(() => ticker.JoinAsObserver(Server.PlayerMan.Sessions.Single()));
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.GetComponent<TransformComponent>(Server.PlayerMan.Sessions.Single().AttachedEntity!.Value);
            Assert.That(ClientHas(body.MapUid!.Value), "What the player stands on comes at once.");
        });

        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(World().Where(u => !ClientHas(u)).Select(u => SEntMan.ToPrettyString(u).ToString()), Is.Empty, "In the game they are sent all of it.");
            var rain = SEntMan.AllEntities<WeatherStatusEffectComponent>().Select(w => w.Owner).ToList();
            Assert.That(rain, Is.Not.Empty);
            Assert.That(rain.Where(r => !ClientHas(r)), Is.Empty, "And the rain with it.");
        });
        await Client.WaitAssertion(() =>
        {
            foreach (var network in CEntMan.AllEntities<CFZMapNetworkComponent>())
            {
                Assert.That(network.Comp.ZLevels.Values, Has.All.Matches<EntityUid>(CEntMan.EntityExists), "The client knows every level.");
            }
        });

        // The next round's lobby starts with nothing again.
        await Server.WaitPost(() => ticker.RestartRound());
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() => ticker.StartRound(true));
        await Pair.RunTicksSync(40);
        await Server.WaitAssertion(() =>
        {
            Assert.That(World(), Has.Count.GreaterThan(10));
            Assert.That(Known(World()), Is.Empty, "Nor is the next round sent to the lobby.");
            ticker.RestartRound();
        });
    }
}
