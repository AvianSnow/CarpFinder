using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.GameTicking;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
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

    /// <summary>Whether the player's session has an eye on that map.</summary>
    private bool EyeOn(EntityUid map)
    {
        return Pair.Player!.ViewSubscriptions.Any(eye =>
            SEntMan.TryGetComponent(eye, out TransformComponent? xform) && xform.MapUid == map);
    }

    /// <summary>Whether the client has the server's entity, somewhere other than nullspace.</summary>
    private bool ClientSees(EntityUid serverUid)
    {
        var net = SEntMan.GetNetEntity(serverUid);
        return CEntMan.TryGetEntity(net, out var local) &&
               CEntMan.TryGetComponent(local, out TransformComponent? xform) &&
               xform.MapID != MapId.Nullspace;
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
            var grids = SEntMan.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (spot == null && grids.MoveNext(out var gridUid, out var grid, out var xform))
            {
                if (xform.MapUid != upper)
                    continue;

                var tiles = Maps.GetAllTiles(gridUid, grid);
                while (tiles.MoveNext(out var tile))
                {
                    var world = Maps.GridTileToWorldPos(gridUid, grid, tile.Value.GridIndices);
                    if (!Maps.GetTileRef(island, islandGrid, Maps.WorldToTile(island, islandGrid, world)).Tile.IsEmpty &&
                        !Maps.GetAnchoredEntities(gridUid, grid, tile.Value.GridIndices).Any())
                    {
                        spot = Maps.GridTileToLocal(gridUid, grid, tile.Value.GridIndices);
                        break;
                    }
                }
            }

            Assert.That(spot, Is.Not.Null, "The upper floor lies over the island somewhere.");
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
                if (!CEntMan.TryGetComponent(local, out SpriteComponent? sprite) || !sprite.Visible)
                    continue;

                if (!drawn.Contains(local))
                    notDrawn.Add($"{CEntMan.ToPrettyString(local)} (not in a sprite tree)");
            }

            Assert.That(notDrawn, Is.Empty, string.Join(", ", notDrawn.Take(10)));
        });
    }
}
