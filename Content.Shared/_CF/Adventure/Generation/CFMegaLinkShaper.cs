using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Carves the way from one stage of a mega dungeon (<see cref="CFMegaGenerator"/>) to the next: from the first stage's
/// exit straight on to halfway across the gap, across to line up with the next stage's entrance, and straight on into
/// it. A road is only floor; a mineshaft, a breach and a corridor have walls along them, and a mineshaft is dug through
/// a hill of rock. Nothing is built on a stage's own tiles but the way itself. Pure, like the shapers.
/// </summary>
public static class CFMegaLinkShaper
{
    /// <summary>A carved link: the shape to lay, the tiles of the way itself, and whether it is walled and roofed.</summary>
    public readonly record struct Link(CFSiteShape Shape, HashSet<Vector2i> Path, HashSet<Vector2i> Walls, bool Walled);

    /// <param name="claimed">Every tile the stages cover, walls included. Walls and rock are never put there.</param>
    /// <param name="stageFloor">The stages' own floor. The way runs over it as it is, laying nothing.</param>
    public static Link Carve(
        CFMegaGenerator mega,
        CFMegaLink kind,
        int width,
        Vector2i exit,
        Vector2i entrance,
        Vector2i axis,
        HashSet<Vector2i> claimed,
        HashSet<Vector2i> stageFloor,
        System.Random random)
    {
        var shape = new CFSiteShape { WallIn = false };
        var points = Line(exit, entrance, axis);

        width = Math.Max(1, width);
        var low = -(width - 1) / 2;
        var high = width / 2;

        // The way: a square brush along the line. Each tile remembers how far along it is and which lane it is in.
        var path = new HashSet<Vector2i>();
        var lanes = new Dictionary<Vector2i, (int Index, int Lane)>();
        for (var i = 0; i < points.Count; i++)
        {
            var (centre, direction) = points[i];
            var across = new Vector2i(-direction.Y, direction.X);
            for (var a = low; a <= high; a++)
            {
                for (var b = low; b <= high; b++)
                {
                    var tile = centre + across * a + direction * b;
                    path.Add(tile);
                    if (b == 0)
                        lanes[tile] = (i, a);
                }
            }
        }

        var walled = kind != CFMegaLink.Road;
        var walls = new HashSet<Vector2i>();
        if (walled)
        {
            var thickness = kind == CFMegaLink.Mineshaft ? Math.Max(1, mega.HillThickness) : 1;
            foreach (var tile in path)
            {
                for (var x = -thickness; x <= thickness; x++)
                {
                    for (var y = -thickness; y <= thickness; y++)
                    {
                        var next = tile + new Vector2i(x, y);
                        if (!path.Contains(next) && !claimed.Contains(next))
                            walls.Add(next);
                    }
                }
            }
        }

        // Inner half of a breach is the next stage's crumbled brick.
        bool Inner(Vector2i tile) => kind == CFMegaLink.Breach && lanes.TryGetValue(tile, out var lane)
            ? lane.Index > points.Count / 2
            : kind == CFMegaLink.Breach && Distance(tile, entrance) < Distance(tile, exit);

        foreach (var tile in CFSiteTiles.Sorted(path))
        {
            if (stageFloor.Contains(tile))
                continue;

            var floor = kind switch
            {
                CFMegaLink.Mineshaft => mega.ShaftFloor,
                CFMegaLink.Breach => Inner(tile) ? mega.BreachInnerFloor : mega.BreachFloor,
                CFMegaLink.Corridor => mega.CorridorFloor,
                _ => mega.RoadFloor,
            };

            shape.Tiles[tile] = floor;
            shape.Floor.Add(tile);
            shape.Walkable.Add(tile);
        }

        foreach (var tile in CFSiteTiles.Sorted(walls))
        {
            EntProtoId wall;
            ProtoId<Content.Shared.Maps.ContentTileDefinition> under;
            switch (kind)
            {
                case CFMegaLink.Mineshaft:
                    wall = mega.ShaftOre.Count > 0 && random.NextDouble() < mega.ShaftOreChance
                        ? mega.ShaftOre[random.Next(mega.ShaftOre.Count)]
                        : mega.ShaftWall;
                    under = mega.ShaftFloor;
                    break;
                case CFMegaLink.Breach:
                    var inner = Distance(tile, entrance) < Distance(tile, exit);
                    wall = inner ? mega.BreachInnerWall : mega.BreachWall;
                    under = inner ? mega.BreachInnerFloor : mega.BreachFloor;
                    break;
                default:
                    wall = mega.CorridorWall;
                    under = mega.CorridorFloor;
                    break;
            }

            shape.WallOverrides[tile] = wall;
            shape.Tiles[tile] = under;
        }

        Dress(mega, kind, points, path, lanes, walls, claimed, low, high, shape, random);
        return new Link(shape, path, walls, walled);
    }

