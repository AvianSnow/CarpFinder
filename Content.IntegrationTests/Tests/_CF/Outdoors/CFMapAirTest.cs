using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Outdoors;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Outdoors;

// The test plants air on a tile and reads it back, which only the atmosphere system may do.
#pragma warning disable RA0002

/// <summary>
/// A map saved in the editor keeps the sky's unchanging air on tiles that have since been floored over, because air is
/// not worked out while a map is paused. A wall on such a tile stopped a Debug server at round start
/// (<c>ShuntTileVolume</c> asserts), so run this with <c>-c Debug</c> to see that.
/// </summary>
[TestFixture]
public sealed class CFMapAirTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static GasMixture Sky()
    {
        var sky = new GasMixture(Atmospherics.CellVolume) { Temperature = 290f };
        sky.AdjustMoles(Gas.Oxygen, 21.8f);
        sky.AdjustMoles(Gas.Nitrogen, 82.1f);
        sky.MarkImmutable();
        return sky;
    }

    [Test]
    public async Task FlooredOverSkyGetsAirOfItsOwn()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Pair.RunTicksSync(30);

        var open = map.Origin;
        var walled = map.Origin + new Vector2i(1, 0);
        GridAtmosphereComponent air = default!;

        await Server.WaitPost(() =>
        {
            air = SEntMan.GetComponent<GridAtmosphereComponent>(map.Grid);
            var sky = Sky();
            air.Tiles[open].Air = sky;
            air.Tiles[walled].Air = sky;

            SEntMan.SpawnAttachedTo("WallSolid", map.Local(1, 0));
            var atmos = SEntMan.System<AtmosphereSystem>();
            atmos.InvalidateTile(map.Grid, open);
            atmos.InvalidateTile(map.Grid, walled);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(air.Tiles[walled].Air, Is.Null, "A wall leaves no air on its tile.");
                Assert.That(air.Tiles[open].Air, Is.Not.Null);
                Assert.That(air.Tiles[open].Air!.Immutable, Is.False, "Floor has air that can change.");
                Assert.That(air.Tiles[open].Air!.GetMoles(Gas.Oxygen), Is.GreaterThan(1f), "It kept the air it had.");
            });
        });
    }

    [TestCase("CFSkyCastle")]
    [TestCase("CFDragonDungeon")]
    public async Task TheRoundMapHasNoSkyAirOnFloor(string roundMap)
    {
        var path = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>(roundMap)).MapPath;
        HashSet<Entity<MapGridComponent>> grids = default!;

        await Server.WaitPost(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var options = new DeserializationOptions { InitializeMaps = true };
            Assert.That(loader.TryLoadMap(path, out _, out grids, options), $"Failed to load {path}");
        });

        await Pair.RunTicksSync(120);

        await Server.WaitAssertion(() =>
        {
            var stale = new List<Vector2i>();
            var seen = 0;
            foreach (var grid in grids)
            {
                if (!SEntMan.TryGetComponent(grid, out GridAtmosphereComponent air))
                {
                    // A planet map is its own grid and breathes the map's air alone. Stock gives it no grid atmosphere,
                    // so there is no tile for stale sky air to sit on.
                    var map = SEntMan.GetComponent<TransformComponent>(grid).MapUid;
                    if (SEntMan.TryGetComponent(map, out MapAtmosphereComponent mapAir) && !mapAir.Space)
                        seen++;
                    continue;
                }

                foreach (var (indices, tile) in air.Tiles)
                {
                    seen++;
                    if (tile.Air is { Immutable: true } && !tile.MapAtmosphere)
                        stale.Add(indices);
                }
            }

            Assert.That(seen, Is.GreaterThan(0), "The map has air.");
            Assert.That(stale, Is.Empty, $"Floor with the sky's air: {string.Join(" ", stale.Take(10))}");
        });
    }
    /// <summary>
    /// The sky ruins were saved with a grid atmosphere and no air on any tile, so their floor came up as vacuum and
    /// the monsters in them suffocated. New floor under a breathable sky starts with the sky's air.
    /// </summary>
    [TestCase("/Maps/_CF/Ruins/sky_cave.yml")]
    [TestCase("/Maps/_CF/Ruins/sky_crypt.yml")]
    [TestCase("/Maps/_CF/Ruins/sky_village.yml")]
    public async Task ARuinInTheSkyHasAir(string path)
    {
        Entity<MapGridComponent>? grid = null;

        await Server.WaitPost(() =>
        {
            var mapUid = SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(mapUid);
            var loader = SEntMan.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(mapId, new ResPath(path), out grid), $"Failed to load {path}");
        });

        await Pair.RunTicksSync(120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(grid!.Value, out GridAtmosphereComponent air), "The ruin has its own air.");
            var floor = 0;
            var vacuum = new List<Vector2i>();
            foreach (var (indices, tile) in air.Tiles)
            {
                if (tile.Air == null || tile.MapAtmosphere)
                    continue;

                floor++;
                if (tile.Air.GetMoles(Gas.Oxygen) < 15f)
                    vacuum.Add(indices);
            }

            Assert.That(floor, Is.GreaterThan(0), "The ruin has floor with air on it.");
            Assert.That(vacuum, Is.Empty, $"Floor with too little oxygen: {string.Join(" ", vacuum.Take(10))}");
        });
    }
}
