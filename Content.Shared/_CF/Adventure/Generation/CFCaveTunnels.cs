using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// A cave of chambers strung on winding tunnels, in place of the noise blob (<see cref="CFCaveGenerator.Tunnels"/>).
/// The chambers sit in a three by three grid. The way in is the middle one and the fights run in a ring round it, in
/// order, so the last, where the core goes, is the longest walk though it lies next door through the rock.
/// A party that walks in from outside does so through the cell with no fight, a corner of the grid.
/// </summary>
[DataDefinition]
public sealed partial class CFCaveTunnels
{
    /// <summary>The side of each of the grid's nine cells, in tiles.</summary>
    [DataField]
    public int Cell = 30;

    /// <summary>How many chambers hold a fight, at most 8. A ninth, when there is one, is a dead-end cavern.</summary>
    [DataField]
    public int Chambers = 7;

    [DataField]
    public int MinRadius = 5;

    [DataField]
    public int MaxRadius = 7;

    /// <summary>How far a tunnel swings to either side of the straight way.</summary>
    [DataField]
    public int Swing = 7;

    /// <summary>How many chambers next to each other get a second tunnel between them.</summary>
    [DataField]
    public int Loops = 2;

    /// <summary>Short passages that lead nowhere.</summary>
    [DataField]
    public int DeadEnds = 4;

    /// <summary>A rock in a tunnel to file past. Left out, the tunnels are clear.</summary>
    [DataField]
    public EntProtoId? Boulder = "CFRockBig";

    /// <summary>The tiles of tunnel between one boulder and the next.</summary>
    [DataField]
    public int BoulderEvery = 9;

    /// <summary>
    /// The floor, the chambers in order (the way in first), and tunnel tiles a boulder may go on. With
    /// <paramref name="toward"/>, the direction a party walks in from, a passage is dug out that side.
    /// </summary>
    public CFCaveDug Dig(System.Random random, Vector2i middle = default, Vector2i? toward = null)
    {
        // The middle cell, then the ring round it, turned and mirrored so caves differ.
        var ring = new List<Vector2i> { new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1) };
        var turn = random.Next(4) * 2;
        var mirror = random.Next(2) == 0;
        var fights = Math.Clamp(Chambers, 1, ring.Count);
        Vector2i? way = null;
        if (toward is { } party && fights < ring.Count)
        {
            // Turned so the first cell with no fight is the corner facing the party.
            var corner = new Vector2i(party.X >= 0 ? 1 : -1, party.Y >= 0 ? 1 : -1);
            var unmirrored = mirror ? new Vector2i(-corner.X, corner.Y) : corner;
            for (var t = 0; t < ring.Count; t += 2)
            {
                if (ring[(fights + t) % ring.Count] != unmirrored)
                    continue;

                turn = t;
                way = corner;
            }
        }

        var cells = new List<Vector2i> { Vector2i.Zero };
        for (var i = 0; i < ring.Count; i++)
        {
            var cell = ring[(i + turn) % ring.Count];
            cells.Add(mirror ? new Vector2i(-cell.X, cell.Y) : cell);
        }

        var floor = new HashSet<Vector2i>();
        var rooms = new List<CFSiteRoom>();
        var centres = new List<Vector2i>();
        var arrivals = new HashSet<Vector2i>();
        var chamberTiles = new HashSet<Vector2i>();
        for (var i = 0; i < cells.Count; i++)
        {
            var centre = middle + cells[i] * Cell + new Vector2i(random.Next(-2, 3), random.Next(-2, 3));
            var radius = i == 0 ? MaxRadius : random.Next(MinRadius, MaxRadius + 1);
            var disk = Chamber(centre, radius, random);
            floor.UnionWith(disk);
            chamberTiles.UnionWith(disk);
            centres.Add(centre);
            if (i == 0)
                arrivals.UnionWith(disk);
            if (i > fights)
                continue;

            var half = radius - 1;
            rooms.Add(new CFSiteRoom(
                new Box2i(centre - new Vector2i(half, half), centre + new Vector2i(half + 1, half + 1)),
                encounter: i > 0));
        }

        var tunnels = new HashSet<Vector2i>();
        var path = new List<Vector2i>();
        for (var i = 0; i < fights; i++)
        {
            Tunnel(centres[i], centres[i + 1], random, tunnels, path);
        }

