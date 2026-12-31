using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Airship;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Shared.CF.Airship;
using Content.Shared.Maps;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>Which grids are given a hull: airships with a ship deck, and never an island.</summary>
[TestFixture]
[TestOf(typeof(CFShipHullSystem))]
public sealed class CFShipHullTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Deck = "CFFloorShipDeck";

    [Test]
    public async Task EveryHullsArtExists()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var hulls = Server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<CFShipHullPrototype>().ToList();
            Assert.That(hulls, Is.Not.Empty);
            foreach (var hull in hulls)
            {
                foreach (var path in new[] { hull.Planks, hull.Trim, hull.Rim, hull.Deck })
                {
                    Assert.That(resources.ContentFileExists(path), $"{hull.ID}: {path}");
                }
            }
        });
    }

    /// <summary>The airships in the game are built of the ship deck, so each has one hull.</summary>
    [Test]
    [TestCase("SmallAirShip", 5)]
    [TestCase("CFTestAirship", 9)]
    [TestCase("Airship", 3)]
    public async Task ASavedAirshipHasAHull(string file, int beam)
    {
        var maps = Server.System<SharedMapSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<CFAirshipBerthSystem>().TryLoad(new ResPath($"/Maps/_CF/Airships/{file}.yml"), out var ship, out var mapId));

            // The floor a hull runs under, as the client picks it.
            var floor = new List<Vector2i>();
            var kinds = new HashSet<string>();
            var all = maps.GetAllTiles(ship!.Value, ship.Value.Comp);
            while (all.MoveNext(out var tile))
            {
                var def = (ContentTileDefinition) tiles[tile.Value.Tile.TypeId];
                kinds.Add(def.ID);
                if (!def.Transparent)
                    floor.Add(tile.Value.GridIndices);
            }

            Assert.That(kinds, Does.Contain(Deck));
            Assert.That(kinds, Does.Not.Contain("CFFloorBirchWoodPlanks"));

            var shapes = CFShipHullShape.Build(floor, new CFShipHullPrototype());
            Assert.That(shapes, Has.Count.EqualTo(1));
            Assert.That(shapes[0].Beam, Is.EqualTo(beam));
            maps.DeleteMap(mapId);
        });
    }

    /// <summary>
    /// What the client makes of grids it has been sent: a ship has a hull, a birch raft does not, a ship keeps its hull
    /// with a hole in it, and an island with a deck tile has none.
    /// </summary>
    [Test]
    public async Task TheClientGivesOnlyShipsAHull()
    {
        var maps = Server.System<SharedMapSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        Entity<MapGridComponent> ship = default, raft = default, island = default;
        await Server.WaitPost(() =>
        {
            maps.CreateMap(out var mapId);
            ship = Lay(mapId, Deck);
            raft = Lay(mapId, "CFFloorBirchWoodPlanks");
            island = Lay(mapId, Deck);
            Server.System<CFAnchoredGridSystem>().Anchor(island);
            var override_ = Server.System<Robust.Server.GameStates.PvsOverrideSystem>();
            foreach (var grid in new[] { ship, raft, island })
            {
                override_.AddGlobalOverride(grid);
            }
        });
        await Pair.RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            Assert.That(HasHull(ship), "The ship has a hull.");
            Assert.That(HasHull(raft), Is.False, "A birch floor is no airship.");
            Assert.That(HasHull(island), Is.False, "An island never has one.");
        });

        await Server.WaitPost(() => maps.SetTile(ship, new Vector2i(1, 1), Tile.Empty));
        await Pair.RunTicksSync(30);
        await Client.WaitAssertion(() => Assert.That(HasHull(ship), "It is worked out again when the deck changes."));

        bool HasHull(EntityUid grid)
        {
            var uid = Client.EntMan.GetEntity(Server.EntMan.GetNetEntity(grid));
            var comp = Client.EntMan.GetComponent<MapGridComponent>(uid);
            return Client.System<CFShipHullSystem>().TryGet((uid, comp), out var hull) && hull.Shapes.Count == 1;
        }

        Entity<MapGridComponent> Lay(MapId map, string tile)
        {
            var grid = maps.CreateGridEntity(map);
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid, new Vector2i(x, y), new Tile(tiles[tile].TileId));
                }
            }

            return grid;
        }
    }
}
