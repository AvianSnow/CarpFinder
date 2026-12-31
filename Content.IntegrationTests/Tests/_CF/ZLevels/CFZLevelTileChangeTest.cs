using Content.Shared.CF.Adventure;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// Stock's dungeon job keeps writing tiles to a planet grid while the planet is being deleted, so the z-level handlers
/// of <c>TileChangedEvent</c> must ignore a grid or map that is gone.
/// </summary>
[TestFixture]
public sealed class CFZLevelTileChangeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private Task Raise(Entity<MapGridComponent> grid)
    {
        return Server.WaitPost(() =>
        {
            var changes = new[]
            {
                new TileChangedEntry(Tile.Empty, new Tile(1), Vector2i.Zero, Vector2i.Zero),
            };
            var ev = new TileChangedEvent(grid, changes);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        });
    }

    private Entity<MapGridComponent> MakeGrid(out MapId mapId, out EntityUid map)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        map = maps.CreateMap(out mapId);
        var grid = maps.CreateGridEntity(mapId);
        maps.SetTile(grid, grid, Vector2i.Zero, new Tile(1));
        return grid;
    }

    [Test]
    public async Task ATileChangeOnADeletedGridIsIgnored()
    {
        Entity<MapGridComponent> grid = default;
        await Server.WaitPost(() =>
        {
            grid = MakeGrid(out _, out _);
            SEntMan.DeleteEntity(grid);
        });

        await Raise(grid);
    }

    /// <summary>
    /// A grid that is still there, on a level whose level below is being deleted: the roof handler skips that lower
    /// level. Deleting a map flags it terminating and takes it out of its network in the same breath, so the test flags
    /// it by hand to reach the moment in between, as stock's dungeon job does when it writes a tile then. Deleting the
    /// map outright would only repeat the test above, because a deleted map deletes its grids.
    /// </summary>
    [Test]
    public async Task ATileChangeOverALevelBeingDeletedLeavesItAlone()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var levels = SEntMan.System<CFZLevelsSystem>();
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var keep = new Vector2i(8, 8);

            var low = maps.CreateMap(out var lowId);
            var high = maps.CreateMap(out var highId);
            var below = maps.CreateGridEntity(lowId);
            SEntMan.EnsureComponent<CFAnchoredGridComponent>(below);
            maps.SetTile(below, keep, plating);
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { [low] = 0, [high] = 1 }));

            var above = maps.CreateGridEntity(highId);
            SEntMan.EnsureComponent<CFAnchoredGridComponent>(above);
            maps.SetTile(above, keep, plating);

            // The tiles below are laid first, so the lower grid's bounds reach them.
            var before = new Vector2i(1, 0);
            var during = new Vector2i(3, 0);
            maps.SetTile(below, before, plating);
            maps.SetTile(below, during, plating);
            maps.SetTile(above, before, plating);
            Assert.That(Rooved(below, before), "While the level below stands, the floor above roofs it.");

            var meta = SEntMan.GetComponent<MetaDataComponent>(low);
            var stage = typeof(MetaDataComponent).GetProperty(nameof(MetaDataComponent.EntityLifeStage))!;
            var was = meta.EntityLifeStage;
            stage.SetValue(meta, EntityLifeStage.Terminating);
            try
            {
                maps.SetTile(above, during, plating);
                Assert.That(Rooved(below, during), Is.False, "A level being deleted is left alone.");
            }
            finally
            {
                stage.SetValue(meta, was);
            }
        });
    }

    private bool Rooved(Entity<MapGridComponent> grid, Vector2i index)
    {
        return SEntMan.TryGetComponent<RoofComponent>(grid, out var roof) &&
               SEntMan.System<SharedRoofSystem>().IsRooved((grid, grid.Comp, roof), index);
    }
}
