using System.Numerics;
using Content.Client.Resources;
using Content.Shared.CF.Adventure;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.CF.Adventure;

/// <summary>
/// Draws a climbing airship's floor scaled about its middle, over the real one and under everything standing on it.
/// The engine draws a grid's floor at its own size and nothing outside RobustToolbox can change that, so this draws a
/// copy from each tile's own sprite. The ship is never drawn smaller than itself, so the copy always covers the real
/// floor. Tile rotation, mirroring and edges are left out: a climb lasts three seconds.
/// </summary>
public sealed partial class CFAirshipClimbFloorOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly SharedTransformSystem _transform;
    private readonly SharedMapSystem _maps;
    private readonly CFAirshipClimbVisualsSystem _visuals;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public CFAirshipClimbFloorOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _maps = _entities.System<SharedMapSystem>();
        _visuals = _entities.System<CFAirshipClimbVisualsSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var grid, out var xform))
        {
            // Each level is drawn in a pass of its own: the ship is drawn in its own map's.
            if (xform.MapID != args.MapId)
                continue;

            var factor = _visuals.FactorOf(climb);
            if (factor == 1f)
                continue;

            var centre = grid.LocalAABB.Center;
            var scale = Matrix3x2.CreateTranslation(-centre)
                        * Matrix3x2.CreateScale(factor)
                        * Matrix3x2.CreateTranslation(centre);
            handle.SetTransform(scale * _transform.GetWorldMatrix(xform));

            var size = grid.TileSize;
            var tiles = _maps.GetAllTiles(ship, grid);
            while (tiles.MoveNext(out var tileRef))
            {
                var tile = tileRef.Value.Tile;
                if (tile.IsEmpty || _tiles[tile.TypeId] is not ContentTileDefinition { Sprite: { } path })
                    continue;

                var texture = _cache.GetTexture(path);
                var side = texture.Height;
                var region = new UIBox2(tile.Variant * side, 0, (tile.Variant + 1) * side, side);
                var indices = tileRef.Value.GridIndices;
                var quad = new Box2(indices.X * size, indices.Y * size, (indices.X + 1) * size, (indices.Y + 1) * size);
                handle.DrawTextureRectRegion(texture, quad, null, region);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
