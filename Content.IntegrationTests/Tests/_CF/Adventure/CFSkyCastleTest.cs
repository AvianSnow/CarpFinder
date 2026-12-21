using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CCVar;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Combat;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// The round map is the Sky Castle, and a small airship is moored at each of its berths when the map starts:
/// flush against a dock, over no tile of the island, and still there a while later.
/// </summary>
[TestFixture]
public sealed class CFSkyCastleTest : GameTest
{
    private static readonly ProtoId<GameMapPoolPrototype> Pool = "CFMapPool";
    private static readonly ProtoId<GameMapPrototype> Castle = "CFSkyCastle";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task FourAirshipsAreMooredAtTheDocks()
    {
        var path = Server.ProtoMan.Index(Castle).MapPath;
        Entity<MapComponent>? map = null;
        HashSet<Entity<MapGridComponent>> loaded = default!;
        var ships = new List<Entity<MapGridComponent>>();
        var starts = new List<Vector2>();
        EntityUid island = default;

        await Server.WaitPost(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var options = new DeserializationOptions { InitializeMaps = true };
            Assert.That(loader.TryLoadMap(path, out map, out loaded, options), $"Failed to load {path}");
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var maps = SEntMan.System<SharedMapSystem>();

            Assert.That(Server.ProtoMan.Index(Pool).Maps, Is.EquivalentTo(new[] { Castle.Id }),
                "The castle is the only map a round starts on.");
            var stations = loaded.Where(g => SEntMan.HasComponent<BecomesStationComponent>(g)).ToList();
            Assert.That(stations, Has.Count.EqualTo(1), "One grid in the map file, the island, becomes the station.");
            island = stations[0];
            Assert.That(SEntMan.HasComponent<MapGridComponent>(map!.Value), Is.False,
                "The castle's map is a normal map, not a map-grid, or stock switches the airships off.");

            var berths = 0;
            var berthQuery = SEntMan.AllEntityQueryEnumerator<CFAirshipBerthComponent, TransformComponent>();
            while (berthQuery.MoveNext(out _, out var berthXform))
            {
                if (berthXform.MapUid == map.Value.Owner)
                    berths++;
            }

            var gridQuery = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var uid, out var grid, out var xform))
            {
                // Whatever else the map file holds (a side island) is no airship.
                if (xform.MapUid == map.Value.Owner && !loaded.Any(g => g.Owner == uid))
                    ships.Add((uid, grid));
            }

