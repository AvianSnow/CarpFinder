using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client.CF.Airship;

/// <summary>
/// The hulls of a ship as they are seen from one angle, ready to draw in the grid's own space. Whatever is below the deck
/// is drawn that much further down the screen, so <see cref="Build"/> needs to know which way down the screen is.
/// The texture holds the planks, 128 pixels by 32, with the trim's five rows under them (<see cref="TextureSize"/>).
/// </summary>
public sealed class CFShipHullMesh
{
    public static readonly Vector2i TextureSize = new(128, 40);
    public const int TrimRow = 34;

    // The top of the hull reaches this far up behind the rim, in tiles, so no sky shows between the two as a ship turns.
    private const float Tuck = 2f / CFShipHullShape.PixelsPerTile;

    // The engine draws from a buffer of 65532 corners and as many indices or more, and a face takes 4 and 6.
    // A call that does not fit would crash the client.
    public const int MaxFaces = 10000;

    public readonly List<DrawVertexUV2DColor> Vertices = new();
    public readonly List<ushort> Indices = new();

    /// <summary>Which way down the screen was, in the grid's space, when this was built.</summary>
    public Vector2 Down { get; private set; }

    private readonly List<Face> _faces = new();

    public void Build(List<CFShipHullShape> shapes, Vector2 down)
    {
        Down = down;
        Vertices.Clear();
        Indices.Clear();
        _faces.Clear();

        for (var s = 0; s < shapes.Count; s++)
        {
            Collect(shapes[s], s, down);
        }

        // There is no depth buffer, so what is further from the viewer is drawn first.
        _faces.Sort(static (a, b) => a.Near.CompareTo(b.Near));

        foreach (var face in _faces)
        {
            if (Vertices.Count / 4 >= MaxFaces)
                break;

            Add(shapes[face.Shape], face, down);
        }
    }

    private void Collect(CFShipHullShape shape, int index, Vector2 down)
    {
        var count = shape.Points.Length;
        for (var l = 0; l < shape.Strips.Length; l++)
        {
            var (upper, lower) = (shape.Lines[l], shape.Lines[l + 1]);
            for (var i = 0; i < count; i++)
            {
                var j = (i + 1) % count;
                var a = upper.Ground[i] + down * upper.Drop[i];
                var b = upper.Ground[j] + down * upper.Drop[j];
                var c = lower.Ground[j] + down * lower.Drop[j];
                var d = lower.Ground[i] + down * lower.Drop[i];

                // The outline runs counterclockwise, so a face turned to the viewer runs clockwise.
                if (Cross(c - a, d - b) >= 0f)
                    continue;

                var near = Vector2.Dot(upper.Ground[i] + upper.Ground[j] + lower.Ground[i] + lower.Ground[j], down)
                           - upper.Drop[i] - upper.Drop[j] - lower.Drop[i] - lower.Drop[j];
                _faces.Add(new Face(index, l, i, near));
            }
        }
    }

    private void Add(CFShipHullShape shape, Face face, Vector2 down)
    {
        var i = face.Point;
        var j = (i + 1) % shape.Points.Length;
        var (upper, lower) = (shape.Lines[face.Strip], shape.Lines[face.Strip + 1]);
        var strip = shape.Strips[face.Strip];

        // Lit from the upper left of the screen, so a side changes shade as the ship turns.
        var way = Vector2.Normalize(shape.Points[j] - shape.Points[i]);
        var outward = new Vector2(way.Y, -way.X);
        var right = new Vector2(-down.Y, down.X);
        var light = 1.3f + 0.55f * (-0.8f * Vector2.Dot(outward, right) + 0.2f * Vector2.Dot(outward, down));

        // Planks have a variant every 32 pixels. A piece may begin or end a fraction of a pixel past its own, where the
        // outline has a corner there, and must not read the next one or outside the texture.
        var start = shape.Along[i];
        var sheet = MathF.Floor(start / CFShipHullShape.PixelsPerTile + 0.01f);
        var left = MathF.Max(0f, start - sheet * CFShipHullShape.PixelsPerTile);
        var end = MathF.Min(CFShipHullShape.PixelsPerTile, shape.Along[i + 1] - sheet * CFShipHullShape.PixelsPerTile);
        if (!strip.Trim)
        {
            var variant = sheet % (TextureSize.X / CFShipHullShape.PixelsPerTile) * CFShipHullShape.PixelsPerTile;
            left += variant;
            end += variant;
        }

        var row = strip.Trim ? TrimRow : 0;
        var tuck = face.Strip == 0 ? Tuck : 0f;
        var first = (ushort) Vertices.Count;
        Vertices.Add(Vertex(upper.Ground[i] + down * (upper.Drop[i] - tuck), left, row + strip.TopRow, light * strip.TopLight));
        Vertices.Add(Vertex(upper.Ground[j] + down * (upper.Drop[j] - tuck), end, row + strip.TopRow, light * strip.TopLight));
        Vertices.Add(Vertex(lower.Ground[j] + down * lower.Drop[j], end, row + strip.BottomRow, light * strip.BottomLight));
        Vertices.Add(Vertex(lower.Ground[i] + down * lower.Drop[i], left, row + strip.BottomRow, light * strip.BottomLight));

        Indices.Add(first);
        Indices.Add((ushort) (first + 1));
        Indices.Add((ushort) (first + 2));
        Indices.Add(first);
        Indices.Add((ushort) (first + 2));
        Indices.Add((ushort) (first + 3));
    }

    private static DrawVertexUV2DColor Vertex(Vector2 position, float x, float y, float light)
    {
        // An ordinary colour: the engine's shader makes it linear. Made linear here as well, the wood came out pale.
        return new DrawVertexUV2DColor(position, TexturePoint(x, y, TextureSize), new Color(light, light, light));
    }

    /// <summary>A pixel of an image, counted from its top left, as the graphics card counts it: from the bottom.</summary>
    public static Vector2 TexturePoint(float x, float y, Vector2i size)
    {
        return new Vector2(x / size.X, 1f - y / size.Y);
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return a.X * b.Y - a.Y * b.X;
    }

    private readonly record struct Face(int Shape, int Strip, int Point, float Near);
}