        // A second way between neighbours in the chain, never a short cut along it.
        for (var i = 0; i < Loops && fights > 1; i++)
        {
            var from = random.Next(1, fights);
            Tunnel(centres[from], centres[from + 1], random, tunnels, path);
        }

        // Whatever cells have no fight hang off the second chamber.
        for (var i = fights + 1; i < cells.Count; i++)
        {
            Tunnel(centres[Math.Min(1, fights)], centres[i], random, tunnels, path);
        }

        for (var i = 0; i < DeadEnds && path.Count > 0; i++)
        {
            var from = path[random.Next(path.Count)];
            var side = CFSiteTiles.Cardinal[random.Next(CFSiteTiles.Cardinal.Length)];
            var to = from + side * random.Next(7, 11);
            Line(from, to, random, tunnels, null);
        }

        var entry = new HashSet<Vector2i>();
        if (way is { } outward)
        {
            var from = centres[fights + 1];
            Line(from, from + outward * (MaxRadius + 5), random, entry, null);
        }

        floor.UnionWith(tunnels);
        floor.UnionWith(entry);

        var boulders = new List<Vector2i>();
        for (var i = BoulderEvery; i < path.Count; i += BoulderEvery)
        {
            // A step to one side of the middle of the passage, or in it.
            var at = path[i] + new Vector2i(random.Next(-1, 2), random.Next(-1, 2));
            if (tunnels.Contains(at) && !chamberTiles.Contains(at) && !rooms.Exists(r => r.Contains(at)))
                boulders.Add(at);
        }

        return new CFCaveDug(floor, rooms, arrivals, boulders, entry, way);
    }

    /// <summary>A round chamber with a ragged edge.</summary>
    private static HashSet<Vector2i> Chamber(Vector2i centre, int radius, System.Random random)
    {
        var tiles = new HashSet<Vector2i>();
        for (var x = -radius - 1; x <= radius + 1; x++)
        {
            for (var y = -radius - 1; y <= radius + 1; y++)
            {
                var reach = radius + random.NextDouble() * 1.4 - 0.4;
                if (x * x + y * y <= reach * reach)
                    tiles.Add(centre + new Vector2i(x, y));
            }
        }

        return tiles;
    }

    /// <summary>A winding tunnel: two bends, one to each side of the straight way.</summary>
    private void Tunnel(Vector2i from, Vector2i to, System.Random random, HashSet<Vector2i> tunnels, List<Vector2i> path)
    {
        var step = to - from;
        var across = Math.Abs(step.X) > Math.Abs(step.Y) ? new Vector2i(0, 1) : new Vector2i(1, 0);
        var side = random.Next(2) == 0 ? 1 : -1;
        var first = from + new Vector2i(step.X / 3, step.Y / 3) + across * (side * random.Next(Swing / 2, Swing + 1));
        var second = from + new Vector2i(step.X * 2 / 3, step.Y * 2 / 3) - across * (side * random.Next(Swing / 2, Swing + 1));
        Line(from, first, random, tunnels, path);
        Line(first, second, random, tunnels, path);
        Line(second, to, random, tunnels, path);
    }

    /// <summary>Carves three wide from one point to another, a step at a time, wandering a little.</summary>
    private static void Line(Vector2i from, Vector2i to, System.Random random, HashSet<Vector2i> tunnels, List<Vector2i>? path)
    {
        var at = from;
        while (true)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    tunnels.Add(at + new Vector2i(x, y));
                }
            }

            path?.Add(at);
            if (at == to)
                return;

            var left = to - at;
            var alongX = left.X != 0 && (left.Y == 0 || random.Next(Math.Abs(left.X) + Math.Abs(left.Y)) < Math.Abs(left.X));
            at += alongX ? new Vector2i(Math.Sign(left.X), 0) : new Vector2i(0, Math.Sign(left.Y));
        }
    }
}

/// <summary>
/// What <see cref="CFCaveTunnels.Dig"/> dug. <paramref name="Entry"/> is the passage in from outside and
/// <paramref name="Way"/> the direction it leads out; empty and null for a cave come down into.
/// </summary>
public sealed record CFCaveDug(
    HashSet<Vector2i> Floor,
    List<CFSiteRoom> Rooms,
    HashSet<Vector2i> Arrivals,
    List<Vector2i> Boulders,
    HashSet<Vector2i> Entry,
    Vector2i? Way);