            Assert.That(berths, Is.EqualTo(3), "The castle has three berths.");
            Assert.That(ships, Has.Count.EqualTo(berths), "Each berth moored an airship.");
            var islandGrid = SEntMan.GetComponent<MapGridComponent>(island);
            var taken = new HashSet<Vector2i>();
            foreach (var ship in ships)
            {
                var beside = false;
                var tiles = maps.GetAllTiles(ship, ship.Comp);
                while (tiles.MoveNext(out var tile))
                {
                    var world = xforms.ToMapCoordinates(maps.GridTileToLocal(ship, ship.Comp, tile.Value.GridIndices));
                    var onIsland = maps.WorldToTile(island, islandGrid, world.Position);

                    Assert.That(maps.GetTileRef(island, islandGrid, onIsland).Tile.IsEmpty,
                        $"{SEntMan.ToPrettyString(ship)} has a tile over the island's {onIsland}.");
                    Assert.That(taken.Add(onIsland), $"Two airships share the spot over {onIsland}.");

                    foreach (var step in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
                    {
                        beside |= !maps.GetTileRef(island, islandGrid, onIsland + step).Tile.IsEmpty;
                    }
                }

                Assert.That(beside, $"{SEntMan.ToPrettyString(ship)} lies flush against a dock.");
                Assert.That(SEntMan.HasComponent<ShuttleComponent>(ship), "An airship is a shuttle.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(ship).BodyType, Is.EqualTo(BodyType.Dynamic),
                    "An airship is not switched off.");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(ship).EntityLifeStage,
                    Is.EqualTo(EntityLifeStage.MapInitialized), "An airship is map initialised.");
                starts.Add(xforms.GetWorldPosition(ship));
            }
        });

        await Pair.RunTicksSync(120);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            for (var i = 0; i < ships.Count; i++)
            {
                var drift = (xforms.GetWorldPosition(ships[i]) - starts[i]).Length();
                Assert.That(drift, Is.LessThan(0.05f), $"{SEntMan.ToPrettyString(ships[i])} stays at its berth.");
            }
        });
    }

    /// <summary>
    /// A round on the castle has ruins floating near it with monsters in them, clear of the island and of the moored
    /// airships, and no monster on the island: the castle is the safe harbour.
    /// </summary>
    [Test]
    public async Task RuinsWithMonstersFloatClearOfTheSafeCastle()
    {
        EntityUid mapUid = default;
        IReadOnlyList<EntityUid> fromFile = default!;

        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.GridFill, true);
            var castle = Server.ProtoMan.Index(Castle);
            fromFile = SEntMan.System<GameTicker>().LoadGameMap(castle, out var mapId);
            mapUid = SEntMan.System<SharedMapSystem>().GetMap(mapId);
            // A round inits the map after its stations are set up, so after the ruins are placed.
            SEntMan.System<SharedMapSystem>().InitializeMap(mapId);
            Server.CfgMan.SetCVar(CCVars.GridFill, false);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var maps = SEntMan.System<SharedMapSystem>();

            EntityUid island = default;
            var ships = new List<EntityUid>();
            var ruins = new List<EntityUid>();
            var gridQuery = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid != mapUid)
                    continue;

                if (SEntMan.HasComponent<BecomesStationComponent>(uid))
                    island = uid;
                else if (SEntMan.HasComponent<CFIslandCliffsComponent>(uid))
                    ruins.Add(uid);
                else if (!fromFile.Contains(uid))
                    ships.Add(uid);
            }

            Assert.That(SEntMan.EntityExists(island), "The island is there.");
            Assert.That(ships, Has.Count.EqualTo(3), "Three airships are moored.");
            Assert.That(ruins, Has.Count.InRange(2, 3), "Two or three ruins float near the castle.");

            // No two grids share a spot, counted in the island's tiles: a round may turn and shift the whole map.
            var islandGrid = SEntMan.GetComponent<MapGridComponent>(island);
            var taken = new Dictionary<Vector2i, EntityUid>();
            foreach (var uid in ships.Append(island).Concat(ruins))
            {
                var grid = SEntMan.GetComponent<MapGridComponent>(uid);
                var tiles = maps.GetAllTiles(uid, grid);
                var mine = new HashSet<Vector2i>();
                while (tiles.MoveNext(out var tile))
                {
                    var world = xforms.ToMapCoordinates(maps.GridTileToLocal(uid, grid, tile.Value.GridIndices)).Position;
                    mine.Add(maps.WorldToTile(island, islandGrid, world));
                }

                foreach (var spot in mine)
                {
                    Assert.That(taken.TryAdd(spot, uid),
                        $"{SEntMan.ToPrettyString(uid)} lies over {SEntMan.ToPrettyString(taken.GetValueOrDefault(spot))} at {spot}.");
                }
            }

            var onRuin = ruins.ToDictionary(r => r, _ => 0);
            var elsewhere = new List<string>();
            var monsters = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (monsters.MoveNext(out var uid, out var combat, out var xform))
            {
                if (xform.MapUid != mapUid || !combat.DiesAtZeroHp)
                    continue;

                if (xform.GridUid is { } on && onRuin.ContainsKey(on))
                    onRuin[on]++;
                else
                    elsewhere.Add(SEntMan.ToPrettyString(uid).ToString());
            }

            Assert.That(elsewhere, Is.Empty, "No monster is on the castle or an airship.");
            foreach (var (ruin, count) in onRuin)
            {
                Assert.That(count, Is.GreaterThan(0), $"{SEntMan.ToPrettyString(ruin)} has monsters in it.");
            }
        });
    }

    /// <summary>
    /// The yard consoles on the docks call an airship into the nearest empty sky: over no tile of the island or of
    /// another airship, flush against the island, close to the console, and one to a player.
    /// </summary>
    [Test]
    public async Task AYardConsoleCallsAnAirshipAlongside()
    {
        var path = Server.ProtoMan.Index(Castle).MapPath;
        Entity<MapComponent>? map = null;
        HashSet<Entity<MapGridComponent>> loaded = default!;

        await Server.WaitPost(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var options = new DeserializationOptions { InitializeMaps = true };
            Assert.That(loader.TryLoadMap(path, out map, out loaded, options), $"Failed to load {path}");
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var yards = SEntMan.System<CFAirshipYardSystem>();
            var island = loaded.First(g => SEntMan.HasComponent<BecomesStationComponent>(g));

            var consoles = new List<Entity<CFAirshipYardComponent>>();
            var query = SEntMan.AllEntityQueryEnumerator<CFAirshipYardComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var yard, out var xform))
            {
                if (xform.MapUid == map!.Value.Owner)
                    consoles.Add((uid, yard));
            }

            Assert.That(consoles, Has.Count.EqualTo(3), "The castle has a yard console on each pier and on the south dock.");
            Assert.That(Server.ProtoMan.EnumeratePrototypes<CFAirshipPrototype>().Count(), Is.GreaterThan(1),
                "The yard has a list of airships.");

            foreach (var airship in Server.ProtoMan.EnumeratePrototypes<CFAirshipPrototype>())
            {
                Assert.That(Server.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>().ContentFileExists(airship.Path),
                    $"{airship.ID}'s file exists.");
            }

            var called = new List<EntityUid>();
            foreach (var console in consoles)
            {
                // One airship a player: a second call is refused at every console, until the first ship is gone.
                var player = new NetUserId(Guid.NewGuid());
                Assert.That(yards.TryCall(console, "Small", null, player, out var ship), $"{SEntMan.ToPrettyString(console)} calls a ship.");
                foreach (var other in consoles)
                {
                    Assert.That(yards.TryCall(other, "Test", null, player, out _), Is.False, "A player has one airship.");
                }

                called.Add(ship);

                // The berths' own airships already hold the closest spots, so this one lies past them.
                var middle = SEntMan.GetComponent<MapGridComponent>(ship).LocalAABB.Center;
                var reach = (Vector2.Transform(middle, xforms.GetWorldMatrix(ship)) - xforms.GetWorldPosition(console)).Length();
                Assert.That(reach, Is.LessThan(20f), "The airship is near its console.");
            }

            var taken = new HashSet<Vector2i>();
            var gridQuery = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var uid, out var grid, out var xform))
            {
                if (xform.MapUid != map!.Value.Owner || loaded.Any(g => g.Owner == uid))
                    continue;

                var beside = false;
                var tiles = maps.GetAllTiles(uid, grid);
                while (tiles.MoveNext(out var tile))
                {
                    var world = xforms.ToMapCoordinates(maps.GridTileToLocal(uid, grid, tile.Value.GridIndices)).Position;
                    var spot = maps.WorldToTile(island, island.Comp, world);
                    Assert.That(maps.GetTileRef(island, island.Comp, spot).Tile.IsEmpty,
                        $"{SEntMan.ToPrettyString(uid)} has a tile over the island's {spot}.");
                    Assert.That(taken.Add(spot), $"Two airships share the spot over {spot}.");

                    foreach (var step in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
                    {
                        beside |= !maps.GetTileRef(island, island.Comp, spot + step).Tile.IsEmpty;
                    }
                }

                if (called.Contains(uid))
                    Assert.That(beside, $"{SEntMan.ToPrettyString(uid)} lies flush against the island.");
            }

            var owner = SEntMan.GetComponent<CFCalledAirshipComponent>(called[0]).Player;
            SEntMan.DeleteEntity(called[0]);
            Assert.That(yards.HasAirship(owner), Is.False, "With the airship gone, its player may call another.");
        });
    }

    /// <summary>
    /// The castle has two levels above the island. A round leaves the island where it was saved, so the levels lie
    /// straight over it: the tile above every staircase is open, and each level has air to breathe.
    /// </summary>
    [Test]
    public async Task TheCastleHasTwoLevelsAboveWithAirAndOpenStairwells()
    {
        EntityUid mapUid = default;
        IReadOnlyList<EntityUid> fromFile = default!;

        await Server.WaitPost(() =>
        {
            var castle = Server.ProtoMan.Index(Castle);
            fromFile = SEntMan.System<GameTicker>().LoadGameMap(castle, out var mapId);
            mapUid = SEntMan.System<SharedMapSystem>().GetMap(mapId);
            SEntMan.System<SharedMapSystem>().InitializeMap(mapId);
        });

        await Pair.RunTicksSync(120);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var levels = SEntMan.System<CFZLevelsSystem>();
            var atmos = SEntMan.System<AtmosphereSystem>();

            var island = fromFile.Single(g => SEntMan.HasComponent<BecomesStationComponent>(g));
            Assert.That(xforms.GetWorldPosition(island).Length(), Is.LessThan(0.01f), "The island is where it was saved.");
            Assert.That(Math.Abs(xforms.GetWorldRotation(island).Theta), Is.LessThan(0.001), "The island is not turned.");

            Assert.That(levels.TryMapUp(mapUid, out var first), "There is a level above the island.");
            Assert.That(levels.TryMapUp(first.Owner, out var second), "There is a level above that.");
            Assert.That(levels.TryMapUp(second.Owner, out _), Is.False, "And none above the roof.");
            Assert.That(levels.TryMapDown(mapUid, out _), Is.False, "Nothing lies under the island.");

            foreach (var level in new[] { mapUid, first.Owner, second.Owner })
            {
                Assert.That(SEntMan.TryGetComponent(level, out MapAtmosphereComponent air) && !air.Space,
                    $"{SEntMan.ToPrettyString(level)} has air of its own.");
                Assert.That(atmos.GetTileMixture(null, level, Vector2i.Zero)!.GetMoles(Gas.Oxygen), Is.GreaterThan(15f));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(level).EntityLifeStage,
                    Is.EqualTo(EntityLifeStage.MapInitialized), "A level is map initialised.");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(level).EntityPaused, Is.False, "A level is not paused.");
            }

            // The upper levels are maps holding a grid each, which ships meet and cannot shove.
            foreach (var levelMap in new[] { first.Owner, second.Owner })
            {
                Assert.That(SEntMan.HasComponent<MapGridComponent>(levelMap), Is.False,
                    $"{SEntMan.ToPrettyString(levelMap)} is a map holding a grid, not a grid itself.");
                var level = LevelGrid(levelMap);
                Assert.That(SEntMan.HasComponent<CFAnchoredGridComponent>(level), $"{SEntMan.ToPrettyString(level)} is anchored.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(level).BodyType, Is.EqualTo(BodyType.Static));
            }

            Assert.That(SEntMan.HasComponent<CFAnchoredGridComponent>(island), "The island is anchored.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(island).BodyType, Is.EqualTo(BodyType.Static));

            // Floor on the upper levels breathes.
            foreach (var levelMap in new[] { first.Owner, second.Owner })
            {
                var level = LevelGrid(levelMap);
                var grid = SEntMan.GetComponent<MapGridComponent>(level);
                var floor = 0;
                var tiles = maps.GetAllTiles(level, grid);
                while (tiles.MoveNext(out var tile))
                {
                    floor++;
                    var mix = atmos.GetTileMixture(level, levelMap, tile.Value.GridIndices);
                    // A tile under a wall has none, which is not vacuum.
                    if (mix != null)
                    {
                        Assert.That(mix.GetMoles(Gas.Oxygen), Is.GreaterThan(15f),
                            $"{SEntMan.ToPrettyString(level)} has too little oxygen at {tile.Value.GridIndices}.");
                    }
                }

                Assert.That(floor, Is.GreaterThan(0), $"{SEntMan.ToPrettyString(level)} has floor.");
            }

            var islandGrid = SEntMan.GetComponent<MapGridComponent>(island);
            var aboveGrid = LevelGrid(first.Owner);
            var above = SEntMan.GetComponent<MapGridComponent>(aboveGrid);
            var stairs = 0;
            var query = SEntMan.AllEntityQueryEnumerator<CFZLevelHighGroundComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid != island)
                    continue;

                stairs++;
                var world = xforms.GetWorldPosition(uid);
                Assert.That(maps.GetTileRef(island, islandGrid, maps.WorldToTile(island, islandGrid, world)).Tile.IsEmpty,
                    Is.False, $"{SEntMan.ToPrettyString(uid)} stands on floor.");
                Assert.That(maps.GetTileRef(aboveGrid, above, maps.WorldToTile(aboveGrid, above, world)).Tile.IsEmpty,
                    $"The tile above {SEntMan.ToPrettyString(uid)} is open.");
            }

            Assert.That(stairs, Is.GreaterThan(0), "The castle has stairs up.");
        });
    }

    /// <summary>The one grid on a level's map, or the map itself when the level is a map that is a grid.</summary>
    private EntityUid LevelGrid(EntityUid map)
    {
        if (SEntMan.HasComponent<MapGridComponent>(map))
            return map;

        var query = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == map)
                return uid;
        }

        Assert.Fail($"{SEntMan.ToPrettyString(map)} holds no grid.");
        return default;
    }
}
