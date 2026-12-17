using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Shared.CF.Airship;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CCVar;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// The helm's Land and Take off: an airship arrives over a voyage world free to fly, lands on the ground in one go
/// and takes off above the hills and trees, and is refused a landing over a hole, a wall or a way down.
/// </summary>
[TestFixture]
public sealed class CFAirshipLandingTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task AShipArrivesFreeToFlyLandsAndTakesOff()
    {
        await QuickJumps();
        var (navigator, airship) = await LoadAirship();

        await Server.WaitPost(() =>
        {
            var message = new CFAirshipNavigatorPickMessage("MeadowWarren") { Actor = navigator };
            SEntMan.EventBus.RaiseLocalEvent(navigator, message);
        });
        await TickUntil(() => SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage == CFVoyage.Landed, 600);

        EntityUid top = default;
        EntityUid surface = default;
        var cruising = 0;
        var surfaceDepth = 0;
        await Server.WaitAssertion(() =>
        {
            top = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet!.Value;
            var planet = SEntMan.GetComponent<CFPlanetBelowComponent>(top);
            surface = planet.SurfaceMap!.Value;
            cruising = CFPlanetBelowSystem.GridLevels(planet) + 1;
            surfaceDepth = planet.SurfaceDepth;

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(top),
                    "The airship arrives in the open sky over the world.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(airship).BodyType, Is.EqualTo(BodyType.Dynamic),
                    "It can be flown there.");
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(airship).Enabled, "Its helm answers.");
                Assert.That(SEntMan.System<CFAirshipHelmSystem>().IsLanded(top), Is.False);
            });
        });

        // The ground under the landing is laid region by region: wait for it, and for stock's cooldown.
        var helm = SEntMan.System<CFAirshipHelmSystem>();
        await TickUntil(() => !SEntMan.HasComponent<FTLComponent>(airship) &&
            helm.ClimbRefusal(Grid(airship), top, helm.GroundOffset(top) ?? -1) == null, 600);

        await Server.WaitAssertion(() =>
        {
            Assert.That(helm.GroundOffset(top), Is.EqualTo(surfaceDepth),
                "The ground is the world's surface, all the levels down.");
            Assert.That(helm.TryLand(navigator, null, out var why), $"The helm lands the ship: {why}");
            Assert.That(helm.TryLand(navigator, null, out _), Is.False, "One climb at a time.");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(surface),
                    "The ship came down all the way in one go.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(airship).BodyType, Is.EqualTo(BodyType.Static),
                    "It is set down on the ground.");
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(airship).Enabled, "The helm answers again.");
                Assert.That(SEntMan.HasComponent<CFAirshipClimbComponent>(airship), Is.False);
            });

            Assert.That(helm.TryLand(navigator, null, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.Landed));
            Assert.That(helm.TryTakeOff(navigator, null, out why), $"The helm takes off: {why}");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var levels = SEntMan.System<CFZLevelsSystem>();
            var at = SEntMan.GetComponent<TransformComponent>(airship).MapUid!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(levels.TryMapOffset(surface, cruising, out var above) && above.Owner == at,
                    $"It rose {cruising} levels, above every hill and tree.");
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(airship).BodyType, Is.EqualTo(BodyType.Dynamic),
                    "Off the ground it flies again.");
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(airship).Enabled);
            });

            Assert.That(helm.TryTakeOff(navigator, null, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NotLanded));
        });
    }

    [Test]
    public async Task TheShipWillNotSinkOutsideTheWorld()
    {
        await QuickJumps();
        var (navigator, airship) = await LoadAirship();

        await Server.WaitPost(() =>
        {
            var message = new CFAirshipNavigatorPickMessage("Wolfwood") { Actor = navigator };
            SEntMan.EventBus.RaiseLocalEvent(navigator, message);
        });
        await TickUntil(() => SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage == CFVoyage.Landed, 600);

        var helm = SEntMan.System<CFAirshipHelmSystem>();
        await Server.WaitAssertion(() =>
        {
            var top = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Planet!.Value;
            var bounds = SEntMan.GetComponent<CFPlanetBelowComponent>(top).Bounds!.Value;
            var xform = SEntMan.System<SharedTransformSystem>();

            Assert.That(helm.ClimbRefusal(Grid(airship), top, -1), Is.Not.EqualTo(CFAirshipHelmSystem.OutsideWorld),
                "Over the landing the ship may sink.");

            xform.SetWorldPosition(airship, new Vector2(bounds.Right + 50, (bounds.Bottom + bounds.Top) / 2f));
            Assert.That(helm.ClimbRefusal(Grid(airship), top, -1), Is.EqualTo("cf-airship-outside-world"));
        });
    }

    [Test]
    public async Task LandingIsRefusedOverAHoleAWallOrAWayDown()
    {
        var (navigator, airship) = await LoadAirship();
        var helm = SEntMan.System<CFAirshipHelmSystem>();

        EntityUid ground = default;
        var under = new List<Vector2i>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(helm.TryLand(navigator, null, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.NoGround), "With no levels there is no ground below.");

            // Ground a level below the ship, as a planet's: a map that is its own grid.
            var maps = SEntMan.System<SharedMapSystem>();
            var levels = SEntMan.System<CFZLevelsSystem>();
            var sky = SEntMan.GetComponent<TransformComponent>(airship).MapUid!.Value;
            ground = maps.CreateMap(out _);
            SEntMan.EnsureComponent<MapGridComponent>(ground);
            SEntMan.EnsureComponent<CFPlanetGroundComponent>(ground);
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { [ground] = 0, [sky] = 1 }));

            Assert.That(helm.TryLand(navigator, null, out why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.GroundMissing), "Nothing is laid on the ground yet.");

            // Ground under the hull and round it, but for one hole.
            var grid = SEntMan.GetComponent<MapGridComponent>(ground);
            var bounds = SEntMan.System<SharedTransformSystem>().GetWorldMatrix(airship)
                .TransformBox(SEntMan.GetComponent<MapGridComponent>(airship).LocalAABB).Enlarged(2f);
            var dirt = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["CFFloorDirt"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = (int) MathF.Floor(bounds.Left); x <= (int) MathF.Ceiling(bounds.Right); x++)
            {
                for (var y = (int) MathF.Floor(bounds.Bottom); y <= (int) MathF.Ceiling(bounds.Top); y++)
                {
                    tiles.Add((new Vector2i(x, y), dirt));
                }
            }

            maps.SetTiles(ground, grid, tiles);

            var hull = SEntMan.GetComponent<MapGridComponent>(airship);
            var hullTiles = maps.GetAllTiles(airship, hull);
            while (hullTiles.MoveNext(out var tile))
            {
                under.Add(maps.WorldToTile(ground, grid, maps.GridTileToWorldPos(airship, hull, tile!.Value.GridIndices)));
            }

            maps.SetTile(ground, grid, under[0], Tile.Empty);
            Assert.That(helm.TryLand(navigator, null, out why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.GroundMissing), "A hole under the hull is no place to land.");
            Assert.That(helm.TryBegin(navigator, null, false, out why), Is.False, "Nor can the arrow sink onto it.");
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.GroundMissing));
            maps.SetTile(ground, grid, under[0], dirt);
        });

        EntityUid wall = default;
        await Server.WaitAssertion(() =>
        {
            wall = SEntMan.SpawnAtPosition("WallSolid", Centre(ground, under[^1]));
            Assert.That(SEntMan.GetComponent<TransformComponent>(wall).Anchored, "The wall stands on the ground.");
            Assert.That(helm.TryLand(navigator, null, out var why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.BlockedDown), "A wall under the hull is in the way.");
            SEntMan.DeleteEntity(wall);

            var stairs = SEntMan.SpawnAtPosition("CFZLevelStairsStone", Centre(ground, under[^1]));
            Assert.That(SEntMan.GetComponent<TransformComponent>(stairs).Anchored, "The stairs stand on the ground.");
            Assert.That(helm.TryLand(navigator, null, out why), Is.False, "Stone stairs are solid: the hull would cover them.");
            SEntMan.DeleteEntity(stairs);

            // A ladder is no body at all, and still a way down the hull must not cover.
            var ladder = SEntMan.SpawnAtPosition("CFWoodenLadder", Centre(ground, under[^1]));
            Assert.That(SEntMan.GetComponent<TransformComponent>(ladder).Anchored, "The ladder stands on the ground.");
            Assert.That(helm.TryLand(navigator, null, out why), Is.False);
            Assert.That(why, Is.EqualTo(CFAirshipHelmSystem.WayDown), "The hull would cover the ladder.");
            SEntMan.DeleteEntity(ladder);

            Assert.That(helm.TryLand(navigator, null, out why), $"Clear ground: the ship lands. {why}");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.EqualTo(ground));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(airship).BodyType, Is.EqualTo(BodyType.Static));

            // Ground that is no planet's: the ship rises one level.
            Assert.That(helm.TryTakeOff(navigator, null, out var why), $"It takes off again: {why}");
        });
        await Pair.RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(airship).MapUid, Is.Not.EqualTo(ground));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(airship).BodyType, Is.EqualTo(BodyType.Dynamic));
        });
    }

    private Entity<MapGridComponent> Grid(EntityUid ship)
    {
        return (ship, SEntMan.GetComponent<MapGridComponent>(ship));
    }

    private EntityCoordinates Centre(EntityUid ground, Vector2i tile)
    {
        return new EntityCoordinates(ground, tile + new Vector2(0.5f, 0.5f));
    }

    /// <summary>Stock jumps take half a minute and then cool down for a minute; a test has no time for that.</summary>
    private async Task QuickJumps()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.FTLStartupTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLTravelTime, 1f);
            Server.CfgMan.SetCVar(CCVars.FTLArrivalTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLCooldown, 0.5f);
        });
    }

    /// <summary>Loads the test airship on a new map. Returns its navigator, which stands in for the helm, and its grid.</summary>
    private async Task<(EntityUid Navigator, EntityUid Airship)> LoadAirship()
    {
        EntityUid navigator = default;
        EntityUid airship = default;

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var grid), $"Failed to load {Ship}");
            airship = grid!.Value;

            var query = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == airship)
                    navigator = uid;
            }

            Assert.That(navigator, Is.Not.EqualTo(EntityUid.Invalid), "The test airship has a navigator.");
        });

        await Pair.RunTicksSync(5);
        return (navigator, airship);
    }

    /// <summary>Runs ticks 5 at a time until <paramref name="done"/>, at most <paramref name="rounds"/> times.</summary>
    private async Task TickUntil(System.Func<bool> done, int rounds)
    {
        for (var i = 0; i < rounds; i++)
        {
            var finished = false;
            await Server.WaitPost(() => finished = done());
            if (finished)
                return;

            await Pair.RunTicksSync(5);
        }
    }
}
