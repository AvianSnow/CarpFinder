using Content.Shared.CF.Airship;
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

namespace Content.Client.CF.Airship;

/// <summary>
/// Draws the floor of a timed climb at the same vertical offset as the sprites aboard.
/// The capture overlay hides the original tiles underneath. A ship on its own transit
/// map uses the engine's normal floor pass and skips both overlays.
/// A ship's hull and rim move with its floor, so they are drawn here for as long.
/// </summary>
public sealed partial class CFAirshipClimbFloorOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> CoverShader = "CFAirshipCover";
    private static readonly ProtoId<ShaderPrototype> StencilMask = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilClear = "StencilClear";
    private static readonly ProtoId<ShaderPrototype> StencilDraw = "StencilDraw";

    private readonly SharedTransformSystem _transform;
    private readonly SharedMapSystem _maps;
    private readonly CFAirshipClimbVisualsSystem _visuals;
    private readonly CFAirshipClimbCaptureOverlay _capture;
    private CFShipHullSystem? _hulls;

    // Reused each frame, so a climb allocates nothing but the lookups' closures.
    private readonly List<Vector2i> _floor = new();
    private readonly HashSet<Vector2i> _cells = new();
    private readonly List<CFAirshipFloorTiles.EdgePiece> _pieces = new();
    private readonly Func<int, CFAirshipFloorTiles.TileEdgeInfo?> _info;
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly ShaderInstance _cover;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public CFAirshipClimbFloorOverlay(CFAirshipClimbCaptureOverlay capture)
    {
        IoCManager.InjectDependencies(this);
        _capture = capture;
        _transform = _entities.System<SharedTransformSystem>();
        _maps = _entities.System<SharedMapSystem>();
        _visuals = _entities.System<CFAirshipClimbVisualsSystem>();
        _info = EdgeInfo;
        _cover = _prototypes.Index(CoverShader).InstanceUnique();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        CoverRealFloors(args);

        var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var grid, out var xform))
        {
            // Each level is drawn in a pass of its own: the ship is drawn in its own map's.
            if (xform.MapID != args.MapId)
                continue;

            var offset = _visuals.DeckOffset(climb);
            if (offset == Vector2.Zero)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(xform) * Matrix3x2.CreateTranslation(offset));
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

            _hulls ??= _entities.System<CFShipHullSystem>();
            if (_hulls.TryGet((ship, grid), out var hull))
                _hulls.DrawDeck(handle, hull);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>
    /// Paints what lies under each climbing ship over its real floor tiles and the ring of edge pieces round them, from
    /// the copy taken in this pass, so none of it shows beside the translated floor drawn on top. Each of those tiles is
    /// painted as a patch a tile larger all round, solid over the tile and fading out to its edge, so together they
    /// fade out where the floor's shadow does instead of stopping at a hard line. The floor of every other grid in
    /// view is marked in the stencil first, and the cover is not drawn there. Unlit: the copy was lit already.
    /// </summary>
    /// <remarks>
    /// Everything here is drawn into the world with the pass's own camera, as the translated floor is, and the copy is read
    /// at each pixel's own place on the screen (FRAGCOORD in the shader). The engine's SCREEN_UV is spread across the
    /// drawn quad, so read through it each patch showed the whole screen, and a quad over the turned view came out
    /// upside down whenever the camera was turned, as it is aboard a ship turned a quarter.
    /// </remarks>
    private void CoverRealFloors(in OverlayDrawArgs args)
    {
        if (!_capture.AnyCovered(args.MapId) || !_capture.TryGetCopy(args.Viewport, args.MapId, out var copy))
            return;

        var handle = args.WorldHandle;
        var mapId = args.MapId;
        var clear = _prototypes.Index(StencilClear).Instance();

        // A square round the view, wide enough to hold it however the camera is turned.
        var aabb = args.WorldAABB;
        var side = MathF.Max(aabb.Width, aabb.Height) * 2f;
        var everywhere = Box2.CenteredAround(aabb.Center, new Vector2(side, side));

        // Ambient occlusion leaves floor marked in the stencil: cleared, then the other grids' floor marked.
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(clear);
        handle.DrawRect(everywhere, Color.White);

        handle.UseShader(_prototypes.Index(StencilMask).Instance());
        _grids.Clear();
        _maps.FindGridsIntersecting(mapId, args.WorldBounds, ref _grids);
        foreach (var grid in _grids)
        {
            if (_entities.TryGetComponent(grid.Owner, out CFAirshipClimbComponent? climb) &&
                _visuals.DeckOffset(climb) != Vector2.Zero)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(grid.Owner));
            var tiles = _maps.GetTilesIntersecting(grid.Owner, grid.Comp, args.WorldBounds);
            while (tiles.MoveNext(out var tileRef))
            {
                handle.DrawRect(Quad(tileRef.GridIndices, grid.Comp.TileSize), Color.White);
            }
        }

        // The cover, a soft patch per tile, wherever the stencil is not marked.
        _cover.SetParameter("COPY", copy);
        handle.UseShader(_cover);
        var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var shipGrid, out var xform))
        {
            if (xform.MapID != mapId || _visuals.DeckOffset(climb) == Vector2.Zero)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(xform));
            CollectCells(ship, shipGrid, TypeAt(ship, shipGrid));
            foreach (var cell in _cells)
            {
                handle.DrawRect(Quad(cell, shipGrid.TileSize).Enlarged(shipGrid.TileSize), Color.White);
            }
        }

        // The hulls, over the cover and under the floor drawn after this. Other grids' floor is still marked, so a dock
        // hides a hull here too.
        handle.UseShader(_prototypes.Index(StencilDraw).Instance());
        _hulls ??= _entities.System<CFShipHullSystem>();
        query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var shipGrid, out var xform))
        {
            var offset = _visuals.DeckOffset(climb);
            if (xform.MapID != mapId || offset == Vector2.Zero || !_hulls.TryGet((ship, shipGrid), out var hull))
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(xform) * Matrix3x2.CreateTranslation(offset));
            _hulls.DrawHull(handle, hull, CFShipHullOverlay.ScreenDown(args.Viewport.Eye?.Rotation ?? Angle.Zero,
                _transform.GetWorldRotation(xform)));
        }

        // The stencil outlives this overlay: left marked, the weather drawn later would treat those grids oddly.
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(clear);
        handle.DrawRect(everywhere, Color.White);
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
