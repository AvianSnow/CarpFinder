using System.Numerics;
using Content.Shared.CF.Airship;

namespace Content.Client.CF.Airship;

/// <summary>
/// The hull of one ship, or of one piece of a ship, worked out from its floor tiles: the rounded outline of the deck, and
/// lines round the hull from the rim down to the keel. Positions are in the grid's own space, in tiles, with the bow
/// north. It does not depend on the camera: <see cref="CFShipHullMesh"/> turns it into what is seen from an angle.
/// Kept apart from the drawing so it can be tested, as a headless client never draws.
/// </summary>
public sealed class CFShipHullShape
{
    public const float PixelsPerTile = 32f;

    /// <summary>The width of the wood edge pieces, in pixels.</summary>
    public const float RimWidth = 5f;

    // Points round the outline are this many pixels apart at most. Three to a texture's width, so no piece of the
    // hull crosses from one plank variant into the next.
    private const float PointSpacing = PixelsPerTile / 3f;
    private const int CornerSteps = 8;
    private const float CreaseHalfWidth = 3f;

    /// <summary>The outline of the deck with its rim, counterclockwise, the last point joining the first.</summary>
    public readonly Vector2[] Points;

    /// <summary>How far along the outline each point is, in pixels. One longer than <see cref="Points"/>.</summary>
    public readonly float[] Along;

    /// <summary>The inner edge of the rim at each point.</summary>
    public readonly Vector2[] RimInner;

    /// <summary>Triangles of deck between the square tiles and the rim, where it bends round an inner corner.</summary>
    public readonly List<(Vector2 A, Vector2 B, Vector2 C)> Fills;

    /// <summary>The lines round the hull, from the rim to the keel.</summary>
    public readonly CFShipHullLine[] Lines;

    /// <summary>What is drawn between each line and the next.</summary>
    public readonly CFShipHullStrip[] Strips;

    public readonly CFShipHullSection Section;

    /// <summary>The widest the hull is across, in tiles. For a twin hull, the widest of one of its hulls.</summary>
    public readonly int Beam;

    private CFShipHullShape(HashSet<Vector2i> tiles, CFShipHullPrototype hull)
    {
        var rows = Rows(tiles, out var firstRow);
        Beam = BeamOf(rows);
        Section = CFShipHullSection.For(Beam, hull);

        Outline(tiles, hull, out Points, out Along, out var inner);
        RimInner = Inset(Points);
        Fills = new List<(Vector2, Vector2, Vector2)>();
        for (var i = 0; i < Points.Length; i++)
        {
            var next = (i + 1) % Points.Length;
            // On a short edge the bend shares its first or last point with the next corner's, which may have claimed it.
            if (inner[i] is { } corner)
                Fills.Add((corner, RimInner[i], RimInner[next]));
            if (inner[next] is { } other && other != inner[i])
                Fills.Add((other, RimInner[i], RimInner[next]));
        }

        BuildLines(rows, firstRow, out Lines, out Strips);
    }

    /// <summary>The hulls of a ship with this floor: one for each piece whose tiles touch by an edge.</summary>
    public static List<CFShipHullShape> Build(IEnumerable<Vector2i> floor, CFShipHullPrototype hull)
    {
        var shapes = new List<CFShipHullShape>();
        var left = new HashSet<Vector2i>(floor);
        var open = new Stack<Vector2i>();
        while (left.Count > 0)
        {
            var piece = new HashSet<Vector2i>();
            foreach (var first in left)
            {
                open.Push(first);
                break;
            }

            while (open.TryPop(out var tile))
            {
                if (!left.Remove(tile))
                    continue;

                piece.Add(tile);
                open.Push(tile + new Vector2i(1, 0));
                open.Push(tile + new Vector2i(-1, 0));
                open.Push(tile + new Vector2i(0, 1));
                open.Push(tile + new Vector2i(0, -1));
            }

            FillHoles(piece);
            shapes.Add(new CFShipHullShape(piece, hull));
        }

        return shapes;
    }

