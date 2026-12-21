using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.GameTicking;
using Content.Shared.CF;
using Content.Shared.CF.Lighting;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// A player sees the level below: the server keeps an eye on each level in view for the player's session, so what
/// stands on the level below is sent to the client. Levels here are maps holding a grid each, as the Sky Castle's are.
/// </summary>
[TestFixture]
[TestOf(typeof(CFZLevelsSystem))]
public sealed class CFZLevelViewTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Thing = "CFTrainingDummy";

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();

    /// <summary>A map with a square of floor round the middle, on a grid of its own.</summary>
    private (EntityUid Map, Entity<MapGridComponent> Grid) Level()
    {
        var map = Maps.CreateMap(out var id);
        var grid = Maps.CreateGridEntity(id);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -4; x <= 4; x++)
        {
            for (var y = -4; y <= 4; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        return (map, grid);
    }

    private void Combine(EntityUid low, EntityUid high)
    {
        var network = Levels.CreateMapNetwork();
        Assert.That(Levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { { low, 0 }, { high, 1 } }));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task LightNeedsAnOpeningOnEveryFloor(bool fromAbove)
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CFCVars.LightRules, true);
            var low = Level();
            var middle = Level();
            var high = Level();
            var network = Levels.CreateMapNetwork();
            Assert.That(Levels.TryAddMapsIntoNetwork(network,
                new Dictionary<EntityUid, int> { { low.Map, 0 }, { middle.Map, 1 }, { high.Map, 2 } }));
            foreach (var map in new[] { low.Map, middle.Map, high.Map })
                Maps.SetAmbientLight(SEntMan.GetComponent<MapComponent>(map).MapId, Color.Black);

            var light = SEntMan.System<CFLightSystem>();
            var source = fromAbove ? high : low;
            var destination = fromAbove ? low : high;
            var origin = new Vector2i(1, 1);
            var lamp = SEntMan.SpawnAttachedTo(null, Maps.GridTileToLocal(source.Grid, source.Grid.Comp, origin));
            var lights = SEntMan.System<Robust.Server.GameObjects.PointLightSystem>();
            var point = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 6f, point);
            lights.SetEnergy(lamp, 2f, point);
            lights.SetEnabled(lamp, true, point);
            var target = new MapCoordinates(1.5f, 1.5f, SEntMan.GetComponent<MapComponent>(destination.Map).MapId);
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Darkness));
            Maps.SetTile(high.Grid.Owner, high.Grid.Comp, origin, Tile.Empty);
            light.Forget();
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Darkness));
            Maps.SetTile(middle.Grid.Owner, middle.Grid.Comp, origin, Tile.Empty);
            light.Forget();
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Dim));

            var roofs = SEntMan.System<SharedRoofSystem>();
            var roof = SEntMan.EnsureComponent<RoofComponent>(low.Grid);
            roofs.SetRoof((low.Grid, low.Grid.Comp, roof), origin, true);
            light.Forget();
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Darkness), "A roof closes the opening from either side.");
            roofs.SetRoof((low.Grid, low.Grid.Comp, roof), origin, false);
            light.Forget();
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Dim));

            lights.SetRadius(lamp, 3f, point);
            light.Forget();
            Assert.That(light.LevelAt(target), Is.EqualTo(CFLightLevel.Darkness));
        });
    }

    /// <summary>Whether the player's session has an eye on that map.</summary>
    private bool EyeOn(EntityUid map)
    {
        return Pair.Player!.ViewSubscriptions.Any(eye =>
            SEntMan.TryGetComponent(eye, out TransformComponent xform) && xform.MapUid == map);
    }

    /// <summary>Whether something has a hard fixture, so a body cannot stand where it is.</summary>
    private bool Solid(EntityUid uid)
    {
        return SEntMan.TryGetComponent(uid, out Robust.Shared.Physics.FixturesComponent fixtures) &&
               fixtures.Fixtures.Values.Any(f => f.Hard);
    }

    /// <summary>Whether the client has the server's entity, somewhere other than nullspace.</summary>
    private bool ClientSees(EntityUid serverUid)
    {
        var net = SEntMan.GetNetEntity(serverUid);
        return CEntMan.TryGetEntity(net, out var local) &&
               CEntMan.TryGetComponent(local, out TransformComponent xform) &&
               xform.MapID != MapId.Nullspace;
    }

    [Test]
    public async Task OnlyNearbyTransitDecksGetAnEye()
    {
        // The integration pool turns spatial PVS off by default.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, true));
        EntityUid hero = default, near = default, far = default, cargo = default, remote = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low.Map, high.Map);
            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);

            (EntityUid Map, EntityUid Cargo) AddGap(float x)
            {
                var gap = Level();
                SEntMan.System<SharedTransformSystem>().SetWorldPosition(gap.Grid, new Vector2(x, 0));
                var transit = SEntMan.AddComponent<CFZTransitMapComponent>(gap.Map);
                transit.LowerMap = low.Map;
                transit.UpperMap = high.Map;
                transit.PrimaryGrid = gap.Grid;
                var crate = SEntMan.SpawnAtPosition(Thing, Maps.GridTileToLocal(gap.Grid, gap.Grid.Comp, Vector2i.Zero));
                return (gap.Map, crate);
            }

            (near, cargo) = AddGap(0);
            (far, remote) = AddGap(300);
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(near));
            Assert.That(EyeOn(far), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(ClientSees(cargo));
            Assert.That(ClientSees(remote), Is.False);
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(near));
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(near), Is.False);
            Assert.That(EyeOn(far), Is.False);
        });
    }

    [Test]
    public async Task ClimbingALevelKeepsTheLevelBelowInView()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) low = default, high = default;
        EntityUid hero = default, thing = default;

        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low.Map, high.Map);

            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFZLevelViewerComponent>(hero), "A player's body is a viewer.");
            Assert.That(EyeOn(high.Map), "Standing on the lower level, the player has an eye on the level above.");

            // Up a level, as stairs take a walker.
            Assert.That(Levels.TryMove(hero, 1), "The hero moves up a level.");
        });

        await Pair.RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(hero).MapUid, Is.EqualTo(high.Map));
            thing = SEntMan.SpawnAtPosition(Thing, Maps.GridTileToLocal(low.Grid, low.Grid.Comp, new Vector2i(1, 1)));
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(low.Map), "On the upper level the player has an eye on the level below.");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(ClientSees(thing), "What stands on the level below reaches the client.");
        });
    }

    /// <summary>The player's eye on that map, or null.</summary>
    private EntityUid? EyeFor(EntityUid map)
    {
        foreach (var eye in Pair.Player!.ViewSubscriptions)
        {
            if (SEntMan.TryGetComponent(eye, out TransformComponent xform) && xform.MapUid == map)
                return eye;
        }

        return null;
    }

    /// <summary>
    /// Changing level keeps every eye still wanted: the eye on the bottom level is the same one after a step down
    /// from the top, and only the level just left gets a new eye.
    /// </summary>
    [Test]
    public async Task ChangingLevelKeepsTheEyesItCanReuse()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) bottom = default, middle = default, top = default;
        EntityUid hero = default;
        EntityUid? bottomEye = null;

        await Server.WaitPost(() =>
        {
            bottom = Level();
            middle = Level();
            top = Level();
            var network = Levels.CreateMapNetwork();
            Assert.That(Levels.TryAddMapsIntoNetwork(network,
                new Dictionary<EntityUid, int> { { bottom.Map, 0 }, { middle.Map, 1 }, { top.Map, 2 } }));

            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(top.Grid, top.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            bottomEye = EyeFor(bottom.Map);
            Assert.That(bottomEye, Is.Not.Null, "From the top level the player has an eye on the bottom one.");
            Assert.That(EyeFor(top.Map), Is.Null, "No eye on the level the player stands on.");
            Assert.That(Levels.TryMove(hero, -1), "The hero moves down a level.");
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeFor(bottom.Map), Is.EqualTo(bottomEye), "The bottom level's eye is kept.");
            Assert.That(EyeFor(top.Map), Is.Not.Null, "The level just left now has an eye.");
            Assert.That(EyeFor(middle.Map), Is.Null, "No eye on the level the player stands on.");
        });
    }

    /// <summary>
    /// The client simulates only its own body: a crate dropped through a hole is never marked awake there, so the
    /// client's physics step never walks it.
    /// </summary>
    [Test]
    public async Task TheClientWakesNoBodyItDoesNotPredict()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) low = default, high = default;
        EntityUid crate = default;

        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low.Map, high.Map);
            var hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, new Vector2i(-2, -2)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            Maps.SetTile(high.Grid.Owner, high.Grid.Comp, new Vector2i(2, 2), Tile.Empty);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", Maps.GridTileToLocal(high.Grid, high.Grid.Comp, new Vector2i(2, 2)));
        });

        var everAwake = false;
        for (var t = 0; t < 60; t++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                if (CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var local) &&
                    CEntMan.HasComponent<CFZActiveComponent>(local.Value))
                    everAwake = true;
            });
        }

        Assert.That(everAwake, Is.False, "The server alone steps a body the client does not predict.");
    }

    /// <summary>
    /// The player's own body, resting and asleep on the client, wakes there when the server launches it, so its
    /// height is predicted again and not drawn from raw states.
    /// </summary>
    [Test]
    public async Task TheClientWakesItsOwnBodyWhenTheServerLaunchesIt()
    {
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low.Map, high.Map);
            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(150);

        EntityUid local = default;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(hero), out var found));
            local = found!.Value;
            Assert.That(CEntMan.HasComponent<CFZActiveComponent>(local), Is.False, "At rest the body sleeps.");
        });

        await Server.WaitPost(() => SEntMan.System<Content.Shared.CF.ZLevels.Core.EntitySystems.CFSharedZLevelsSystem>()
            .SetZVelocity(hero, 3f));

        var woke = false;
        for (var t = 0; t < 10 && !woke; t++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => woke = CEntMan.HasComponent<CFZActiveComponent>(local));
        }

        Assert.That(woke, "Launched by the server, the body is awake on the client again.");
    }

    /// <summary>
    /// With prediction off the client still steps no body it does not predict: a crate held in mid-air on the client
    /// stays where the server last put it.
    /// </summary>
    [Test]
    public async Task OutsidePredictionTheClientStepsNothing()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) low = default, high = default;
        EntityUid crate = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low.Map, high.Map);
            var hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, new Vector2i(-2, -2)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, new Vector2i(2, 2)));
        });

        await Pair.RunTicksSync(30);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var found));
            var local = found!.Value;
            var z = CEntMan.GetComponent<CFZPhysicsComponent>(local);
            z.LocalPosition = 0.5f;
            CEntMan.EnsureComponent<CFZActiveComponent>(local);
            var zLevels = CEntMan.System<Content.Shared.CF.ZLevels.Core.EntitySystems.CFSharedZLevelsSystem>();
            for (var i = 0; i < 10; i++)
            {
                zLevels.StepBodies(prediction: false, 1f / 30f);
            }

            Assert.That(z.LocalPosition, Is.EqualTo(0.5f), "The client did not move a body it does not predict.");
        });
    }

    /// <summary>
    /// The client draws another body's height eased, and only while it is off its floor: a crate that falls a level
    /// is marked on the client as it falls and unmarked once it has landed.
    /// </summary>
    [Test]
    public async Task TheClientDrawsAFallingBodyAndForgetsItOnceLanded()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) low = default, high = default;
        EntityUid crate = default;

        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low.Map, high.Map);

            var hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Grid, low.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitPost(() =>
        {
            Maps.SetTile(high.Grid.Owner, high.Grid.Comp, new Vector2i(2, 2), Tile.Empty);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", Maps.GridTileToLocal(high.Grid, high.Grid.Comp, new Vector2i(2, 2)));
        });

        var marked = false;
        for (var i = 0; i < 60 && !marked; i++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                if (CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var local))
                    marked |= CEntMan.HasComponent<Content.Client.CF.ZLevels.Core.CFZVisualHeightComponent>(local);
            });
        }

        await Pair.RunTicksSync(90);

        // A headless test client renders no frames, so half a second of them is run here: the drawn height eases
        // down to the floor, and a settled body is let go.
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 30; i++)
            {
                CEntMan.FrameUpdate(1f / 60f);
            }
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(crate).MapUid, Is.EqualTo(low.Map), "The crate fell.");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(marked, "While it fell the client drew its height.");
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var local));
            Assert.That(CEntMan.HasComponent<Content.Client.CF.ZLevels.Core.CFZVisualHeightComponent>(local!.Value), Is.False,
                "Landed, it is no longer visited every frame.");
        });
    }

    [Test]
    public async Task APlayerPutOnTheUpperLevelSeesTheLevelBelow()
    {
        (EntityUid Map, Entity<MapGridComponent> Grid) low = default, high = default;
        EntityUid thing = default;

        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low.Map, high.Map);

            thing = SEntMan.SpawnAtPosition(Thing, Maps.GridTileToLocal(low.Grid, low.Grid.Comp, new Vector2i(-1, 1)));
            var hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(high.Grid, high.Grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(low.Map), "The player has an eye on the level below.");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(ClientSees(thing), "What stands on the level below reaches the client.");
        });
    }

    /// <summary>
    /// On the round map: a player standing on the castle's upper floor is sent what stands on the island below,
    /// within a few tiles of them.
    /// </summary>
    [Test]
    public async Task OnTheCastleTheIslandBelowIsSent()
    {
        EntityUid island = default, upper = default;
        var near = new List<EntityUid>();

        await Server.WaitPost(() =>
        {
            var castle = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>("CFSkyCastle"));
            var loaded = SEntMan.System<GameTicker>().LoadGameMap(castle, out var mapId);
            Maps.InitializeMap(mapId);
            island = loaded.Single(g => SEntMan.HasComponent<BecomesStationComponent>(g));
        });

        await Pair.RunTicksSync(60);

        await Server.WaitPost(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var islandMap = SEntMan.GetComponent<TransformComponent>(island).MapUid!.Value;
            Assert.That(Levels.TryMapUp(islandMap, out var level1));
            upper = level1.Owner;

            // A floor tile of the upper level with island floor under it.
            var islandGrid = SEntMan.GetComponent<MapGridComponent>(island);
            EntityCoordinates? spot = null;
            int upperGrids = 0, upperTiles = 0, overIsland = 0;
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (spot == null && grids.MoveNext(out var gridUid, out var grid, out var xform))
            {
                if (xform.MapUid != upper)
                    continue;

                upperGrids++;
                var tiles = Maps.GetAllTiles(gridUid, grid);
                while (tiles.MoveNext(out var tile))
                {
                    upperTiles++;
                    var world = Maps.GridTileToWorldPos(gridUid, grid, tile.Value.GridIndices);
                    var under = !Maps.GetTileRef(island, islandGrid, Maps.WorldToTile(island, islandGrid, world)).Tile.IsEmpty;
                    if (under)
                        overIsland++;

                    // A roof or a carpet is anchored there too, and stops nobody: only something solid rules it out.
                    if (under && !Maps.GetAnchoredEntities(gridUid, grid, tile.Value.GridIndices).Any(Solid))
                    {
                        spot = Maps.GridTileToLocal(gridUid, grid, tile.Value.GridIndices);
                        break;
                    }
                }
            }

            Assert.That(spot, Is.Not.Null,
                $"The upper floor lies over the island somewhere: {upperGrids} grids, {upperTiles} tiles, {overIsland} over island floor.");
            var hero = SEntMan.SpawnAtPosition("MobHuman", spot!.Value);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);

            var at = xforms.GetWorldPosition(hero);
            var children = SEntMan.GetComponent<TransformComponent>(island).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if ((xforms.GetWorldPosition(child) - at).Length() < 6f)
                    near.Add(child);
            }

            Assert.That(near, Is.Not.Empty, "Things stand on the island near the hero.");
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            Assert.That(EyeOn(SEntMan.GetComponent<TransformComponent>(island).MapUid!.Value),
                "The player has an eye on the island's level.");
        });

        await Client.WaitAssertion(() =>
        {
            var missing = near.Where(e => !SEntMan.Deleted(e) && !ClientSees(e)).ToList();
            Assert.That(missing, Is.Empty,
                $"{missing.Count} of {near.Count} things on the island are not on the client: " +
                string.Join(", ", missing.Take(8).Select(e => SEntMan.ToPrettyString(e))));

            // What the renderer draws a level from: the sprite trees on that level's map. Everything on the island
            // with a visible sprite must be in them, or it is on the client and never drawn.
            var trees = CEntMan.System<SpriteTreeSystem>();
            var cXforms = CEntMan.System<SharedTransformSystem>();
            var drawn = new HashSet<EntityUid>();
            var islandMapId = CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(island))).MapID;
            foreach (var entry in trees.QueryAabb(islandMapId, Box2.CenteredAround(Vector2.Zero, new Vector2(400f))))
            {
                drawn.Add(entry.Uid);
            }

            var notDrawn = new List<string>();
            foreach (var uid in near)
            {
                var local = CEntMan.GetEntity(SEntMan.GetNetEntity(uid));
                // A hidden sprite, as a spawn point marker has, is never drawn on any level.
                if (!CEntMan.TryGetComponent(local, out SpriteComponent sprite) || !sprite.Visible)
                    continue;

                if (!drawn.Contains(local))
                    notDrawn.Add($"{CEntMan.ToPrettyString(local)} (not in a sprite tree)");
            }

            Assert.That(notDrawn, Is.Empty, string.Join(", ", notDrawn.Take(10)));
        });
    }
}