    /// <summary>
    /// The way's middle line, tile by tile with the way it heads: on from the exit along the axis to halfway, across,
    /// then on to the entrance.
    /// </summary>
    public static List<(Vector2i Tile, Vector2i Direction)> Line(Vector2i exit, Vector2i entrance, Vector2i axis)
    {
        var side = new Vector2i(-axis.Y, axis.X);
        var startU = Dot(exit, side);
        var startV = Dot(exit, axis);
        var endU = Dot(entrance, side);
        var endV = Dot(entrance, axis);
        var middle = (startV + endV) / 2;
        Vector2i At(int u, int v) => side * u + axis * v;

        var points = new List<(Vector2i, Vector2i)>();
        var forward = endV >= startV ? axis : -axis;
        for (var v = startV; v != middle; v += Math.Sign(middle - startV))
        {
            points.Add((At(startU, v), forward));
        }

        var acrossStep = Math.Sign(endU - startU);
        var across = acrossStep >= 0 ? side : -side;
        for (var u = startU; u != endU; u += acrossStep)
        {
            points.Add((At(u, middle), across));
        }

        for (var v = middle; ; v += Math.Sign(endV - middle))
        {
            points.Add((At(endU, v), forward));
            if (v == endV)
                break;
        }

        return points;
    }

    /// <summary>Shoring and a sign in a mineshaft, rubble in a breach, torches in a corridor.</summary>
    private static void Dress(
        CFMegaGenerator mega,
        CFMegaLink kind,
        List<(Vector2i Tile, Vector2i Direction)> points,
        HashSet<Vector2i> path,
        Dictionary<Vector2i, (int Index, int Lane)> lanes,
        HashSet<Vector2i> walls,
        HashSet<Vector2i> claimed,
        int low,
        int high,
        CFSiteShape shape,
        System.Random random)
    {
        switch (kind)
        {
            case CFMegaLink.Mineshaft:
            {
                var run = 0;
                var signed = false;
                for (var i = 0; i < points.Count; i++)
                {
                    var (centre, direction) = points[i];
                    if (claimed.Contains(centre))
                        continue;

                    var across = new Vector2i(-direction.Y, direction.X);
                    if (!signed && mega.ShaftSign is { } sign)
                    {
                        signed = true;
                        shape.Place(centre + across * high, sign, solid: false);
                    }

                    if (mega.Shoring is not { } shoring || run++ % Math.Max(1, mega.ShoringEvery) != 0)
                        continue;

                    foreach (var wall in new[] { centre + across * (high + 1), centre + across * (low - 1) })
                    {
                        if (!walls.Contains(wall))
                            continue;

                        shape.WallOverrides[wall] = mega.BrokenShoring is { } broken && random.NextDouble() < mega.BrokenShoringChance
                            ? broken
                            : shoring;
                    }
                }

                break;
            }
            case CFMegaLink.Breach:
            {
                if (mega.Rubble.Count == 0 || high - low < 2)
                    break;

                foreach (var tile in CFSiteTiles.Sorted(path))
                {
                    if (claimed.Contains(tile) || !lanes.TryGetValue(tile, out var lane) || lane.Lane == 0
                        || random.NextDouble() >= mega.RubbleChance || !shape.SafeToBlock(tile))
                    {
                        continue;
                    }

                    shape.Place(tile, mega.Rubble[random.Next(mega.Rubble.Count)]);
                }

                break;
            }
            case CFMegaLink.Corridor:
            {
                if (mega.CorridorTorch is not { } torch)
                    break;

                var run = 0;
                foreach (var (centre, direction) in points)
                {
                    if (claimed.Contains(centre) || run++ % Math.Max(1, mega.TorchEvery) != 0)
                        continue;

                    // Each torch on the other side from the one before.
                    var across = new Vector2i(-direction.Y, direction.X);
                    var left = run / Math.Max(1, mega.TorchEvery) % 2 == 0;
                    var tile = left ? centre + across * high : centre + across * low;
                    var wall = left ? across : -across;
                    if (path.Contains(tile) && walls.Contains(tile + wall) && !shape.Occupied.Contains(tile))
                        shape.Place(tile, torch, solid: false, CFSiteTiles.Facing(wall));
                }

                break;
            }
        }
    }

    private static int Dot(Vector2i a, Vector2i b)
    {
        return a.X * b.X + a.Y * b.Y;
    }

    private static int Distance(Vector2i a, Vector2i b)
    {
        var d = a - b;
        return d.X * d.X + d.Y * d.Y;
    }
}
