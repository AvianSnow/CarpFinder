using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Atmos.Components;
using Content.Server.CF.Adventure;
using Content.Server.CF.Outdoors;
using Content.Server.Parallax;
using Content.Shared.CF.Adventure;
using Content.Shared.Doors.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The mega dungeon built on a planet: every stage, the ways between, and the dragon at the end.</summary>
[TestFixture]
[TestOf(typeof(CFAdventureSiteSystem))]
public sealed class CFMegaDungeonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly ProtoId<CFPlanetSitePrototype> Meadow = "Meadow";
    private static readonly ProtoId<CFAdventureSitePrototype> Mega = "MegaDungeon";

    /// <summary>
    /// From the village's entrance a party can walk through the forest, down the mineshaft, through the cave and the
    /// crypt, to the rest room with its burning bonfire and its chest of potions, and on to the dragon.
    /// </summary>
    [Test]
    public async Task TheWholeRunCanBeWalkedToTheDragon([Values(3, 41)] int seed)
    {
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
            job = SEntMan.System<CFPlanetSystem>().Generate(SProtoMan.Index(Meadow), 3, 4, seed, Mega));
        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon finished building.");
        var built = await job;
        Assert.That(built, Is.Not.Null, "The mega dungeon built.");
        var planet = built!.Value;

        // Long enough for the bonfire to catch.
        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var counts = new Dictionary<string, List<EntityUid>>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.MapUid == planet.Map && meta.EntityPrototype is { } proto)
                {
                    if (!counts.TryGetValue(proto.ID, out var list))
                        counts[proto.ID] = list = new List<EntityUid>();
                    list.Add(uid);
                }
            }

            List<EntityUid> Of(string id) => counts.GetValueOrDefault(id) ?? new List<EntityUid>();

            Assert.That(Of("CFEncounterSpawnerDragonLair"), Has.Count.EqualTo(1), "The dragon waits at the end.");
            Assert.That(Of("CFBonfireLit"), Has.Count.EqualTo(1), "The rest room has its bonfire.");
            Assert.That(Of("CFLairSupplies"), Has.Count.EqualTo(1), "The rest room has its supplies.");
            var dragon = Of("CFEncounterSpawnerDragonLair")[0];
            var bonfire = Of("CFBonfireLit")[0];
            var supplies = Of("CFLairSupplies")[0];

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<FlammableComponent>(bonfire).OnFire, "The bonfire is burning.");

                var inside = SEntMan.System<SharedContainerSystem>().GetContainer(supplies, "entity_storage").ContainedEntities
                    .Select(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID)
                    .ToList();
                Assert.That(inside.Count(id => id == "CFHealingPotionMinor"), Is.EqualTo(4), "Four healing potions.");
                Assert.That(inside.Count(id => id == "CFElixirOfLifeMinor"), Is.EqualTo(2), "Two elixirs of life.");

                // Each stage and each way between is there.
                foreach (var id in new[] { "CFStoneWellBroken", "CFMineShoring", "CFMineSign", "CFWallMarbleBrick", "CFWallmountTorchIgnited", "CFIronDoor" })
                {
                    Assert.That(Of(id), Is.Not.Empty, $"There is a {id}.");
                }

                var tile = (EntityUid uid) => maps.CoordinatesToTile(planet.Map, grid, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
                var start = maps.CoordinatesToTile(planet.Map, grid, planet.Entrance);
                var reached = Walk(planet.Map, grid, start, 450);
                Assert.That(reached.Contains(tile(bonfire)) || CFAround(reached, tile(bonfire)), "The rest room can be walked to.");
                Assert.That(CFAround(reached, tile(dragon)), "The dragon can be walked to.");
                Assert.That(CFAround(reached, maps.CoordinatesToTile(planet.Map, grid, planet.Deepest)), "The core, which is solid, can be walked up to.");

                // The core is past the dragon, the far end of the whole run.
                var core = maps.CoordinatesToTile(planet.Map, grid, planet.Deepest);
                Assert.That((core - start).Length, Is.GreaterThan(150), "It is a long way down.");
            });
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The cobblestone road from the landing pad comes into the village, the first stage, down one of its streets, so a
    /// party that keeps to the cobbles walks from the landing point to the well in its square.
    /// </summary>
    [Test]
    public async Task TheLandingRoadJoinsTheVillageStreets()
    {
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
            job = SEntMan.System<CFPlanetSystem>().Generate(SProtoMan.Index(Meadow), 3, 4, 3, Mega));
        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon finished building.");
        var built = await job;
        Assert.That(built, Is.Not.Null, "The mega dungeon built.");
        var planet = built!.Value;

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var grid = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var wells = new HashSet<Vector2i>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapUid == planet.Map && meta.EntityPrototype?.ID == "CFStoneWellBroken")
                    wells.Add(maps.CoordinatesToTile(planet.Map, grid, xform.Coordinates));
            }

            Assert.That(wells, Is.Not.Empty, "The village has its well.");

            var seen = new HashSet<Vector2i> { Vector2i.Zero };
            var open = new Queue<Vector2i>();
            open.Enqueue(Vector2i.Zero);
            var reached = false;
            while (open.TryDequeue(out var tile))
            {
                if (wells.Any(w => System.Math.Abs(w.X - tile.X) + System.Math.Abs(w.Y - tile.Y) <= 1))
                {
                    reached = true;
                    break;
                }

                foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                {
                    var next = tile + step;
                    if (seen.Count > 40000 || !seen.Add(next))
                        continue;

                    if (tiles[maps.GetTileRef(planet.Map, grid, next).Tile.TypeId].ID == "CFFloorCobblestone")
                        open.Enqueue(next);
                }
            }

            Assert.That(reached, Is.True, "Road and street lead from the landing point to the village's well.");
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(planet.Map));
    }

    /// <summary>
    /// The village's way on to the next stage starts at a street mouth facing on along the axis, as the way in does,
    /// and not at whatever floor lies furthest on.
    /// </summary>
    [Test]
    public async Task TheWayOnLeavesDownAStreet([Range(1, 6)] int seed)
    {
        Task<CFSiteLayout?> job = default!;
        EntityUid map = default;
        await Server.WaitPost(() =>
        {
            var planet = SProtoMan.Index(Meadow);
            map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
            SEntMan.System<BiomeSystem>().EnsurePlanet(map, SProtoMan.Index(planet.Biome), seed, mapLight: planet.Light);
            job = SEntMan.System<CFAdventureSiteSystem>().GenerateOn(SProtoMan.Index(Mega),
                (map, SEntMan.GetComponent<MapGridComponent>(map)), new Vector2i(80, 0), Vector2i.Zero, 3, 4, seed);
        });
        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The mega dungeon finished building.");
        var layout = await job;
        Assert.That(layout, Is.Not.Null, "The mega dungeon built.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(layout!.Value.Exit, Is.Not.Null, "The village has a way on.");
            Assert.That(layout.Value.Gates, Is.Not.Null.And.Not.Empty, "The village has street mouths.");
            Assert.That(layout.Value.Gates!, Does.Contain((layout.Value.Exit!.Value, new Vector2i(1, 0))),
                "The way on starts at a street mouth facing along the axis.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<CFAdventureSiteSystem>().DeleteLevels(layout!.Value.LevelMaps);
            SEntMan.DeleteEntity(map);
        });
    }

    private static bool CFAround(HashSet<Vector2i> reached, Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (reached.Contains(tile + new Vector2i(x, y)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Every tile reachable on foot from <paramref name="start"/>: floor with nothing hard anchored on it, a door counting
    /// as open, out to <paramref name="radius"/> tiles.
    /// </summary>
    private HashSet<Vector2i> Walk(EntityUid map, MapGridComponent grid, Vector2i start, int radius)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        bool Open(Vector2i tile)
        {
            if (maps.GetTileRef(map, grid, tile).Tile.IsEmpty)
                return false;

            var anchored = maps.GetAnchoredEntities(map, grid, tile);
            while (anchored.MoveNext(out var uid))
            {
                if (SEntMan.HasComponent<DoorComponent>(uid.Value))
                    continue;

                if (SEntMan.TryGetComponent(uid.Value, out PhysicsComponent body) && body.CanCollide && body.Hard)
                    return false;
            }

            return true;
        }

        var seen = new HashSet<Vector2i> { start };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        var steps = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
        while (open.TryDequeue(out var tile))
        {
            foreach (var step in steps)
            {
                var next = tile + step;
                if ((next - start).Length > radius || seen.Contains(next) || !Open(next))
                    continue;

                seen.Add(next);
                open.Enqueue(next);
            }
        }

        return seen;
    }
}
