using System.Numerics;
using Content.Client.Resources;
using Content.Shared.CF.Adventure;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Adventure;

/// <summary>
/// Draws a climbing airship's floor scaled about its middle, over the real one and under everything standing on it.
/// The engine draws a grid's floor at its own size and nothing outside RobustToolbox can change that, so this draws a
/// copy from each tile's own sprite, with the edge pieces the engine draws round each tile (<see cref="CFAirshipFloorTiles"/>).
/// Drawn larger, the copy covers the real floor and its border; drawn smaller (a ship shrinking in place as it sinks),
/// the real floor and the ring of edge pieces round it are first painted over with what lies under them, from
/// <see cref="CFAirshipClimbCaptureOverlay"/>. Tile rotation and mirroring are left out: a climb lasts three seconds.
/// </summary>
public sealed partial class CFAirshipClimbFloorOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> StencilMask = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilClear = "StencilClear";
    private static readonly ProtoId<ShaderPrototype> CoverShader = "CFStencilEqualDrawUnshaded";

    private readonly SharedTransformSystem _transform;
    private readonly SharedMapSystem _maps;
    private readonly CFAirshipClimbVisualsSystem _visuals;
    private readonly CFAirshipClimbCaptureOverlay _capture;

    // Reused each frame, so a climb allocates nothing but the lookups' closures.
    private readonly List<Vector2i> _floor = new();
    private readonly HashSet<Vector2i> _cells = new();
    private readonly List<CFAirshipFloorTiles.EdgePiece> _pieces = new();
    private readonly Func<int, CFAirshipFloorTiles.TileEdgeInfo?> _info;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public CFAirshipClimbFloorOverlay(CFAirshipClimbCaptureOverlay capture)
    {
        IoCManager.InjectDependencies(this);
        _capture = capture;
        _transform = _entities.System<SharedTransformSystem>();
        _maps = _entities.System<SharedMapSystem>();
        _visuals = _entities.System<CFAirshipClimbVisualsSystem>();
        _info = EdgeInfo;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        CoverShrinkingFloors(args);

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
                handle.DrawTextureRectRegion(texture, Quad(tileRef.Value.GridIndices, size), null, region);
            }

            // The edge pieces go on top of every tile, as the engine draws them.
            var typeAt = TypeAt(ship, grid);
            CollectCells(ship, grid, typeAt);
            CFAirshipFloorTiles.Edges(_cells, typeAt, _info, _pieces);
            foreach (var piece in _pieces)
            {
                if (!_tiles[piece.TileType].EdgeSprites.TryGetValue(piece.Direction, out var edge))
                    continue;

                var quad = Quad(piece.Cell, size);
                var turned = new Box2Rotated(quad, CFAirshipFloorTiles.EdgeRotation(piece.Direction), quad.Center);
                handle.DrawTextureRect(_cache.GetTexture(edge), turned);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>
    /// Paints what lies under each ship shrinking in place over its real floor tiles and the ring of edge pieces round
    /// them, from the copy taken in this pass, so neither shows round the shrunken floor drawn on top. Unlit: the copy
    /// was lit already.
    /// </summary>
    private void CoverShrinkingFloors(in OverlayDrawArgs args)
    {
        if (!_capture.AnyShrinking(args.MapId) || !_capture.TryGetCopy(args.Viewport, args.MapId, out var copy))
            return;

        var handle = args.WorldHandle;
        var clear = _prototypes.Index(StencilClear).Instance();

        // Ambient occlusion, drawn earlier in this pass, leaves every floor tile in view set in the stencil, and a
        // level below may leave its own: cleared first, so only the ship's cells are painted over.
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(clear);
        handle.DrawRect(args.WorldBounds, Color.White);

        handle.UseShader(_prototypes.Index(StencilMask).Instance());
        var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var grid, out var xform))
        {
            if (xform.MapID != args.MapId || !_visuals.ShrinksInPlace(climb))
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(xform));
            CollectCells(ship, grid, TypeAt(ship, grid));
            foreach (var cell in _cells)
            {
                handle.DrawRect(Quad(cell, grid.TileSize), Color.White);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_prototypes.Index(CoverShader).Instance());
        handle.DrawTextureRect(copy, args.WorldBounds);

        // The stencil outlives this overlay: left set, the weather drawn later in the pass would count the ship's
        // floor as sheltered.
        handle.UseShader(clear);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }

    /// <summary>Fills <see cref="_cells"/> with the ship's floor tiles and the empty tiles round them.</summary>
    private void CollectCells(EntityUid ship, MapGridComponent grid, Func<Vector2i, int> typeAt)
    {
        _floor.Clear();
        var tiles = _maps.GetAllTiles(ship, grid);
        while (tiles.MoveNext(out var tileRef))
        {
            _floor.Add(tileRef.Value.GridIndices);
        }

        CFAirshipFloorTiles.Cells(_floor, typeAt, _cells);
    }

    private Func<Vector2i, int> TypeAt(EntityUid ship, MapGridComponent grid)
    {
        return at => _maps.TryGetTile(grid, at, out var tile) ? tile.TypeId : 0;
    }

    private CFAirshipFloorTiles.TileEdgeInfo? EdgeInfo(int type)
    {
        return _tiles.TryGetDefinition(type, out var def)
            ? new CFAirshipFloorTiles.TileEdgeInfo(def.EdgeSpritePriority, def.EdgeSprites.Count > 0)
            : null;
    }

    private static Box2 Quad(Vector2i indices, ushort size)
    {
        return new Box2(indices.X * size, indices.Y * size, (indices.X + 1) * size, (indices.Y + 1) * size);
    }
}
