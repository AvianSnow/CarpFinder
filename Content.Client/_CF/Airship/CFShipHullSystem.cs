using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.Resources;
using Content.Shared.CF;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.Utility;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.CF.Airship;

/// <summary>
/// Gives an airship its hull: a grid with a floor tile that names a <see cref="CFShipHullPrototype"/>. The hull goes under
/// every floor tile that cannot be seen through, so wings and lattice stay thin frames. Its shape is worked out when the
/// tiles change, and how it looks when the ship or the camera turns. Islands never get one, whatever is laid on them.
/// </summary>
public sealed partial class CFShipHullSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityQuery<CFAnchoredGridComponent> _anchored = default!;
    [Dependency] private EntityQuery<MapComponent> _mapQuery = default!;

    /// <summary>How far past the view to look for ships, in tiles: a hull hangs into it from a deck just outside.</summary>
    public const float Reach = 4f;

    private readonly Dictionary<string, OwnedTexture> _textures = new();

    // How far the pieces of the deck reach under each other, in tiles.
    private const float Overlap = 2f / CFShipHullShape.PixelsPerTile;

    /// <summary>The player's setting (Graphics tab). The wood edge round the deck is drawn either way.</summary>
    private bool _shown = true;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CFCVars.ShipHulls, shown => _shown = shown, true);
        _overlays.AddOverlay(new CFShipHullOverlay());
        _overlays.AddOverlay(new CFShipDeckOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<CFShipHullOverlay>();
        _overlays.RemoveOverlay<CFShipDeckOverlay>();
        ClearTextures();
    }

    [SubscribeLocalEvent]
    private void OnTileChanged(Entity<CFShipHullCacheComponent> ent, ref TileChangedEvent args)
    {
        ent.Comp.Ready = false;
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<ContentTileDefinition>() && !args.WasModified<CFShipHullPrototype>())
            return;

        ClearTextures();
        var query = AllEntityQuery<CFShipHullCacheComponent>();
        while (query.MoveNext(out var cache))
        {
            cache.Ready = false;
        }
    }

    private void ClearTextures()
    {
        foreach (var texture in _textures.Values)
        {
            texture.Dispose();
        }

        _textures.Clear();
    }

    /// <summary>The hulls of a ship, or false for a grid that has none.</summary>
    public bool TryGet(Entity<MapGridComponent> grid, out CFShipHullCacheComponent hull)
    {
        hull = default!;
        if (_mapQuery.HasComp(grid) || _anchored.HasComp(grid))
            return false;

        hull = EnsureComp<CFShipHullCacheComponent>(grid);
        if (!hull.Ready)
            Rebuild(grid, hull);

        return hull.Prototype != null;
    }

    private void Rebuild(Entity<MapGridComponent> grid, CFShipHullCacheComponent hull)
    {
        hull.Ready = true;
        hull.Prototype = null;
        hull.Shapes.Clear();
        hull.Mesh = null;
        hull.Deck.Clear();
        hull.Rim.Clear();

        var floor = new List<Vector2i>();
        var tiles = _maps.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
        {
            if (_tiles[tile.Value.Tile.TypeId] is not ContentTileDefinition { Transparent: false } def)
                continue;

            floor.Add(tile.Value.GridIndices);
            if (hull.Prototype == null && def.CFShipHull is { } id)
                _prototypes.TryIndex(id, out hull.Prototype);
        }

        if (hull.Prototype == null)
            return;

        hull.Shapes.AddRange(CFShipHullShape.Build(floor, hull.Prototype));
        BuildDeck(grid, hull, hull.Prototype);
    }

    /// <summary>
    /// Draws a ship's hulls in the grid's own space, which the handle is set to. <paramref name="down"/> is the way down
    /// the screen in that space, of length 1.
    /// </summary>
    public void DrawHull(DrawingHandleWorld handle, CFShipHullCacheComponent hull, Vector2 down)
    {
        if (!_shown || hull.Prototype is not { } prototype)
            return;

        if (hull.Mesh is not { } mesh || Vector2.DistanceSquared(mesh.Down, down) > 1e-7f)
        {
            mesh = hull.Mesh ??= new CFShipHullMesh();
            mesh.Build(hull.Shapes, down);
        }

        if (mesh.Indices.Count == 0)
            return;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, HullTexture(prototype),
            CollectionsMarshal.AsSpan(mesh.Indices), CollectionsMarshal.AsSpan(mesh.Vertices));
    }

    /// <summary>
    /// Draws a ship's deck and the wood edge bent round it, in the grid's own space. The deck is the engine's floor over
    /// again. The engine moves a grid's floor to whole pixels of the screen and packs every floor's picture beside the
    /// next, so between its tiles and an edge drawn apart from them, the sky or another floor showed in single pixels as
    /// a ship turned.
    /// </summary>
    public void DrawDeck(DrawingHandleWorld handle, CFShipHullCacheComponent hull)
    {
        if (hull.Prototype is not { } prototype)
            return;

        DrawTriangles(handle, _cache.GetTexture(prototype.Deck), hull.Deck);
        DrawTriangles(handle, _cache.GetTexture(prototype.Rim), hull.Rim);
    }

    private static void DrawTriangles(DrawingHandleWorld handle, Texture texture, List<DrawVertexUV2DColor> vertices)
    {
        // The engine's buffer holds 65532 corners, so a huge ship is drawn in parts.
        const int most = 60000;
        var all = CollectionsMarshal.AsSpan(vertices);
        for (var from = 0; from < all.Length; from += most)
        {
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, texture, all.Slice(from, Math.Min(most, all.Length - from)));
        }
    }

    /// <summary>
    /// The triangles of the deck and its edge. What fills the inner corners, and a band inside the edge, go first and
    /// reach under the tiles.
    /// </summary>
    private void BuildDeck(Entity<MapGridComponent> grid, CFShipHullCacheComponent hull, CFShipHullPrototype prototype)
    {
        var deckSize = _cache.GetTexture(prototype.Deck).Size;
        var rimSize = _cache.GetTexture(prototype.Rim).Size;
        foreach (var shape in hull.Shapes)
        {
            foreach (var (corner, b, c) in shape.Fills)
            {
                // Each lies in one tile, so the planks run on from the deck's.
                var middle = (corner + b + c) / 3f;
                var tile = new Vector2(MathF.Floor(middle.X), MathF.Floor(middle.Y));
                // First a band along each side of the corner, half of it under the floor and half under the fill.
                var reach = Vector2.Max(Vector2.Abs(b - corner), Vector2.Abs(c - corner));
                var along = new Vector2(middle.X < corner.X ? -reach.X : reach.X, middle.Y < corner.Y ? -reach.Y : reach.Y);
                Band(corner, new Vector2(along.X, 0f), new Vector2(0f, Overlap), tile);
                Band(corner, new Vector2(0f, along.Y), new Vector2(Overlap, 0f), tile);
                AddTriangle(hull.Deck, Deck(corner, tile, deckSize), Deck(b, tile, deckSize), Deck(c, tile, deckSize));
            }

            for (var i = 0; i < shape.Points.Length; i++)
            {
                var j = (i + 1) % shape.Points.Length;
                var (a, b) = (shape.RimInner[i], shape.RimInner[j]);
                var inwardA = Vector2.Normalize(a - shape.Points[i]) * Overlap;
                var inwardB = Vector2.Normalize(b - shape.Points[j]) * Overlap;
                var middle = (a + b + inwardA + inwardB) / 2f;
                var tile = new Vector2(MathF.Floor(middle.X), MathF.Floor(middle.Y));
                var (outerA, outerB) = (Deck(a - inwardA, tile, deckSize), Deck(b - inwardB, tile, deckSize));
                var (innerA, innerB) = (Deck(a + inwardA, tile, deckSize), Deck(b + inwardB, tile, deckSize));
                AddTriangle(hull.Deck, outerA, outerB, innerB);
                AddTriangle(hull.Deck, outerA, innerB, innerA);

                var left = shape.Along[i] - MathF.Floor(shape.Along[i] / rimSize.X + 0.01f) * rimSize.X;
                var right = left + shape.Along[i + 1] - shape.Along[i];
                outerA = Rim(shape.Points[i], left, CFShipHullShape.RimWidth, rimSize);
                outerB = Rim(shape.Points[j], right, CFShipHullShape.RimWidth, rimSize);
                innerA = Rim(a, left, 0f, rimSize);
                innerB = Rim(b, right, 0f, rimSize);
                AddTriangle(hull.Rim, outerA, outerB, innerB);
                AddTriangle(hull.Rim, outerA, innerB, innerA);
            }
        }

        var tiles = _maps.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var at = tile.Value.GridIndices;
            if (_tiles[tile.Value.Tile.TypeId] is not ContentTileDefinition def || def.CFShipHull != prototype.ID ||
                def.Sprite != prototype.Deck || HasEdgeOver(grid, at))
                continue;

            var corner = new Vector2(at.X, at.Y);
            var from = corner - new Vector2(tile.Value.Tile.Variant, 0f);
            var a = Deck(corner, from, deckSize);
            var b = Deck(corner + Vector2.UnitX, from, deckSize);
            var c = Deck(corner + Vector2.One, from, deckSize);
            var d = Deck(corner + Vector2.UnitY, from, deckSize);
            AddTriangle(hull.Deck, a, b, c);
            AddTriangle(hull.Deck, a, c, d);
        }

        void Band(Vector2 from, Vector2 along, Vector2 half, Vector2 tile)
        {
            var (a, b) = (Deck(from - half, tile, deckSize), Deck(from + along - half, tile, deckSize));
            var (c, d) = (Deck(from + along + half, tile, deckSize), Deck(from + half, tile, deckSize));
            AddTriangle(hull.Deck, a, b, c);
            AddTriangle(hull.Deck, a, c, d);
        }
    }

    /// <summary>Whether another floor beside this tile may have drawn its edge piece on it, which must stay seen.</summary>
    private bool HasEdgeOver(Entity<MapGridComponent> grid, Vector2i at)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (_maps.TryGetTile(grid.Comp, at + new Vector2i(x, y), out var beside) &&
                    _tiles[beside.TypeId].EdgeSprites.Count > 0)
                    return true;
            }
        }

        return false;
    }

    private static void AddTriangle(
        List<DrawVertexUV2DColor> list,
        DrawVertexUV2DColor a,
        DrawVertexUV2DColor b,
        DrawVertexUV2DColor c)
    {
        list.Add(a);
        list.Add(b);
        list.Add(c);
    }

    private static DrawVertexUV2DColor Rim(Vector2 at, float x, float y, Vector2i size)
    {
        return new DrawVertexUV2DColor(at, CFShipHullMesh.TexturePoint(x, y, size), Color.White);
    }

    private static DrawVertexUV2DColor Deck(Vector2 at, Vector2 tile, Vector2i size)
    {
        var inside = (at - tile) * CFShipHullShape.PixelsPerTile;
        return Rim(at, inside.X, CFShipHullShape.PixelsPerTile - inside.Y, size);
    }

    /// <summary>
    /// The planks with the trim under them in one texture, so a hull is one draw call and its faces stay in order.
    /// </summary>
    private Texture HullTexture(CFShipHullPrototype prototype)
    {
        if (_textures.TryGetValue(prototype.ID, out var texture))
            return texture;

        const int side = (int) CFShipHullShape.PixelsPerTile;
        const int rim = (int) CFShipHullShape.RimWidth;
        using var planks = Load(prototype.Planks);
        using var trim = Load(prototype.Trim);
        using var both = new Image<Rgba32>(CFShipHullMesh.TextureSize.X, CFShipHullMesh.TextureSize.Y);
        planks.Blit(new UIBox2i(0, 0, both.Width, side), both, Vector2i.Zero);
        // A pixel on the very edge of a face may be read just past its own rows, so those rows are not left empty: the
        // planks' last row again under them, and the trim's first and last rows round it.
        planks.Blit(new UIBox2i(0, side - 1, both.Width, side), both, new Vector2i(0, side));
        for (var x = 0; x < both.Width; x += side)
        {
            trim.Blit(new UIBox2i(0, 0, side, 1), both, new Vector2i(x, CFShipHullMesh.TrimRow - 1));
            trim.Blit(new UIBox2i(0, 0, side, rim), both, new Vector2i(x, CFShipHullMesh.TrimRow));
            trim.Blit(new UIBox2i(0, rim - 1, side, rim), both, new Vector2i(x, CFShipHullMesh.TrimRow + rim));
        }

        // Uploaded whole: the engine refuses to copy a part of an image that does not start at its corner.
        texture = _clyde.LoadTextureFromImage(both, $"cf-ship-hull-{prototype.ID}");
        _textures[prototype.ID] = texture;
        return texture;
    }

    private Image<Rgba32> Load(ResPath path)
    {
        using var stream = _resources.ContentFileRead(path);
        return Image.Load<Rgba32>(stream);
    }
}

/// <summary>A ship's hull as this client last worked it out. Every grid the hull overlay has looked at has one.</summary>
[RegisterComponent]
public sealed partial class CFShipHullCacheComponent : Component
{
    /// <summary>Whether it still fits the grid's tiles.</summary>
    [ViewVariables]
    public bool Ready;

    /// <summary>Null for a grid with no hull.</summary>
    [ViewVariables]
    public CFShipHullPrototype? Prototype;

    public readonly List<CFShipHullShape> Shapes = new();

    public CFShipHullMesh? Mesh;

    /// <summary>Triangles of the deck and of the edge round it, in the grid's own space.</summary>
    public readonly List<DrawVertexUV2DColor> Deck = new();

    public readonly List<DrawVertexUV2DColor> Rim = new();
}
