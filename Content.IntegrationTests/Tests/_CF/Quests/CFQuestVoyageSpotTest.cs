using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.Quests;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.CF.Quests;
using Content.Shared.Doors.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>
/// A quest's objects in a voyage world are put on ground the terrain leaves alone: not under a hill or a tree, and
/// reachable from the landing. The navigator places quests before the world is built, in the order used here.
/// </summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestVoyageSpotTest : GameTest
{
    private static readonly ProtoId<CFAdventurePrototype> Wolfwood = "Wolfwood";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestVoyageSpotTestHuman
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience

- type: quest
  id: CFTestQuestThreeStones
  kind: Delivery
  name: cf-quest-hermit-letter
  description: cf-quest-hermit-letter-desc
  adventure: Wolfwood
  level: 1
  tier: Minor
  reward: 150
  objectives:
  - name: cf-quest-obj-hermit-letter
    target: CFQuestWaystone
    amount: 3
";

    private bool _walk;

    private async Task<(Entity<CFPlanetBelowComponent> World, List<CFQuestEntry> Entries, EntityCoordinates Core)> Build(ProtoId<CFAdventurePrototype> adventureId, List<string> pool, int seed)
    {
        EntityUid taker = default;
        EntityUid boardUid = default;
        var entries = new List<CFQuestEntry>();
        System.Threading.Tasks.Task<CFPlanet?> job = default!;
        var below = SEntMan.System<CFPlanetBelowSystem>();
        var adventure = SProtoMan.Index(adventureId);

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);
            taker = SEntMan.Spawn("CFQuestVoyageSpotTestHuman", coords);
            boardUid = SEntMan.Spawn("CFQuestBoard", coords);
            var board = new Entity<CFQuestBoardComponent>(boardUid, SEntMan.GetComponent<CFQuestBoardComponent>(boardUid));
            board.Comp.Pool = pool.Select(q => new ProtoId<CFQuestPrototype>(q)).ToList();
            board.Comp.Posted = pool.Count;
            board.Comp.Quests.Clear();
            var quests = SEntMan.System<CFQuestBoardSystem>();
            quests.Fill(board);
            foreach (var entry in board.Comp.Quests.ToList())
            {
                Assert.That(quests.TryTake(board, taker, entry.Id));
                entries.Add(entry);
            }
            job = below.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, seed, queue: false);
        });

        for (var i = 0; i < 2000 && !job.IsCompleted; i++)
            await Pair.RunTicksSync(5);

        var built = await job;
        Assert.That(built, Is.Not.Null);
        var planet = built!.Value;
        Entity<CFPlanetBelowComponent> world = default;
        await Server.WaitPost(() =>
        {
            world = (planet.Map, SEntMan.GetComponent<CFPlanetBelowComponent>(planet.Map));
            // The walk hints follow, from the site's entrance to its deepest point, stairs and all.
            _walk = SEntMan.System<CFQuestRouteSystem>()
                .Find(planet.Entrance, new List<EntityCoordinates> { planet.Deepest }, 2000, out _) != null;
            // The navigator's order: place the quests, then queue the whole world.
            SEntMan.System<CFQuestBoardSystem>().PlaceQuests(adventureId, planet.Map, planet.Deepest, taker, below.QuestGround(planet.Map), entrance: planet.Entrance);
            below.QueueWorld(world);
        });

        for (var i = 0; i < 2000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = below.Busy(world.Comp));
            if (!busy)
                break;

            await Pair.RunTicksSync(5);
        }

        return (world, entries, planet.Deepest);
    }

    private bool IsHard(EntityUid uid)
    {
        return SEntMan.TryGetComponent(uid, out PhysicsComponent body) && body.Hard && body.CanCollide;
    }

    private bool Clear(Entity<MapGridComponent> grid, Vector2i tile, bool allowDoors, EntityUid? except = null)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var anchored = maps.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (uid == except || (allowDoors && SEntMan.HasComponent<DoorComponent>(uid)))
                continue;

            if (IsHard(uid.Value))
                return false;
        }

        return true;
    }

    [Test]
    public async Task TheWaystoneStandsOnReachableGround([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
    {
        var (world, entries, _) = await Build(Wolfwood, new List<string> { "LetterToTheHermit" }, seed);
        var entry = entries[0];
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var below = SEntMan.System<CFPlanetBelowSystem>();
            var surfaceUid = world.Comp.SurfaceMap!.Value;
            var surface = new Entity<MapGridComponent>(surfaceUid, SEntMan.GetComponent<MapGridComponent>(surfaceUid));

            EntityUid stone = default;
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent>();
            while (query.MoveNext(out var uid, out var target))
            {
                if (target.EntryId == entry.Id)
                    stone = uid;
            }

            Assert.That(stone, Is.Not.EqualTo(default(EntityUid)), "The waystone exists.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(stone).GridUid, Is.EqualTo(surfaceUid), "On the surface grid.");
            var tile = maps.CoordinatesToTile(surface, surface.Comp, SEntMan.GetComponent<TransformComponent>(stone).Coordinates);

            var onTile = new List<string>();
            var found = maps.GetAnchoredEntities(surface, surface.Comp, tile);
            while (found.MoveNext(out var other))
            {
                if (other.Value != stone && IsHard(other.Value))
                    onTile.Add(SEntMan.GetComponent<MetaDataComponent>(other.Value).EntityPrototype?.ID ?? "?");
            }

            Assert.That(onTile, Is.Empty, $"Seed {seed}: nothing hard stands on the stone's tile {tile}.");

            var terrain = new CFPlanetTerrain(world.Comp.Seed, world.Comp.Terrain, world.Comp.Keep, world.Comp.LevelMaps.Count, world.Comp.KeepTiles);
            var region = CFPlanetRules.RegionOf(tile - world.Comp.Centre, world.Comp.RegionSize);
            var plan = terrain.Plan(below.BoxOf(world.Comp, region));
            Assert.That(plan.HeightOf(tile), Is.EqualTo(0), $"Seed {seed}: no hill rises on the stone's tile {tile}.");

            // A walk from the landing, or the nearest floor to it.
            var start = new Vector2i(0, 0);
            if (maps.GetTileRef(surface, surface.Comp, start).Tile.IsEmpty)
            {
                var best = int.MaxValue;
                var tiles = maps.GetAllTiles(surface, surface.Comp);
                while (tiles.MoveNext(out var t))
                {
                    var d = Math.Abs(t.Value.GridIndices.X) + Math.Abs(t.Value.GridIndices.Y);
                    if (d < best)
                    {
                        best = d;
                        start = t.Value.GridIndices;
                    }
                }
            }

            var seen = new HashSet<Vector2i> { start };
            var open = new Queue<Vector2i>();
            open.Enqueue(start);
            var steps = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
            while (open.TryDequeue(out var at))
            {
                foreach (var step in steps)
                {
                    var next = at + step;
                    if (seen.Contains(next) || maps.GetTileRef(surface, surface.Comp, next).Tile.IsEmpty ||
                        !Clear(surface, next, true, stone))
                    {
                        continue;
                    }

                    seen.Add(next);
                    open.Enqueue(next);
                }
            }

            var diag = string.Empty;
            if (!seen.Contains(tile))
            {
                var near = seen.OrderBy(t => (t - tile).Length).First();
                diag = $" Reached {seen.Count} tiles, nearest {near} ({(near - tile).Length:0} away).";
                foreach (var step in steps)
                {
                    var n = tile + step;
                    var protos = new List<string>();
                    var f = maps.GetAnchoredEntities(surface, surface.Comp, n);
                    while (f.MoveNext(out var e))
                    {
                        if (IsHard(e.Value))
                            protos.Add(SEntMan.GetComponent<MetaDataComponent>(e.Value).EntityPrototype?.ID ?? "?");
                    }

                    diag += $" [{n}: empty={maps.GetTileRef(surface, surface.Comp, n).Tile.IsEmpty} hard={string.Join(",", protos)}]";
                }
            }

            Assert.That(seen, Does.Contain(tile), $"Seed {seed}: the stone at {tile} can be walked to from {start}.{diag}");
        });
    }

    [Test]
    public async Task SeveralObjectsAllStandOnKeptGround([Values(1, 2, 3)] int seed)
    {
        var (world, entries, core) = await Build(Wolfwood, new List<string> { "CFTestQuestThreeStones" }, seed);
        var entry = entries[0];
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var below = SEntMan.System<CFPlanetBelowSystem>();
            var surfaceUid = world.Comp.SurfaceMap!.Value;
            var surface = new Entity<MapGridComponent>(surfaceUid, SEntMan.GetComponent<MapGridComponent>(surfaceUid));
            // The world's own map holds the rule. Asked of any other map there is none, and everything passes.
            var allowed = below.QuestGround(world.Owner);
            Assert.That(allowed(surfaceUid, new Vector2i(1_000_000, 1_000_000)), Is.False, "The rule refuses ground far outside the world.");

            var tiles = new List<Vector2i>();
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent, TransformComponent>();
            while (query.MoveNext(out _, out var target, out var xform))
            {
                if (target.EntryId == entry.Id)
                    tiles.Add(maps.CoordinatesToTile(surface, surface.Comp, xform.Coordinates));
            }

            Assert.That(tiles, Has.Count.EqualTo(3), "Three stones stand in the world.");
            Assert.That(tiles.Distinct().Count(), Is.EqualTo(3), "On three different tiles.");
            var coreTile = maps.CoordinatesToTile(surface, surface.Comp, core);
            Assert.That(tiles, Does.Not.Contain(coreTile), "None stands on the core's tile.");
            Assert.That(tiles.All(t => allowed(surfaceUid, t)), Is.True, $"Seed {seed}: every stone is on ground the terrain keeps off.");
        });
    }

    /// <summary>
    /// One village, one crypt, one cave, one forest and the farmstead: the worlds are slow to build, so a spread of
    /// the kinds stands for every adventure that names a quest.
    /// </summary>
    [Test]
    public async Task EveryKindOfWorldPlacesItsQuestsOnKeptGround([Values("AbandonedHamlet", "BarrowOfTheNameless", "OvergrownHollow", "PinewoodRidges", "GoblinCellars", "HobgoblinHold", "FrozenOssuary")] string id)
    {
        var pool = SProtoMan.EnumeratePrototypes<CFQuestPrototype>()
            .Where(q => q.Adventure == id).Select(q => q.ID).OrderBy(q => q).ToList();
        Assert.That(pool, Is.Not.Empty);

        var (world, entries, _) = await Build(id, pool, 1);
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var allowed = SEntMan.System<CFPlanetBelowSystem>().QuestGround(world.Owner);
            Assert.That(allowed(world.Comp.SurfaceMap!.Value, new Vector2i(1_000_000, 1_000_000)), Is.False,
                "The rule refuses ground far outside the world.");
            var ids = entries.Select(e => e.Id).ToHashSet();
            var placed = 0;
            var spots = new HashSet<(EntityUid, Vector2i)>();
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var target, out var xform))
            {
                if (!ids.Contains(target.EntryId) || xform.GridUid is not { } grid)
                    continue;

                placed++;
                var tile = maps.CoordinatesToTile(grid, SEntMan.GetComponent<MapGridComponent>(grid), xform.Coordinates);
                Assert.That(allowed(grid, tile), Is.True, $"{id}: {SEntMan.ToPrettyString(uid)} stands on allowed ground at {tile}.");
                Assert.That(spots.Add((grid, tile)), Is.True, $"{id}: nothing shares the tile {tile}.");
            }

            Assert.That(placed, Is.GreaterThan(0), $"{id}: quest objects were placed.");
            Assert.That(_walk, Is.True, $"{id}: the deepest point can be walked to from the entrance.");
        });
    }
}
