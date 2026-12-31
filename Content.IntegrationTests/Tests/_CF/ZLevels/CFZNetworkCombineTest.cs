using Content.Shared.CF.Adventure;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Mapping;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Maps;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// cf_znetwork_combine makes every level part of the world: a map that was a grid itself becomes a map holding one,
/// every grid on every level is anchored, and every grid has air.
/// </summary>
[TestFixture]
[TestOf(typeof(CFZLevelSettleSystem))]
public sealed class CFZNetworkCombineTest : GameTest
{
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    private void Floor(EntityUid grid, MapGridComponent comp, int fromX, int toX, int y)
    {
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = fromX; x <= toX; x++)
        {
            Maps.SetTile(grid, comp, new Vector2i(x, y), new Tile(plating.TileId));
        }
    }

    [Test]
    public async Task CombinedLevelsAreAnchoredGridsFullOfAir()
    {
        MapId ground = default, roofs = default;
        EntityUid roofsMap = default, wall = default;

        await Server.WaitPost(() =>
        {
            // The ground: a plain map with a floor grid on it.
            Maps.CreateMap(out ground, runMapInit: false);
            var floor = Maps.CreateGridEntity(ground);
            Floor(floor, floor.Comp, -3, 3, 0);

            // The roofs: a map that is a grid itself, as a planet is, with a wall on it, and a second patch of
            // roof painted apart from it.
            roofsMap = Maps.CreateMap(out roofs, runMapInit: false);
            var mapGrid = SEntMan.EnsureComponent<MapGridComponent>(roofsMap);
            Floor(roofsMap, mapGrid, 0, 2, 0);
            wall = SEntMan.SpawnAtPosition("CFWallStonebrickOld", new EntityCoordinates(roofsMap, 1.5f, 0.5f));

            var patch = Maps.CreateGridEntity(roofs);
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(patch, new Vector2(10f, 0f));
            Floor(patch, patch.Comp, 0, 1, 0);

            Server.ResolveDependency<IConsoleHost>().ExecuteCommand(null, $"cf_znetwork_combine {ground} {roofs}");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MapGridComponent>(roofsMap), Is.False, "The roofs map is a grid no more.");

            var atmos = SEntMan.System<AtmosphereSystem>();
            foreach (var mapId in new[] { ground, roofs })
            {
                var grids = Maps.GetAllGrids(mapId).ToList();
                Assert.That(grids, Is.Not.Empty);
                foreach (var grid in grids)
                {
                    var name = SEntMan.ToPrettyString(grid);
                    Assert.That(SEntMan.HasComponent<CFAnchoredGridComponent>(grid), $"{name} is anchored.");
                    Assert.That(SEntMan.GetComponent<PhysicsComponent>(grid).BodyType, Is.EqualTo(BodyType.Static), $"{name} is static.");

                    var gridAtmos = SEntMan.GetComponent<GridAtmosphereComponent>(grid);
                    foreach (var (indices, tile) in gridAtmos.Tiles)
                    {
                        if (tile.Air == null)
                            continue; // Under the wall.

                        Assert.That(tile.Air.GetMoles(Gas.Oxygen), Is.GreaterThan(10f), $"{name} {indices} has air.");
                    }
                }
            }

            Assert.That(Maps.GetAllGrids(roofs).Count(), Is.EqualTo(2), "The old map-grid and the patch.");

            var wallXform = SEntMan.GetComponent<TransformComponent>(wall);
            Assert.That(wallXform.Anchored, "The wall is still anchored.");
            Assert.That(wallXform.GridUid, Is.Not.Null.And.Not.EqualTo(roofsMap), "On the new grid.");
            Assert.That(SEntMan.System<SharedTransformSystem>().GetWorldPosition(wall),
                Is.EqualTo(new Vector2(1.5f, 0.5f)), "Where it stood.");
        });
    }
}
