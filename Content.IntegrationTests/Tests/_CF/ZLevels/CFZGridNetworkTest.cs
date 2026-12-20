using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Content.Server.CF.Airship;
using Content.Shared.CF.Airship;
using Content.Shared.Gravity;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

[TestFixture]
[TestOf(typeof(CFZGridConnectorSystem))]
public sealed class CFZGridNetworkTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();

    private (EntityUid Map, Entity<MapGridComponent> Grid) Level()
    {
        var map = Maps.CreateMap(out var id);
        var grid = Maps.CreateGridEntity(id);
        var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        Maps.SetTile(grid, grid, Vector2i.Zero, floor);
        return (map, grid);
    }

    private EntityUid AddConnector(Entity<MapGridComponent> grid)
    {
        var connector = SEntMan.SpawnAtPosition("CFZGridConnector", Maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
        var transforms = SEntMan.System<SharedTransformSystem>();
        Assert.That(transforms.AnchorEntity(connector), Is.True, "Connector must anchor to its grid tile.");
        return connector;
    }

    private void Combine(params EntityUid[] maps)
    {
        var network = Levels.CreateMapNetwork();
        var levels = new Dictionary<EntityUid, int>();
        for (var depth = 0; depth < maps.Length; depth++)
        {
            levels.Add(maps[depth], depth);
        }

        Assert.That(Levels.TryAddMapsIntoNetwork(network, levels), Is.True);
    }

    [Test]
    public async Task MapsNeedALiveStackBeforeSharingAnOffset()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out _);
            var high = Maps.CreateMap(out _);
            SEntMan.EnsureComponent<CFZMapComponent>(low);
            SEntMan.EnsureComponent<CFZMapComponent>(high).Depth = 1;
            Assert.That(Levels.TryGetMapNetwork(low, out _), Is.False);
            Assert.That(Levels.TryGetZLevelOffset(low, high, out _), Is.False);

            Combine(low, high);
            Assert.That(Levels.TryGetZLevelOffset(low, high, out var offset));
            Assert.That(offset, Is.EqualTo(1));
            Assert.That(Levels.TryGetMapNetwork(low, out var network));
            SEntMan.DeleteEntity(network.Owner);
            Assert.That(Levels.TryGetZLevelOffset(low, high, out _), Is.False);
        });
    }

    [Test]
    public async Task ConnectorJoinsAdjacentGridsAndRemovalSplitsThem()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) lower = default, upper = default;
        EntityUid connector = default;
        await Server.WaitPost(() =>
        {
            lower = Level();
            upper = Level();
            Combine(lower.Map, upper.Map);
            connector = AddConnector(lower.Grid);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out var network), Is.True);
            Assert.That(Levels.TryGetGridNetwork(upper.Grid, out var upperNetwork), Is.True);
            Assert.That(upperNetwork.Owner, Is.EqualTo(network.Owner));
            Assert.That(network.Comp.Grids.Count, Is.EqualTo(2));

            SEntMan.RemoveComponent<CFZGridConnectorComponent>(connector);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _), Is.False);
            Assert.That(Levels.TryGetGridNetwork(upper.Grid, out _), Is.False);
        });
    }

    [Test]
    public async Task ReverseConnectorRequiresAnAnchorAndBothLevels()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) lower = default, upper = default;
        EntityUid connector = default;
        await Server.WaitPost(() =>
        {
            lower = Level();
            upper = Level();
            Combine(lower.Map, upper.Map);
            connector = AddConnector(upper.Grid);
            SEntMan.GetComponent<CFZGridConnectorComponent>(connector).AnchorBelow = true;
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _));
            SEntMan.System<SharedTransformSystem>().Unanchor(connector);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _), Is.False);
            Assert.That(SEntMan.System<SharedTransformSystem>().AnchorEntity(connector));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _));
            Assert.That(Levels.TryGetMapNetwork(lower.Map, out var network));
            Assert.That(Levels.TryRemoveMapsFromNetwork(network, new[] { upper.Map }));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFZGridComponent>(lower.Grid), Is.False);
            Assert.That(SEntMan.HasComponent<CFZGridComponent>(upper.Grid), Is.False);
        });
    }

    [Test]
    public async Task RemovingNeighborTileUnlinksConnector()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) lower = default, upper = default;
        await Server.WaitPost(() =>
        {
            lower = Level();
            upper = Level();
            Combine(lower.Map, upper.Map);
            AddConnector(lower.Grid);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _), Is.True);
            Maps.SetTile(upper.Grid, Vector2i.Zero, Tile.Empty);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _), Is.False);
            Assert.That(Levels.TryGetGridNetwork(upper.Grid, out _), Is.False);
        });
    }

    [Test]
    public async Task RemovingAnEndDeckKeepsTheOtherMembers()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) lower = default, middle = default, upper = default;
        EntityUid lowerConnector = default;
        await Server.WaitPost(() =>
        {
            lower = Level();
            middle = Level();
            upper = Level();
            Combine(lower.Map, middle.Map, upper.Map);
            lowerConnector = AddConnector(lower.Grid);
            AddConnector(middle.Grid);
        });

        await Pair.RunTicksSync(3);
        EntityUid survivor = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out var network), Is.True);
            survivor = network.Owner;
            Assert.That(network.Comp.Grids.Count, Is.EqualTo(3));
            Assert.That(Levels.TryGetGridNetwork(upper.Grid, out var upperNetwork), Is.True);
            Assert.That(upperNetwork.Owner, Is.EqualTo(survivor));

            SEntMan.RemoveComponent<CFZGridConnectorComponent>(lowerConnector);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(lower.Grid, out _), Is.False);
            Assert.That(Levels.TryGetGridNetwork(middle.Grid, out var network), Is.True);
            Assert.That(network.Comp.Grids.Count, Is.EqualTo(2));
            Assert.That(network.Owner, Is.EqualTo(survivor));
            Assert.That(Levels.TryGetGridNetwork(upper.Grid, out var upperNetwork), Is.True);
            Assert.That(upperNetwork.Owner, Is.EqualTo(survivor));
        });
    }

    [Test]
    public async Task DeletingGridNetworkClearsEveryMembership()
    {
        Entity<MapGridComponent> first = default, second = default;
        Entity<CFZGridNetworkComponent> network = default;
        await Server.WaitPost(() =>
        {
            first = Level().Grid;
            second = Level().Grid;
            network = Levels.CreateGridNetwork();
            Assert.That(Levels.TryAddGridToNetwork(network, first), Is.True);
            Assert.That(Levels.TryAddGridToNetwork(network, second), Is.True);
            Levels.DeleteGridNetwork(network);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(first, out _), Is.False);
            Assert.That(Levels.TryGetGridNetwork(second, out _), Is.False);
        });
    }

    [Test]
    public async Task DeletingNetworkEntityClearsEveryMembership()
    {
        Entity<MapGridComponent> first = default, second = default;
        Entity<CFZGridNetworkComponent> network = default;
        await Server.WaitPost(() =>
        {
            first = Level().Grid;
            second = Level().Grid;
            network = Levels.CreateGridNetwork();
            Assert.That(Levels.TryAddGridToNetwork(network, first), Is.True);
            Assert.That(Levels.TryAddGridToNetwork(network, second), Is.True);
            SEntMan.QueueDeleteEntity(network.Owner);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(network.Owner), Is.False);
            Assert.That(Levels.TryGetGridNetwork(first, out _), Is.False);
            Assert.That(Levels.TryGetGridNetwork(second, out _), Is.False);
        });
    }

    [Test]
    public async Task MergeAndSplitKeepLargerManagerAndNeverMoveTheDecks()
    {
        var grids = new Entity<MapGridComponent>[5];
        EntityUid large = default, bridge = default;
        var transforms = SEntMan.System<SharedTransformSystem>();
        await Server.WaitPost(() =>
        {
            var maps = new EntityUid[5];
            for (var i = 0; i < grids.Length; i++)
            {
                (maps[i], grids[i]) = Level();
                transforms.SetWorldPosition(grids[i], new Vector2(i * 0.1f, 0));
            }

            Combine(maps);
            AddConnector(grids[0]);
            AddConnector(grids[2]);
            AddConnector(grids[3]);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(grids[2], out var network));
            large = network.Owner;
            Assert.That(network.Comp.Grids, Has.Count.EqualTo(3));
            bridge = AddConnector(grids[1]);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(grids[0], out var network));
            Assert.That(network.Owner, Is.EqualTo(large));
            Assert.That(network.Comp.Grids, Has.Count.EqualTo(5));
            SEntMan.DeleteEntity(bridge);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < grids.Length; i++)
            {
                Assert.That(Levels.TryGetGridNetwork(grids[i], out var network));
                Assert.That(network.Owner == large, Is.EqualTo(i >= 2));
                Assert.That(transforms.GetWorldPosition(grids[i]).X, Is.EqualTo(i * 0.1f).Within(0.001f));
            }

            SEntMan.DeleteEntity(grids[4]);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(grids[2], out var network));
            Assert.That(network.Comp.Grids, Is.EquivalentTo(new[] { grids[2].Owner, grids[3].Owner }));
        });
    }

    [Test]
    public async Task RotationAndAnImpulseOnTheUpperDeckKeepBothLevels()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) lower = default, upper = default;
        var transforms = SEntMan.System<SharedTransformSystem>();
        await Server.WaitPost(() =>
        {
            lower = Level();
            upper = Level();
            Combine(lower.Map, upper.Map);
            transforms.SetWorldPosition(upper.Grid, new Vector2(0.25f, 0f));
            AddConnector(lower.Grid);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            transforms.SetWorldPositionRotation(lower.Grid, new Vector2(3f, 4f), Angle.FromDegrees(90));
            var pos = transforms.GetWorldPosition(upper.Grid);
            Assert.That(Vector2.Distance(pos, new Vector2(3f, 4.25f)), Is.LessThan(0.001f));
            Assert.That(transforms.GetWorldRotation(upper.Grid).Degrees, Is.EqualTo(90).Within(0.01));
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(upper.Grid, new Vector2(2, 0));
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(lower.Grid).MapUid, Is.EqualTo(lower.Map));
            Assert.That(SEntMan.GetComponent<TransformComponent>(upper.Grid).MapUid, Is.EqualTo(upper.Map));
            var velocity = SEntMan.GetComponent<PhysicsComponent>(lower.Grid).LinearVelocity;
            Assert.That(velocity.X, Is.GreaterThan(0f));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(upper.Grid).LinearVelocity.X,
                Is.EqualTo(velocity.X).Within(0.001f));
            Assert.That(transforms.GetWorldPosition(lower.Grid).X, Is.GreaterThan(3f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PilotMovesEachDeckThroughItsOwnGap(bool split)
    {
        EntityUid bottom = default, middle = default, top = default, first = default, second = default;
        EntityUid console = default, pilot = default, connector = default, gapA = default, gapB = default;
        var helm = SEntMan.System<CFAirshipHelmSystem>();
        EntityUid MapOf(EntityUid grid) => SEntMan.GetComponent<TransformComponent>(grid).MapUid!.Value;
        var ship = new ResPath("/Maps/_CF/Airships/CFTestAirship.yml");

        await Server.WaitPost(() =>
        {
            bottom = Maps.CreateMap(out var idA);
            middle = Maps.CreateMap(out var idB);
            top = Maps.CreateMap(out _);
            Combine(bottom, middle, top);
            var loader = SEntMan.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(idA, ship, out var a));
            Assert.That(loader.TryLoadGrid(idB, ship, out var b));
            first = a!.Value;
            second = b!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(first);
            var tile = Maps.GetAllTiles(first, grid).First().GridIndices;
            connector = SEntMan.SpawnAtPosition("CFZGridConnector", Maps.GridTileToLocal(first, grid, tile));
            var consoles = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == first)
                    console = uid;
            }

            pilot = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(console).Coordinates);
            SEntMan.EnsureComponent<PilotComponent>(pilot).Console = console;
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Levels.TryGetGridNetwork(first, out var network));
            Assert.That(network.Comp.Grids, Does.Contain(second));
            Assert.That(helm.ClimbRefusal((first, SEntMan.GetComponent<MapGridComponent>(first)), bottom, 1), Is.Null);
            var gravity = SEntMan.EnsureComponent<GravityComponent>(first);
            gravity.Inherent = gravity.Enabled = true;
            Assert.That(helm.SetPilotVerticalInput(pilot, console, 1, true));
        });

        await Pair.RunTicksSync(12);
        await Server.WaitAssertion(() =>
        {
            gapA = MapOf(first);
            gapB = MapOf(second);
            Assert.That(gapA, Is.Not.EqualTo(gapB));
            Assert.That(SEntMan.GetComponent<CFZTransitMapComponent>(gapA).UpperMap, Is.EqualTo(middle));
            Assert.That(SEntMan.GetComponent<CFZTransitMapComponent>(gapB).UpperMap, Is.EqualTo(top));
            Assert.That(Levels.TryGetGridNetwork(first, out var network));
            Assert.That(network.Comp.Grids, Does.Contain(second));
            Assert.That(SEntMan.GetComponent<CFAirshipClimbComponent>(second).Progress,
                Is.EqualTo(SEntMan.GetComponent<CFAirshipClimbComponent>(first).Progress));
            if (split)
                SEntMan.DeleteEntity(connector);
        });

        if (split)
        {
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Levels.TryGetGridNetwork(first, out _), Is.False);
                Assert.That(helm.SetPilotVerticalInput(pilot, console, 1, false));
            });
        }

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(first), Is.EqualTo(split ? bottom : middle));
            Assert.That(MapOf(second), Is.EqualTo(split ? middle : top));
            Assert.That(SEntMan.EntityExists(gapA) || SEntMan.EntityExists(gapB), Is.False);
            Assert.That(Levels.TryGetGridNetwork(first, out _), Is.EqualTo(!split));
            Assert.That(helm.SetPilotVerticalInput(pilot, console, 1, false));
            if (!split)
                Assert.That(helm.SetPilotVerticalInput(pilot, console, -1, true));
        });

        if (split)
            return;

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(first), Is.EqualTo(bottom));
            Assert.That(MapOf(second), Is.EqualTo(middle));
            Assert.That(Levels.TryGetGridNetwork(first, out _));
            Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(first), Is.False);
        });
    }
}
