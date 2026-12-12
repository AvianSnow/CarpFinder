using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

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