    /// <summary>
    /// Counts holes in the deck as floor, so a broken plank does not change the hull. It also leaves no two tiles touching
    /// only at a corner, which would let the outline cross itself.
    /// </summary>
    private static void FillHoles(HashSet<Vector2i> tiles)
    {
        var min = new Vector2i(int.MaxValue, int.MaxValue);
        var max = new Vector2i(int.MinValue, int.MinValue);
        foreach (var tile in tiles)
        {
            min = Vector2i.ComponentMin(min, tile);
            max = Vector2i.ComponentMax(max, tile);
        }

        min -= Vector2i.One;
        max += Vector2i.One;

        var outside = new HashSet<Vector2i>();
        var open = new Stack<Vector2i>();
        open.Push(min);
        while (open.TryPop(out var at))
        {
            if (at.X < min.X || at.Y < min.Y || at.X > max.X || at.Y > max.Y || tiles.Contains(at) || !outside.Add(at))
                continue;

            open.Push(at + new Vector2i(1, 0));
            open.Push(at + new Vector2i(-1, 0));
            open.Push(at + new Vector2i(0, 1));
            open.Push(at + new Vector2i(0, -1));
        }

        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var at = new Vector2i(x, y);
                if (!outside.Contains(at))
                    tiles.Add(at);
            }
        }
    }

    /// <summary>The runs of floor in each row, from the southernmost: where each begins and ends.</summary>
    private static List<List<(int Start, int End)>> Rows(HashSet<Vector2i> tiles, out int firstRow)
    {
        var byRow = new SortedDictionary<int, List<int>>();
        foreach (var tile in tiles)
        {
            if (!byRow.TryGetValue(tile.Y, out var row))
                byRow[tile.Y] = row = new List<int>();

            row.Add(tile.X);
        }

        firstRow = int.MaxValue;
        var rows = new List<List<(int, int)>>();
        foreach (var (y, row) in byRow)
        {
            firstRow = Math.Min(firstRow, y);
            row.Sort();
            var runs = new List<(int, int)>();
            var start = row[0];
            for (var i = 1; i <= row.Count; i++)
            {
                if (i < row.Count && row[i] == row[i - 1] + 1)
                    continue;

                runs.Add((start, row[i - 1] + 1));
                if (i < row.Count)
                    start = row[i];
            }

            rows.Add(runs);
        }

        return rows;
    }

    /// <summary>
    /// The width a hull is shaped for. A ship split in two along at least half its length is a twin hull, as deep as one of
    /// its hulls is wide and not as the deck joining them. A notch in the bow or stern does not make it one.
    /// </summary>
    private static int BeamOf(List<List<(int Start, int End)>> rows)
    {
        var split = 0;
        foreach (var row in rows)
        {
            if (row.Count > 1)
                split++;
        }

        var twin = split * 2 >= rows.Count;
        var beam = 0;
        foreach (var row in rows)
        {
            if (twin && row.Count < 2)
                continue;

            foreach (var (start, end) in row)
            {
                beam = Math.Max(beam, end - start);
            }
        }

        return beam;
    }

    /// <summary>
    /// Walks round the tiles counterclockwise, pushes the line out by the rim's width and bends it round each corner. A
    /// point on an inner corner's bend also has the tiles' own corner there, for the gap the bend leaves.
    /// </summary>
    private static void Outline(
        HashSet<Vector2i> tiles,
        CFShipHullPrototype hull,
        out Vector2[] points,
        out float[] along,
        out Vector2?[] inner)
    {
        // Each edge with open air beside it, from its start to its end, the floor on its left.
        var next = new Dictionary<Vector2i, Vector2i>();
        foreach (var tile in tiles)
        {
            var (x, y) = tile;
            if (!tiles.Contains(new Vector2i(x, y - 1)))
                next[new Vector2i(x, y)] = new Vector2i(x + 1, y);
            if (!tiles.Contains(new Vector2i(x + 1, y)))
                next[new Vector2i(x + 1, y)] = new Vector2i(x + 1, y + 1);
            if (!tiles.Contains(new Vector2i(x, y + 1)))
                next[new Vector2i(x + 1, y + 1)] = new Vector2i(x, y + 1);
            if (!tiles.Contains(new Vector2i(x - 1, y)))
                next[new Vector2i(x, y + 1)] = new Vector2i(x, y);
        }

        var begin = default(Vector2i);
        foreach (var from in next.Keys)
        {
            begin = from;
            break;
        }

        var loop = new List<Vector2i>();
        var at = begin;
        for (var i = 0; i < next.Count; i++)
        {
            loop.Add(at);
            at = next[at];
            if (at == begin)
                break;
        }

        // Only where it turns. The way in and the way out give the corner's push and which way it bends.
        var corners = new List<(Vector2 Tile, Vector2 Pushed, bool Inner)>();
        var margin = MathF.Max(RimWidth, MathF.Ceiling(hull.CornerRound / 4f)) / PixelsPerTile;
        for (var i = 0; i < loop.Count; i++)
        {
            var way = loop[i] - loop[(i + loop.Count - 1) % loop.Count];
            var on = loop[(i + 1) % loop.Count] - loop[i];
            if (way == on)
                continue;

            var push = new Vector2(way.Y + on.Y, -way.X - on.X) * margin;
            corners.Add(((Vector2) loop[i], (Vector2) loop[i] + push, way.X * on.Y - way.Y * on.X < 0));
        }

        var bent = new List<(Vector2 Point, Vector2? Inner)>();
        for (var i = 0; i < corners.Count; i++)
        {
            var (tile, corner, isInner) = corners[i];
            var toPrevious = corners[(i + corners.Count - 1) % corners.Count].Pushed - corner;
            var toNext = corners[(i + 1) % corners.Count].Pushed - corner;
            var radius = MathF.Min(hull.CornerRound / PixelsPerTile, MathF.Min(toPrevious.Length(), toNext.Length()) / 2f);
            var from = corner + Vector2.Normalize(toPrevious) * radius;
            var to = corner + Vector2.Normalize(toNext) * radius;
            for (var step = 0; step <= CornerSteps; step++)
            {
                var t = step / (float) CornerSteps;
                var point = Vector2.Lerp(Vector2.Lerp(from, corner, t), Vector2.Lerp(corner, to, t), t);
                if (bent.Count == 0 || Vector2.Distance(bent[^1].Point, point) > 0.01f)
                    bent.Add((point, isInner ? tile : null));
            }
        }

        if (bent.Count > 1 && Vector2.Distance(bent[^1].Point, bent[0].Point) <= 0.01f)
            bent.RemoveAt(bent.Count - 1);

        // More points along the straight parts, at even steps from the start.
        var all = new List<Vector2>();
        var distances = new List<float>();
        var cornerAt = new List<Vector2?>();
        var gone = 0f;
        for (var i = 0; i < bent.Count; i++)
        {
            var (a, cornerA) = bent[i];
            var (b, cornerB) = bent[(i + 1) % bent.Count];
            all.Add(a);
            distances.Add(gone);
            cornerAt.Add(cornerA);

            var length = Vector2.Distance(a, b) * PixelsPerTile;
            var step = (MathF.Floor(gone / PointSpacing + 0.02f) + 1f) * PointSpacing;
            for (; step < gone + length - 0.02f * PointSpacing; step += PointSpacing)
            {
                all.Add(Vector2.Lerp(a, b, (step - gone) / length));
                distances.Add(step);
                cornerAt.Add(cornerA == cornerB ? cornerA : null);
            }

            gone += length;
        }

        distances.Add(gone);
        points = all.ToArray();
        along = distances.ToArray();
        inner = cornerAt.ToArray();
    }

    /// <summary>The outline moved in by the rim's width.</summary>
    private static Vector2[] Inset(Vector2[] points)
    {
        var inset = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var way = points[(i + 1) % points.Length] - points[(i + points.Length - 1) % points.Length];
            var length = way.Length();
            var inward = length > 0f ? new Vector2(-way.Y, way.X) / length : Vector2.Zero;
            inset[i] = points[i] + inward * (RimWidth / PixelsPerTile);
        }

        return inset;
    }

    /// <summary>
    /// Where the keel lies across from a point: the middle of the hull there, evened out over the rows near it so the keel
    /// of a lopsided ship bends gently.
    /// </summary>
    private static float KeelAt(List<List<(int Start, int End)>> rows, int firstRow, Vector2 point)
    {
        var y = point.Y - 0.5f - firstRow;
        var row = (int) MathF.Floor(y);
        return MathHelper.Lerp(KeelInRow(rows, row, point.X), KeelInRow(rows, row + 1, point.X), y - row);
    }

    private static float KeelInRow(List<List<(int Start, int End)>> rows, int at, float x)
    {
        var row = Math.Clamp(at, 0, rows.Count - 1);
        var sum = 0f;
        var count = 0;
        for (var y = Math.Max(0, row - 2); y <= Math.Min(rows.Count - 1, row + 2); y++)
        {
            var nearest = float.MaxValue;
            var middle = 0f;
            foreach (var (start, end) in rows[y])
            {
                var away = MathF.Max(0f, MathF.Max(start - x, x - end));
                if (away >= nearest)
                    continue;

                nearest = away;
                middle = (start + end) / 2f;
            }

            sum += middle;
            count++;
        }

        return sum / count;
    }

    private void BuildLines(
        List<List<(int Start, int End)>> rows,
        int firstRow,
        out CFShipHullLine[] lines,
        out CFShipHullStrip[] strips)
    {
        var wall = Section.Wall;
        var across = Section.Taper * Beam * PixelsPerTile * 0.45f;
        var slant = MathF.Max(8f, MathF.Round(new Vector2(Section.Depth - wall, across).Length() * 0.8f));
        var total = wall + slant;
        // A V keel has an edge where the slant begins, with its own trim. A round hull has none.
        var crease = Section.Round < 0.3f;

        // Every height down the hull where something changes: a band's slope, the trim, or the end of the plank texture.
        var heights = new List<float> { 0f, wall, total };
        for (var i = 1; i < CFShipHullSection.Bands; i++)
        {
            heights.Add(wall + slant * i / CFShipHullSection.Bands);
        }

        for (var v = PixelsPerTile; v < total; v += PixelsPerTile)
        {
            heights.Add(v);
        }

        heights.Add(RimWidth);
        heights.Add(total - RimWidth);
        if (crease)
        {
            heights.Add(MathF.Max(0f, wall - CreaseHalfWidth));
            heights.Add(wall + CreaseHalfWidth);
        }

        heights.Sort();
        for (var i = heights.Count - 1; i > 0; i--)
        {
            if (heights[i] - heights[i - 1] < 0.05f)
                heights.RemoveAt(i);
        }

        var south = float.MaxValue;
        var north = float.MinValue;
        foreach (var point in Points)
        {
            south = MathF.Min(south, point.Y);
            north = MathF.Max(north, point.Y);
        }

        var middle = (south + north) / 2f;
        var half = (north - south) / 2f;
        var keel = new float[Points.Length];
        for (var i = 0; i < Points.Length; i++)
        {
            keel[i] = KeelAt(rows, firstRow, Points[i]);
        }

        lines = new CFShipHullLine[heights.Count];
        for (var l = 0; l < heights.Count; l++)
        {
            var share = Math.Clamp((heights[l] - wall) / slant, 0f, 1f);
            var inward = Section.Inward(share);
            var down = Section.Down(share);
            var ground = new Vector2[Points.Length];
            var drop = new float[Points.Length];
            for (var i = 0; i < Points.Length; i++)
            {
                var point = Points[i];
                var end = (point.Y - middle) / half;
                // The bow rises more than the stern.
                var lift = Section.Rise * MathF.Pow(MathF.Abs(end), 3f) * (end > 0f ? 1f : 0.55f);
                ground[i] = new Vector2(
                    keel[i] + (point.X - keel[i]) * (1f - Section.Taper * inward),
                    middle + (point.Y - middle) * (1f - Section.Rise * 0.3f * MathF.Abs(end) * inward));
                drop[i] = (MathF.Min(heights[l], wall) + (Section.Depth - wall) * down * (1f - lift)) / PixelsPerTile;
            }

            lines[l] = new CFShipHullLine(ground, drop);
        }

        // A V has a hard change of light at the crease. A round hull darkens gently.
        var first = MathHelper.Lerp(0.74f, 0.98f, Section.Round);
        var fall = MathHelper.Lerp(0.24f, 0.45f, Section.Round);

        strips = new CFShipHullStrip[heights.Count - 1];
        for (var l = 0; l < strips.Length; l++)
        {
            var (top, bottom) = (heights[l], heights[l + 1]);
            var at = (top + bottom) / 2f;
            var trim = true;
            float topRow, bottomRow;
            if (at < RimWidth)
            {
                (topRow, bottomRow) = (top, bottom);
            }
            else if (at > total - RimWidth)
            {
                (topRow, bottomRow) = (total - top, total - bottom);
            }
            else if (crease && MathF.Abs(at - wall) < CreaseHalfWidth)
            {
                (topRow, bottomRow) = (MathF.Abs(top - wall) + 1f, MathF.Abs(bottom - wall) + 1f);
            }
            else
            {
                trim = false;
                var sheet = MathF.Floor(at / PixelsPerTile) * PixelsPerTile;
                (topRow, bottomRow) = (top - sheet, bottom - sheet);
            }

            var onSide = at < wall;
            strips[l] = new CFShipHullStrip(trim, topRow, bottomRow,
                onSide ? 1f : first - fall * (top - wall) / slant,
                onSide ? 1f : first - fall * (bottom - wall) / slant);
        }
    }
}

/// <summary>A line round the hull: the spot under each point of the outline, and how far below the deck it is.</summary>
public readonly record struct CFShipHullLine(Vector2[] Ground, float[] Drop);

/// <summary>
/// What lies between two lines: planks or trim, the texture's rows at its top and bottom, in pixels, and how much light it
/// gets there.
/// </summary>
public readonly record struct CFShipHullStrip(bool Trim, float TopRow, float BottomRow, float TopLight, float BottomLight);
