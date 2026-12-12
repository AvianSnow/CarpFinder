using System.Numerics;
using Content.Client.Graphics;
using Content.Client.Light.EntitySystems;
using Content.Client.Resources;
using Content.Shared.CF.Adventure;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Adventure;

/// <summary>
/// Draws a climbing airship's floor scaled about its middle, over the real one and under everything standing on it.
/// The engine draws a grid's floor at its own size and nothing outside RobustToolbox can change that, so this draws a
/// copy from each tile's own sprite, with the edge pieces the engine draws round each tile (<see cref="CFAirshipFloorTiles"/>).
/// With the setting on, the real floor and the ring of edge pieces round it are first painted over with what lies under
/// them, from <see cref="CFAirshipClimbCaptureOverlay"/>, through a soft mask that fades out a tile beyond, so it blends
/// into the floor's shadow and the sky round it, and lies under the floor of every other grid: a ship drawn larger shows none of its real floor in its notches, one
/// drawn smaller none round it. Tile rotation and mirroring are left out: a climb lasts three seconds.
/// </summary>
public sealed partial class CFAirshipClimbFloorOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IClyde _clyde = default!;

    private static readonly ProtoId<ShaderPrototype> CoverShader = "CFAirshipCover";
    private static readonly ProtoId<ShaderPrototype> BlurShader = "CFMaskBlur";

    // The mask is drawn this many times smaller than the screen: it only holds a soft shape, and blurs cheaply so.
    private const int MaskDownscale = 4;

    private readonly SharedTransformSystem _transform;
    private readonly SharedMapSystem _maps;
    private readonly CFAirshipClimbVisualsSystem _visuals;
    private readonly CFAirshipClimbCaptureOverlay _capture;
    private readonly GridStencilSystem _stencil;

    // Reused each frame, so a climb allocates nothing but the lookups' closures.
    private readonly List<Vector2i> _floor = new();
    private readonly HashSet<Vector2i> _cells = new();
    private readonly List<CFAirshipFloorTiles.EdgePiece> _pieces = new();
    private readonly Func<int, CFAirshipFloorTiles.TileEdgeInfo?> _info;
    private readonly OverlayResourceCache<CachedMasks> _masks = new();
    private readonly ShaderInstance _cover;
    private readonly ShaderInstance _blur;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public CFAirshipClimbFloorOverlay(CFAirshipClimbCaptureOverlay capture)
    {
        IoCManager.InjectDependencies(this);
        _capture = capture;
        _transform = _entities.System<SharedTransformSystem>();
        _maps = _entities.System<SharedMapSystem>();
        _visuals = _entities.System<CFAirshipClimbVisualsSystem>();
        _stencil = _entities.System<GridStencilSystem>();
        _info = EdgeInfo;
        _cover = _prototypes.Index(CoverShader).InstanceUnique();
        _blur = _prototypes.Index(BlurShader).InstanceUnique();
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
    /// Paints what lies under each climbing ship over its real floor tiles and the ring of edge pieces round them, from
    /// the copy taken in this pass, so none of it shows beside the floor drawn scaled on top. The copy goes through a
    /// mask of those cells, grown by a tile and blurred, so it fades out where the floor's shadow does instead of
    /// stopping at a hard line, and it lies under every other grid's floor. Unlit: the copy was lit already.
    /// </summary>
    private void CoverRealFloors(in OverlayDrawArgs args)
    {
        if (!_capture.AnyCovered(args.MapId) || !_capture.TryGetCopy(args.Viewport, args.MapId, out var copy))
            return;

        var viewport = args.Viewport;
        var masks = _masks.GetForViewport(viewport, static _ => new CachedMasks());
        var size = new Vector2i(
            Math.Max(1, viewport.RenderTarget.Size.X / MaskDownscale),
            Math.Max(1, viewport.RenderTarget.Size.Y / MaskDownscale));
        if (masks.A?.Size != size)
        {
            masks.Dispose();
            var format = new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb);
            var sampling = new TextureSampleParameters { Filter = true };
            masks.A = _clyde.CreateRenderTarget(size, format, sampling, "cf-airship-cover-mask");
            masks.B = _clyde.CreateRenderTarget(size, format, sampling, "cf-airship-cover-mask-blur");
        }

        var handle = args.WorldHandle;
        var toMask = viewport.GetWorldToLocalMatrix() * Matrix3x2.CreateScale(1f / MaskDownscale);
        var tileMaskPixels = 1f;
        var mapId = args.MapId;

        // The cells, each grown by a tile: the blur then fades from the edge ring out, and the ring stays covered.
        handle.RenderInRenderTarget(masks.A!, () =>
        {
            var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
            while (query.MoveNext(out var ship, out var climb, out var grid, out var xform))
            {
                if (xform.MapID != mapId || _visuals.FactorOf(climb) == 1f)
                    continue;

                var toTexture = _transform.GetWorldMatrix(xform) * toMask;
                tileMaskPixels = Vector2.TransformNormal(new Vector2(grid.TileSize, 0f), toTexture).Length();
                handle.SetTransform(toTexture);
                CollectCells(ship, grid, TypeAt(ship, grid));
                foreach (var cell in _cells)
                {
                    handle.DrawRect(Quad(cell, grid.TileSize).Enlarged(grid.TileSize), Color.White);
                }
            }
        }, Color.Transparent);

        // Blurred across a tile, one way and then the other.
        var step = tileMaskPixels / 4f;
        Blur(handle, masks.A!, masks.B!, new Vector2(step / size.X, 0f));
        Blur(handle, masks.B!, masks.A!, new Vector2(0f, step / size.Y));

        // The floor of every grid in view that is not being covered: the cover lies under it, soft edge and all.
        var others = _stencil.GetTileStencil(args,
            "cf-airship-cover-others",
            "cf-airship-cover-others",
            (grid, _) => !_entities.HasComponent<CFAirshipClimbComponent>(grid.Owner));

        // Drawn over the whole view, with every texture read at each pixel's own place on the screen. Drawn as a
        // texture over the rotated world bounds, the mask came out upside down against the copy in play whenever the
        // camera was turned, as it is on a ship turned a quarter, where the camera follows the ship.
        handle.SetTransform(Matrix3x2.Identity);
        _cover.SetParameter("COPY", copy);
        _cover.SetParameter("MASK", masks.A!.Texture);
        _cover.SetParameter("OTHERS", others.Texture);
        handle.UseShader(_cover);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }

    private void Blur(DrawingHandleWorld handle, IRenderTexture from, IRenderTexture to, Vector2 step)
    {
        _blur.SetParameter("MASK", from.Texture);
        _blur.SetParameter("STEP", step);
        handle.RenderInRenderTarget(to, () =>
        {
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_blur);
            handle.DrawRect(new Box2(Vector2.Zero, to.Size), Color.White);
            handle.UseShader(null);
        }, Color.Transparent);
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

    protected override void DisposeBehavior()
    {
        _masks.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedMasks : IDisposable
    {
        public IRenderTexture? A;
        public IRenderTexture? B;

        public void Dispose()
        {
            A?.Dispose();
            B?.Dispose();
            A = null;
            B = null;
        }
    }
}
