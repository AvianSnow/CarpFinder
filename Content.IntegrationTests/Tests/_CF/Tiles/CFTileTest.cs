using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Content.Shared.Tiles;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Tiles;

/// <summary>
/// CarpFinder's tiles: every CF tile's textures are where it says they are, and wooden floors go on the plank
/// subfloor, which is laid on a foundation, as stock's plating goes on a lattice.
/// </summary>
[TestFixture]
public sealed class CFTileTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Foundation = "CFFloorFoundation";
    private const string Planks = "CFFloorPlanks";
    private const string Oak = "CFFloorOakWoodPlanks";

    /// <summary>
    /// The art of every CF tile, its edges and its lip exist. A texture moved without its prototype following,
    /// as the roof tiles' did, fails here and not first on a player's screen.
    /// </summary>
    [Test]
    public async Task EveryCFTileTextureExists()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            Assert.Multiple(() =>
            {
                foreach (var def in tiles.Cast<ContentTileDefinition>().Where(t => t.ID.StartsWith("CF")))
                {
                    if (def.Sprite is { } sprite)
                        Assert.That(resources.ContentFileExists(sprite), $"{def.ID}'s sprite {sprite} exists.");

                    foreach (var (way, edge) in def.EdgeSprites)
                    {
                        Assert.That(resources.ContentFileExists(edge), $"{def.ID}'s {way} edge {edge} exists.");
                    }

                    Assert.That(resources.ContentFileExists(def.VolumeSprite), $"{def.ID}'s lip {def.VolumeSprite} exists.");
                }
            });
        });
    }

    /// <summary>Every wooden floor stands on the plank subfloor, and the plank subfloor on a foundation.</summary>
    [Test]
    public async Task WoodenFloorsStandOnPlanks()
    {
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var wooden = tiles.Cast<ContentTileDefinition>()
                .Where(t => t.ID.StartsWith("CFFloor") && t.ID.Contains("WoodPlanks"))
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(wooden, Has.Count.GreaterThan(40), "The wooden floors are found.");
                foreach (var floor in wooden)
                {
                    Assert.That(floor.BaseTurf, Is.EqualTo(Planks), $"{floor.ID} is laid on planks.");
                }

                var planks = (ContentTileDefinition) tiles[Planks];
                Assert.That(planks.BaseTurf, Is.EqualTo(Foundation), "Planks are laid on a foundation.");
                Assert.That(planks.IsSubFloor, "Planks are a subfloor.");
            });
        });
    }

    /// <summary>
    /// A plank used on a foundation lays planks; an oak floor tile will not go on a foundation, and goes on planks.
    /// Prying the oak floor leaves planks, and prying those gives a plank back and leaves the foundation.
    /// </summary>
    [Test]
    public async Task PlanksAreLaidUnderAWoodenFloorAndPriedBackOut()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        var at = map.Origin + new Vector2i(1, 0);
        var maps = SEntMan.System<SharedMapSystem>();
        var tileSystem = SEntMan.System<TileSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        EntityUid user = default;
        Entity<MapGridComponent> grid = default;

        string TileAt() => tiles[maps.GetTileRef(grid, grid.Comp, at).Tile.TypeId].ID;

        void Use(EntProtoId item)
        {
            var used = SEntMan.SpawnAtPosition(item, map.Local(0, 0));
            var ev = new AfterInteractEvent(user, used, null, maps.GridTileToLocal(grid, grid.Comp, at), true);
            SEntMan.EventBus.RaiseLocalEvent(used, ev);
        }

        await Server.WaitPost(() =>
        {
            grid = (map.Grid, SEntMan.GetComponent<MapGridComponent>(map.Grid));
            maps.SetTile(grid, grid.Comp, at, new Tile(tiles[Foundation].TileId));
            user = SEntMan.SpawnAtPosition("MobHuman", map.Local(0, 0));
        });

        await Server.WaitAssertion(() =>
        {
            Use("CFFloorTileOakWoodplanks");
            Assert.That(TileAt(), Is.EqualTo(Foundation), "An oak floor tile will not go straight on a foundation.");

            Use("CFWoodenPlanks1");
            Assert.That(TileAt(), Is.EqualTo(Planks), "A plank on a foundation lays planks.");

            Use("CFFloorTileOakWoodplanks");
            Assert.That(TileAt(), Is.EqualTo(Oak), "An oak floor tile goes on planks.");
        });

        await Server.WaitPost(() => tileSystem.DeconstructTile(maps.GetTileRef(grid, grid.Comp, at)));
        await Server.WaitAssertion(() => Assert.That(TileAt(), Is.EqualTo(Planks), "Prying the oak floor leaves planks."));

        var before = 0;
        await Server.WaitPost(() =>
        {
            before = Planked();
            tileSystem.DeconstructTile(maps.GetTileRef(grid, grid.Comp, at));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(TileAt(), Is.EqualTo(Foundation), "Prying the planks leaves the foundation.");
            Assert.That(Planked(), Is.EqualTo(before + 1), "Prying the planks gives a plank back.");
        });

        int Planked()
        {
            var count = 0;
            var query = SEntMan.AllEntityQueryEnumerator<StackComponent>();
            while (query.MoveNext(out _, out var stack))
            {
                if (stack.StackTypeId.Id == "CFWoodenPlanks")
                    count++;
            }

            return count;
        }
    }
}
