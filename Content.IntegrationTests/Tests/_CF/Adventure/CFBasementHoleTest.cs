using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Gathering;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Wall;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// The hole in a planet's ground over a basement stair stays open while a player is near it, and after the biome has
/// let its chunk go and loaded it again: the biome never grows ground back over it.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetSystem))]
public sealed class CFBasementHoleTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly ProtoId<CFPlanetSitePrototype> Meadow = "Meadow";

    // Defined in CFVillageStoreyTest's test prototypes.
    private static readonly ProtoId<CFAdventureSitePrototype> CellarVillage = "CFTestCellarVillage";
    private static readonly EntProtoId BasementStairs = "CFZLevelStairsStone";
    private static readonly EntProtoId Earth = "CFWallDirtIndestructible";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBasementTestDigger
  components:
  - type: CFCombatant
    thinkingTimer: 0
    level: 5
    armorClass: 12
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
  - type: CFCombatOptions
  - type: CFActionPool
";

    [Test]
    public async Task TheHoleStaysOpenWhileAPlayerIsNear()
    {
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
            job = SEntMan.System<CFPlanetSystem>().Generate(SProtoMan.Index(Meadow), 2, 4, 1, CellarVillage));
        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The village finished building.");
        var planet = (await job)!.Value;
        var maps = SEntMan.System<SharedMapSystem>();
        var xforms = SEntMan.System<SharedTransformSystem>();
        Vector2i hole = default;
        Vector2i climb = default;
        EntityUid hero = default;

        await Server.WaitPost(() =>
        {
            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            var stair = FindStair(basement);
            var xform = SEntMan.GetComponent<TransformComponent>(stair);
            var grid = xform.GridUid!.Value;
            hole = maps.CoordinatesToTile(grid, SEntMan.GetComponent<MapGridComponent>(grid), xform.Coordinates);
            climb = CFSiteTiles.Cardinal.First(c => xform.LocalRotation.ToWorldVec()
                .EqualsApprox(CFHouseShaper.Turn(-c).ToWorldVec(), 0.01));

            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(planet.Map, ground, hole + climb));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() => AssertOpen(planet.Map, hole, "with a player beside it"));

        // Far off, so the biome lets the chunk go, and back, so it loads it again.
        await Server.WaitPost(() =>
            xforms.SetCoordinates(hero, new EntityCoordinates(planet.Map, new Vector2(hole.X + 400, hole.Y + 0.5f))));
        await Pair.RunTicksSync(120);
        await Server.WaitPost(() =>
        {
            var ground = SEntMan.GetComponent<MapGridComponent>(planet.Map);
            xforms.SetCoordinates(hero, maps.GridTileToLocal(planet.Map, ground, hole + climb));
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() => AssertOpen(planet.Map, hole, "after its chunk was unloaded and loaded again"));
    }

    /// <summary>
    /// The basement level is dug out of earth that nothing breaks: beside a cellar's outer wall, where a player stands
    /// near, lies earth floor under an indestructible earth wall, which Strikes, a pick, a spell and a forced break all
    /// leave standing. There is no void on the level.
    /// </summary>
    [Test]
    public async Task TheBasementSitsInUnbreakableEarth()
    {
        var planet = await BuildCellarVillage();
        var (basement, wall, outside, digger) = await StandByACellarWall(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFVoidComponent>(basement), Is.False, "There is no void round a basement.");
            var earth = EarthAt(basement, outside);
            Assert.That(earth, Is.Not.Null, $"An earth wall stands behind the cellar wall, at {outside}.");

            var strikes = SEntMan.System<CFStrikeSystem>();
            var pick = SEntMan.SpawnAtPosition("CFPick", SEntMan.GetComponent<TransformComponent>(digger).Coordinates);
            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(pick, out var pickStats), "A pick has Strike stats.");
            for (var i = 0; i < 20; i++)
            {
                strikes.PerformStrike(digger, earth!.Value, strikes.UnarmedStats(digger), digger, melee: true, countMap: false, fixedMap: 0);
                strikes.PerformStrike(digger, earth.Value, pickStats, pick, melee: true, countMap: false, fixedMap: 0);
                SEntMan.System<CFToolWorkSystem>().TryWork(digger, pick, earth.Value);
                SEntMan.System<CFEffectSystem>().DealDamage(digger, earth.Value, 500, "Fire", critical: true);
            }

            SEntMan.System<CFObjectBreakSystem>().Break(digger, earth!.Value);
            Assert.That(SEntMan.Deleted(earth.Value) || SEntMan.IsQueuedForDeletion(earth.Value), Is.False,
                "Nothing breaks the earth wall.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(earth.Value).Anchored, "The earth wall stays where it is.");
            Assert.That(SEntMan.HasComponent<CFIndestructibleComponent>(earth.Value), "The earth wall says it cannot be broken.");
            Assert.That(SEntMan.Deleted(wall), Is.False, "The cellar wall beside it was not touched.");
        });
    }

    /// <summary>A cellar wall that is broken shows earth behind it, never empty space.</summary>
    [Test]
    public async Task BrokenCellarWallsShowEarth()
    {
        var planet = await BuildCellarVillage();
        var (basement, wall, outside, _) = await StandByACellarWall(planet);

        await Server.WaitPost(() => SEntMan.DeleteEntity(wall));
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(EarthAt(basement, outside), Is.Not.Null, $"Earth stands behind the broken cellar wall, at {outside}.");
            var maps = SEntMan.System<SharedMapSystem>();
            var ground = SEntMan.GetComponent<MapGridComponent>(basement);
            var tile = maps.GetTileRef(basement, ground, maps.TileIndicesFor(basement, ground,
                new MapCoordinates(new Vector2(outside.X + 0.5f, outside.Y + 0.5f), SEntMan.GetComponent<TransformComponent>(basement).MapID)));
            Assert.That(tile.Tile.IsEmpty, Is.False, "The ground behind it is earth, not empty.");
            Assert.That(Server.ResolveDependency<ITileDefinitionManager>()[tile.Tile.TypeId].ID, Is.EqualTo("CFFloorDirt"), "The earth's floor is dirt.");
        });
    }

    /// <summary>
    /// A player in a cellar who only keeps walking comes out on the planet's ground, by the cellar's own stair and by a
    /// ladder at the same hole. At the top of the ladder they used to hang over the hole for good.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WalkingOnLeadsOutOfTheCellar(bool ladder)
    {
        var planet = await BuildCellarVillage();
        var maps = SEntMan.System<SharedMapSystem>();
        var xforms = SEntMan.System<SharedTransformSystem>();
        EntityUid hero = default;
        Vector2i climb = default;
        Vector2 hole = default;
        await Server.WaitPost(() =>
        {
            // Nobody is to be in the way.
            var mobs = SEntMan.AllEntityQueryEnumerator<MobStateComponent>();
            while (mobs.MoveNext(out var mob, out _))
            {
                SEntMan.QueueDeleteEntity(mob);
            }

            var basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            var stair = FindStair(basement);
            var xform = SEntMan.GetComponent<TransformComponent>(stair);
            var gridUid = xform.GridUid!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            var tile = maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
            hole = xforms.GetWorldPosition(stair);
            climb = CFSiteTiles.Cardinal.First(c => xform.LocalRotation.ToWorldVec()
                .EqualsApprox(CFHouseShaper.Turn(-c).ToWorldVec(), 0.01));

            if (ladder)
            {
                var rotation = xform.LocalRotation;
                SEntMan.DeleteEntity(stair);
                SEntMan.SpawnAtPosition("CFWallStonebrickOld", maps.GridTileToLocal(gridUid, grid, tile + climb));
                xforms.SetLocalRotation(SEntMan.SpawnAtPosition("CFWoodenLadder", maps.GridTileToLocal(gridUid, grid, tile)), rotation);
            }

            hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(gridUid, grid, tile - climb));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(60);

        var key = climb.X > 0 ? EngineKeyFunctions.MoveRight : climb.X < 0 ? EngineKeyFunctions.MoveLeft
            : climb.Y > 0 ? EngineKeyFunctions.MoveUp : EngineKeyFunctions.MoveDown;
        await Client.WaitPost(() =>
        {
            var timing = Client.ResolveDependency<IGameTiming>();
            var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                Client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(key)) { State = BoundKeyState.Down };
            CEntMan.System<InputSystem>().HandleInputCommand(Client.Session, key, message);
        });

        var there = false;
        var where = "";
        for (var tick = 0; tick < 300 && !there; tick++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var xform = SEntMan.GetComponent<TransformComponent>(hero);
                var off = xforms.GetWorldPosition(xform) - hole;
                there = xform.MapUid == planet.Map && Vector2.Dot(off, climb) > 0.7f;
                where = $"{off} from the hole, climbing {climb}, on the ground's map: {xform.MapUid == planet.Map}, " +
                        $"height {SEntMan.GetComponent<CFZPhysicsComponent>(hero).LocalPosition:F2}";
            });
        }

        Assert.That(there, $"Out of the cellar and onto the ground: {where}");
    }

    private async Task<CFPlanet> BuildCellarVillage()
    {
        Task<CFPlanet?> job = default!;
        await Server.WaitPost(() =>
            job = SEntMan.System<CFPlanetSystem>().Generate(SProtoMan.Index(Meadow), 2, 4, 1, CellarVillage));
        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The village finished building.");
        var planet = await job;
        Assert.That(planet, Is.Not.Null, "The village built.");
        return planet!.Value;
    }

    /// <summary>
    /// Finds a cellar's outer wall on the basement level, with the world tile just outside it where the cellar's grid
    /// has no tile, and puts a player beside it so the level's ground loads there.
    /// </summary>
    private async Task<(EntityUid Basement, EntityUid Wall, Vector2i Outside, EntityUid Digger)> StandByACellarWall(CFPlanet planet)
    {
        EntityUid basement = default;
        EntityUid wall = default;
        Vector2i outside = default;
        EntityUid digger = default;

        await Server.WaitPost(() =>
        {
            basement = SEntMan.GetComponent<CFZMapNetworkComponent>(planet.Network!.Value).ZLevels[-1];
            var maps = SEntMan.System<SharedMapSystem>();
            var xforms = SEntMan.System<SharedTransformSystem>();
            var found = false;
            var query = SEntMan.AllEntityQueryEnumerator<WallComponent, TransformComponent>();
            while (!found && query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid != basement || xform.GridUid is not { } gridUid || gridUid == basement || !xform.Anchored)
                    continue;

                var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
                var tile = maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
                foreach (var step in CFSiteTiles.Cardinal)
                {
                    var next = tile + step;
                    var inside = tile - step;
                    if (!maps.GetTileRef(gridUid, grid, next).Tile.IsEmpty
                        || maps.GetTileRef(gridUid, grid, inside).Tile.IsEmpty
                        || maps.GetAnchoredEntities(gridUid, grid, inside).Any(e => SEntMan.HasComponent<WallComponent>(e)))
                    {
                        continue;
                    }

                    wall = uid;
                    var world = maps.GridTileToWorldPos(gridUid, grid, next);
                    outside = new Vector2i((int) MathF.Floor(world.X), (int) MathF.Floor(world.Y));
                    digger = SEntMan.SpawnAtPosition("CFBasementTestDigger", maps.GridTileToLocal(gridUid, grid, inside));
                    found = true;
                    break;
                }
            }

            Assert.That(found, "A cellar on the basement level has an outer wall with a room behind it.");
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, digger);
        });

        await Pair.RunTicksSync(60);
        return (basement, wall, outside, digger);
    }

    /// <summary>The earth wall anchored at a world tile of the basement level, if any.</summary>
    private EntityUid? EarthAt(EntityUid basement, Vector2i world)
    {
        if (!SEntMan.TryGetComponent(basement, out MapGridComponent ground))
            return null;

        var maps = SEntMan.System<SharedMapSystem>();
        var mapId = SEntMan.GetComponent<TransformComponent>(basement).MapID;
        var index = maps.TileIndicesFor(basement, ground, new MapCoordinates(new Vector2(world.X + 0.5f, world.Y + 0.5f), mapId));
        foreach (var uid in maps.GetAnchoredEntities(basement, ground, index))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == Earth.Id)
                return uid;
        }

        return null;
    }

    private void AssertOpen(EntityUid map, Vector2i hole, string when)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var ground = SEntMan.GetComponent<MapGridComponent>(map);
        Assert.That(maps.GetTileRef(map, ground, hole).Tile.IsEmpty, $"The hole at {hole} stays open {when}.");
    }

    private EntityUid FindStair(EntityUid map)
    {
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapUid == map && meta.EntityPrototype?.ID == BasementStairs.Id)
                return uid;
        }

        Assert.Fail("A stair climbs out of the basement.");
        return default;
    }
}
