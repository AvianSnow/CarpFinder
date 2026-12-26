using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.WorldSending;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.WorldSending;

/// <summary>
/// An adventure's world goes only to the players on it. Everyone else, and anyone who joins, is sent none of it.
/// </summary>
[TestFixture]
[TestOf(typeof(CFWorldSendingSystem))]
public sealed class CFWorldSendingTest : GameTest
{
    private static readonly ProtoId<CFAdventurePrototype> Adventure = "Wolfwood";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private bool ClientHas(EntityUid uid) => CEntMan.TryGetEntity(SEntMan.GetNetEntity(uid), out var there) && CEntMan.EntityExists(there);

    [Test]
    public async Task AWorldIsSentOnlyToThoseOnIt()
    {
        // Integration tests turn range off, and every client is then sent everything.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, true));
        var body = EntityUid.Invalid;
        var home = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            home = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            body = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(home, 0, 0));
            Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), body);
        });
        await Pair.RunTicksSync(10);

        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
        {
            var adventure = SProtoMan.Index(Adventure);
            job = SEntMan.System<CFPlanetBelowSystem>().BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, 7);
        });

        var seen = new HashSet<EntityUid>();
        List<EntityUid> World() => SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner)
            .Concat(SEntMan.AllEntities<MapComponent>().Select(m => m.Owner))
            .Concat(SEntMan.AllEntities<CFZMapNetworkComponent>().Select(n => n.Owner))
            .Where(u => u != home).Distinct().ToList();

        async Task Watch()
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() => seen.UnionWith(World().Where(ClientHas)));
        }

        for (var i = 0; i < 4000 && !job.IsCompleted; i++)
        {
            await Watch();
        }

        var world = (await job)!.Value.Map;
        var below = SEntMan.GetComponent<CFPlanetBelowComponent>(world);
        for (var i = 0; i < 4000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = SEntMan.System<CFPlanetBelowSystem>().Busy(below));
            if (!busy)
                break;
            await Watch();
        }

        var all = World();
        Assert.That(all, Has.Count.GreaterThan(10), "The world has maps and grids to send.");
        Assert.That(seen.Select(u => SEntMan.ToPrettyString(u).ToString()), Is.Empty, "Someone elsewhere is sent none of it, even while it is built.");

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(world, 0, 0)));
        await Pair.RunTicksSync(all.Count + 40);
        await Client.WaitAssertion(() =>
        {
            Assert.That(all.Where(u => !ClientHas(u)).Select(u => SEntMan.ToPrettyString(u).ToString()), Is.Empty, "Someone there is sent all of it.");

            // The levels are named by an entity that means nothing until its maps are there.
            var network = CEntMan.GetEntity(SEntMan.GetNetEntity(below.Network!.Value));
            var levels = CEntMan.GetComponent<CFZMapNetworkComponent>(network).ZLevels;
            Assert.That(levels, Has.Count.EqualTo(SEntMan.GetComponent<CFZMapNetworkComponent>(below.Network!.Value).ZLevels.Count));
            Assert.That(levels.Values, Has.All.Matches<EntityUid>(CEntMan.EntityExists), "The client knows every level.");
        });

        // Home again, and the world is deleted: the client drops it without an error.
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(home, 0, 0)));
        await Pair.RunTicksSync(20);
        await Server.WaitPost(() => SEntMan.System<CFPlanetSystem>().DeleteDestination(world, below.Network));
        await Pair.RunTicksSync(30);
        Assert.That(CEntMan.AllEntities<MapGridComponent>(), Is.Empty);
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, false));
    }
}
