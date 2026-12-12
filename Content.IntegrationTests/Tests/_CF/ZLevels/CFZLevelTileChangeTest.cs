using Content.IntegrationTests.Fixtures;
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

    [Test]
    public async Task ATileChangeOnAGridWhoseMapIsDeletedIsIgnored()
    {
        Entity<MapGridComponent> grid = default;
        await Server.WaitPost(() =>
        {
            grid = MakeGrid(out _, out var map);
            SEntMan.DeleteEntity(map);
        });

        await Raise(grid);
    }
}
