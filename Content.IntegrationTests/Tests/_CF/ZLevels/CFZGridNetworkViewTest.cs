using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Airship;
using Content.Client.CF.ZLevels.Core;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.Planet;
using Content.Server.CF.Airship;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Gravity;
using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

[TestFixture]
public sealed class CFZGridNetworkViewTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();

    private EntityUid LoadDeck(MapId map)
    {
        var path = new ResPath("/Maps/_CF/Airships/CFTestAirship.yml");
        Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(map, path, out var grid));
        return grid!.Value;
    }

    private EntityUid ConsoleOn(EntityUid grid)
    {
        var consoles = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.GridUid == grid)
                return uid;
        }

        throw new AssertionException("Missing navigator on test airship.");
    }

    private TransformComponent TransformOf(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid);
    private EntityUid ClientUid(EntityUid server) => CEntMan.GetEntity(SEntMan.GetNetEntity(server));

    private bool EyeOn(EntityUid map) => Server.PlayerMan.Sessions.Single().ViewSubscriptions.Any(eye =>
        SEntMan.TryGetComponent(eye, out TransformComponent transform) && transform.MapUid == map);

    [TestCase(false)]
    [TestCase(true)]
    public async Task BothDecksArriveAndUnlink(bool lateJoin)
    {
        // The integration pool turns spatial PVS off by default.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, true));
        if (lateJoin)
        {
            await Client.ExecuteCommand("disconnect");
            await Pair.ReallyBeIdle();
        }

        EntityUid lower = default, upper = default, top = default, first = default, second = default;
        EntityUid connector = default, rider = default, pilot = default, console = default, maps = default;
        EntityUid manager = default, lowerGap = default, upperGap = default, above = default;
        var helm = SEntMan.System<CFAirshipHelmSystem>();
        await Server.WaitAssertion(() =>
        {
            lower = Maps.CreateMap(out var bottom);
            upper = Maps.CreateMap(out var middle);
            top = Maps.CreateMap(out _);
            above = Maps.CreateMap(out _);
            var stack = Levels.CreateMapNetwork();
            maps = stack.Owner;
            Assert.That(Levels.TryAddMapsIntoNetwork(stack, new Dictionary<EntityUid, int>
                { { lower, 0 }, { upper, 1 }, { top, 2 }, { above, 3 } }));

            first = LoadDeck(bottom);
            second = LoadDeck(middle);
            console = ConsoleOn(first);
            Assert.That(helm.EnsureHelm(first), Is.Not.Null);
            pilot = SEntMan.SpawnAttachedTo("MobHuman", TransformOf(console).Coordinates);
            SEntMan.EnsureComponent<PilotComponent>(pilot).Console = console;
            rider = SEntMan.SpawnAttachedTo("MobHuman", TransformOf(ConsoleOn(second)).Coordinates);
            if (!lateJoin)
                Server.PlayerMan.SetAttachedEntity(Pair.Player!, rider);
        });

        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(first);
            var tile = Maps.GetAllTiles(first, grid).First().GridIndices;
            connector = SEntMan.SpawnAtPosition("CFZGridConnector", Maps.GridTileToLocal(first, grid, tile));
        });
        await Pair.RunTicksSync(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(first, out var network));
            manager = network.Owner;
        });

        if (lateJoin)
        {
            await Client.Connect(Server);
            await Pair.ReallyBeIdle();
            await Server.WaitAssertion(() => Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), rider));
        }

        await Pair.RunTicksSync(40);
        void CheckLinks()
        {
            var clientLevels = CEntMan.System<CFSharedZLevelsSystem>();
            Assert.That(clientLevels.TryGetGridNetwork(ClientUid(first), out var network));
            Assert.That(network.Owner, Is.EqualTo(ClientUid(manager)));
            Assert.That(network.Comp.Grids, Is.EquivalentTo(new[] { ClientUid(first), ClientUid(second) }));
            Assert.That(clientLevels.TryGetGridNetwork(ClientUid(second), out var other));
            Assert.That(other.Owner, Is.EqualTo(network.Owner));
            var link = CEntMan.GetComponent<CFZGridConnectorComponent>(ClientUid(connector));
            Assert.That(link.LinkedGridAbove, Is.EqualTo(ClientUid(second)));
        }

        void CheckSettledView(EntityUid map, int levelsAbove)
        {
            var levels = CEntMan.System<CFClientZLevelsSystem>();
            var passenger = ClientUid(rider);
            var transform = CEntMan.GetComponent<TransformComponent>(passenger);
            Assert.That(transform.MapUid, Is.EqualTo(ClientUid(map)));
            Assert.That(levels.LevelsAboveInView((passenger, transform), false), Is.EqualTo(1));
            Assert.That(levels.LevelsAboveInView((passenger, transform), true), Is.EqualTo(levelsAbove));
        }

        await Client.WaitAssertion(() =>
        {
            CheckLinks();
            CheckSettledView(upper, 2);
        });
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(first);
            gravity.Inherent = gravity.Enabled = true;
            Assert.That(helm.SetPilotVerticalInput(pilot, console, 1, true));
        });

        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            lowerGap = TransformOf(first).MapUid!.Value;
            upperGap = TransformOf(second).MapUid!.Value;
            Assert.That(EyeOn(lowerGap));
            Assert.That(EyeOn(above), "The next roof must remain subscribed during the crossing.");
            MeasureDecks(first, second, maps, manager, lower, upper, top, above, lowerGap, upperGap);
        });
        await Client.WaitAssertion(() =>
        {
            CheckLinks();
            Assert.That(CEntMan.GetComponent<TransformComponent>(ClientUid(pilot)).MapUid, Is.EqualTo(ClientUid(lowerGap)));
            Assert.That(CEntMan.GetComponent<TransformComponent>(ClientUid(rider)).MapUid, Is.EqualTo(ClientUid(upperGap)));
            var progress = CEntMan.GetComponent<CFAirshipClimbComponent>(ClientUid(first)).Progress;
            Assert.That(progress, Is.InRange(0.001f, 0.999f));
            Assert.That(CEntMan.GetComponent<CFAirshipClimbComponent>(ClientUid(second)).Progress, Is.EqualTo(progress));

            // The whole map moves together. The rider's camera and deck must not move a second time.
            CEntMan.FrameUpdate(1f / 60f);
            var eye = CEntMan.GetComponent<EyeComponent>(ClientUid(rider));
            Assert.That(eye.Eye!.Zoom, Is.EqualTo(eye.Zoom));
            var capture = Client.ResolveDependency<IOverlayManager>().GetOverlay<CFAirshipClimbCaptureOverlay>();
            foreach (var passenger in new[] { ClientUid(pilot), ClientUid(rider) })
            {
                Assert.That(CEntMan.HasComponent<CFAirshipClimbOffsetComponent>(passenger), Is.False);
                Assert.That(capture.AnyCovered(CEntMan.GetComponent<TransformComponent>(passenger).MapID), Is.False);
            }
        });

        var oldManager = SEntMan.GetNetEntity(manager);
        var oldGap = SEntMan.GetNetEntity(lowerGap);
        // Release above the midpoint, so the rider settles one level higher with the same roof in view.
        await Pair.RunSeconds(1.2f);
        await Server.WaitAssertion(() => Assert.That(helm.SetPilotVerticalInput(pilot, console, 1, false)));
        await Pair.RunSeconds(2);
        await Client.WaitAssertion(() => CheckSettledView(top, 1));
        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(lowerGap), Is.False);
            Assert.That(EyeOn(above));
            Assert.That(helm.SetPilotVerticalInput(pilot, console, -1, true));
        });

        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFZTransitMapComponent>(TransformOf(second).MapUid!.Value));
            Assert.That(EyeOn(above), "Descending must retain the roof above the departure level.");
        });
        await Pair.RunSeconds(3);
        await Client.WaitAssertion(() => CheckSettledView(upper, 2));
        await Server.WaitAssertion(() =>
        {
            Assert.That(helm.SetPilotVerticalInput(pilot, console, -1, false));
            SEntMan.System<SharedTransformSystem>().Unanchor(connector);
        });
        await Pair.RunTicksSync(40);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(oldGap, out _), Is.False);
            Assert.That(CEntMan.TryGetEntity(oldManager, out _), Is.False);
            Assert.That(CEntMan.HasComponent<CFZGridComponent>(ClientUid(first)), Is.False);
            Assert.That(CEntMan.HasComponent<CFZGridComponent>(ClientUid(second)), Is.False);
            var passenger = ClientUid(rider);
            var transform = CEntMan.GetComponent<TransformComponent>(passenger);
            Assert.That(CEntMan.System<CFClientZLevelsSystem>().LevelsAboveInView((passenger, transform), false),
                Is.Zero, "A deck without an active or linked helm returns to ordinary visibility.");
            Assert.That(CEntMan.GetComponent<CFZGridConnectorComponent>(ClientUid(connector)).LinkedGridAbove,
                Is.EqualTo(EntityUid.Invalid));
        });
    }

    private void MeasureDecks(EntityUid first, EntityUid second, params EntityUid[] managersAndMaps)
    {
        var serializer = Server.ResolveDependency<IRobustSerializer>();
        var entities = new HashSet<EntityUid>(managersAndMaps) { first, second };
        var query = SEntMan.AllEntityQueryEnumerator<TransformComponent>();
        while (query.MoveNext(out var uid, out var transform))
        {
            if (transform.GridUid == first || transform.GridUid == second ||
                transform.MapUid is { } map && managersAndMaps.Contains(map))
                entities.Add(uid);
        }

        foreach (var grid in new[] { first, second })
        {
            var bytes = CFStateSize.Measure(SEntMan, serializer, grid).Compressed;
            TestContext.Out.WriteLine($"Linked deck {grid} compressed bytes {bytes}");
            Assert.That(bytes, Is.LessThan(20 * 1024));
        }

        var combined = CFStateSize.Compress(CFStateSize.Serialize(SEntMan, serializer, entities));
        TestContext.Out.WriteLine($"Linked view with {entities.Count} entities compressed bytes {combined}");
        Assert.That(combined, Is.LessThan(60 * 1024));
    }
}
