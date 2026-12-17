using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Server.CF.Airship;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>An airship dock docks with another by stock's docking rules, with no power.</summary>
[TestFixture]
public sealed class CFAirshipDockTest : GameTest
{
    private const string Dock = "CFAirshipDock";

    private static readonly ResPath Ship = new("/Maps/_CF/Airships/SmallAirShip.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task TwoDocksJoinAndOpenAndLetGoAgain()
    {
        EntityUid dockA = default;
        EntityUid dockB = default;

        await Server.WaitPost(() =>
        {
            var berths = SEntMan.System<CFAirshipBerthSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();

            Assert.That(berths.TryLoad(Ship, out var first, out var sky), $"Failed to load {Ship}");
            Assert.That(berths.TryLoad(Ship, out var second, out var scratch), $"Failed to load {Ship}");

            // Both ships in one sky, well apart.
            var skyMap = maps.GetMap(sky);
            transform.SetCoordinates(second!.Value.Owner, new EntityCoordinates(skyMap, new Vector2(60f, 0f)));
            maps.DeleteMap(scratch);

            dockA = SpawnOn(first!.Value);
            dockB = SpawnOn(second.Value);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var docking = SEntMan.System<DockingSystem>();
            var compA = SEntMan.GetComponent<DockingComponent>(dockA);
            var compB = SEntMan.GetComponent<DockingComponent>(dockB);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<ApcPowerReceiverComponent>(dockA), Is.False, "A dock needs no power.");
                Assert.That(SEntMan.GetComponent<TransformComponent>(dockA).Anchored, "A dock is anchored, or it cannot dock.");
                Assert.That(SEntMan.GetComponent<DoorComponent>(dockA).State, Is.EqualTo(DoorState.Closed));
            });

            docking.Dock((dockA, compA), (dockB, compB));

            Assert.Multiple(() =>
            {
                Assert.That(compA.DockedWith, Is.EqualTo(dockB));
                Assert.That(compB.DockedWith, Is.EqualTo(dockA));
            });
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<DoorComponent>(dockA).State, Is.EqualTo(DoorState.Open), "Docking opens the gate.");
                Assert.That(SEntMan.GetComponent<DoorComponent>(dockB).State, Is.EqualTo(DoorState.Open), "Docking opens the gate.");
            });

            var docking = SEntMan.System<DockingSystem>();
            docking.Undock((dockA, SEntMan.GetComponent<DockingComponent>(dockA)));
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<DockingComponent>(dockA).DockedWith, Is.Null);
                Assert.That(SEntMan.GetComponent<DockingComponent>(dockB).DockedWith, Is.Null);
                Assert.That(SEntMan.GetComponent<DoorComponent>(dockA).State, Is.EqualTo(DoorState.Closed), "Undocking shuts the gate.");
                Assert.That(SEntMan.GetComponent<DoorComponent>(dockB).State, Is.EqualTo(DoorState.Closed), "Undocking shuts the gate.");
            });
        });
    }

    [Test]
    public async Task ADockPlacedInARoundIsOnTheHelmsListAndLetsLightThrough()
    {
        EntityUid ship = default;
        EntityUid helm = default;
        EntityUid dock = default;

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<CFAirshipBerthSystem>().TryLoad(Ship, out var grid, out _), $"Failed to load {Ship}");
            ship = grid!.Value.Owner;
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.AllEntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship)
                    helm = uid;
            }

            Assert.That(helm.IsValid(), "The small airship has a helm.");

            dock = SpawnOn((ship, SEntMan.GetComponent<MapGridComponent>(ship)));

            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<ShuttleBoundUserInterfaceState>(helm, ShuttleConsoleUiKey.Key, out var state),
                "A new dock sends the helm its list.");

            var netShip = SEntMan.GetNetEntity(ship);
            var netDock = SEntMan.GetNetEntity(dock);
            Assert.That(state!.DockState.Docks.TryGetValue(netShip, out var docks) && docks.Any(d => d.Entity == netDock),
                "The helm lists the dock placed on its ship.");

            Assert.That(SEntMan.GetComponent<OccluderComponent>(dock).Enabled, Is.False, "Light passes a shut dock.");

            var layer = SEntMan.GetComponent<PhysicsComponent>(dock).CollisionLayer;
            Assert.That(layer & (int) CollisionGroup.Opaque, Is.Zero, "A dock is only poles: sight passes it.");
            Assert.That(layer & (int) CollisionGroup.MidImpassable, Is.Not.Zero, "A shut dock still stops walkers.");
        });
    }

    private EntityUid SpawnOn(Entity<MapGridComponent> grid)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var tile = maps.GetAllTiles(grid.Owner, grid.Comp).First().GridIndices;
        return SEntMan.SpawnAttachedTo(Dock, maps.GridTileToLocal(grid.Owner, grid.Comp, tile));
    }
}
