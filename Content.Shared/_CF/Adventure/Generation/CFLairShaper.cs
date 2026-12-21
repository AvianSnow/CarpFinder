using System.Linq;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Lays out a boss's lair (<see cref="CFLairGenerator"/>) along <c>axis</c>, the way the party comes in: a small landing
/// where a stair from the floor above comes down (<see cref="CFSiteShape.Arrivals"/>), a rest room of brick behind it,
/// a doorway at its back into a passage, and a round cavern past that, the boss waiting beyond its middle and its hoard
/// behind. The whole length is centred on the position. Pure, like the other
/// shapers: the server walls it in, opens the front where the party arrives, and builds it.
/// </summary>
public static class CFLairShaper
{
    /// <summary>What the layout came out as, for tests: the rest room, the boss's tile and the hoard's.</summary>
    public readonly record struct Lair(CFSiteRoom Rest, Vector2i Boss, Vector2i Hoard, Vector2i BackDoor);

    public static Lair Shape(
        CFLairGenerator lair,
        CFSiteRoomPrototype? restKind,
        int seed,
        Vector2i position,
        Vector2i axis,
        CFSiteShape shape)
    {
        var random = new System.Random(seed);
        var side = new Vector2i(-axis.Y, axis.X);
        var halfWidth = Math.Max(1, lair.RestWidth / 2);
        var depth = Math.Max(2, lair.RestDepth);
        var radius = Math.Max(5, lair.Radius);
        var passage = Math.Max(1, lair.Passage);
        var front = Front(lair);
        Vector2i At(int u, int v) => position + side * u + axis * v;

        // The landing before the rest room, where a stair from the floor above comes down: brick all round, opened into
        // the room through the middle of its front wall, and onto nothing else.
        var landing = new HashSet<Vector2i>();
        for (var u = -halfWidth; u <= halfWidth; u++)
        {
            for (var v = front - LandingDepth; v < front; v++)
            {
                landing.Add(At(u, v));
                Open(shape, At(u, v), lair.RestFloor);
            }
        }

        for (var v = front - LandingDepth - 1; v < front; v++)
        {
            shape.WallOverrides[At(-halfWidth - 1, v)] = lair.RestWall;
            shape.WallOverrides[At(halfWidth + 1, v)] = lair.RestWall;
        }

        for (var u = -halfWidth - 1; u <= halfWidth + 1; u++)
        {
            shape.WallOverrides[At(u, front - LandingDepth - 1)] = lair.RestWall;
        }

        // The rest room: brick all round, its front opened onto the landing.
        var restBounds = Box(At(-halfWidth, front + 1), At(halfWidth, front + depth));
        for (var u = -halfWidth; u <= halfWidth; u++)
        {
            for (var v = front + 1; v <= front + depth; v++)
            {
                Open(shape, At(u, v), lair.RestFloor);
            }
        }

        for (var u = -halfWidth - 1; u <= halfWidth + 1; u++)
        {
            shape.WallOverrides[At(u, front)] = lair.RestWall;
            shape.WallOverrides[At(u, front + depth + 1)] = lair.RestWall;
        }

        for (var v = front; v <= front + depth + 1; v++)
        {
            shape.WallOverrides[At(-halfWidth - 1, v)] = lair.RestWall;
            shape.WallOverrides[At(halfWidth + 1, v)] = lair.RestWall;
        }

        // The way from the landing into the room, three wide.
        for (var u = -1; u <= 1; u++)
        {
            shape.WallOverrides.Remove(At(u, front));
            Open(shape, At(u, front), lair.RestFloor);
        }

        var backDoor = At(0, front + depth + 1);
        shape.WallOverrides.Remove(backDoor);
        Open(shape, backDoor, lair.RestFloor);
        if (lair.RestDoor is { } door)
        {
            shape.Walkable.Remove(backDoor);
            shape.Crossable.Add(backDoor);
            shape.Place(backDoor, door, solid: false);
        }

        // The cavern: a disk whose rim goes in and out with the angle, so it is ragged but all of one piece.
        var centreV = front + depth + 2 + passage + radius;
        var centre = At(0, centreV);
        var noise = new FastNoiseLite(seed + 7);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(1.3f);
        var cavern = new HashSet<Vector2i>();
        var reach = radius + lair.Rag;
        for (var u = -reach; u <= reach; u++)
        {
            for (var v = -reach; v <= reach; v++)
            {
                var distance = MathF.Sqrt(u * u + v * v);
                var angle = MathF.Atan2(v, u);
                var rim = radius + lair.Rag * noise.GetNoise(MathF.Cos(angle) * 3f, MathF.Sin(angle) * 3f);
                if (distance <= rim)
                    cavern.Add(At(u, centreV + v));
            }
        }

        // A tile the rim leaves touching the rest only at a corner is dropped, so it is all of one piece.
        cavern = CFSiteTiles.Largest(cavern);
        foreach (var tile in cavern)
        {
            Open(shape, tile, lair.Floor);
        }

        // The passage, from the back doorway until it meets the cavern.
        var passageHalf = Math.Max(0, (lair.PassageWidth - 1) / 2);
        for (var v = front + depth + 2; v < centreV; v++)
        {
            var reached = true;
            for (var u = -passageHalf; u <= passageHalf; u++)
            {
                var tile = At(u, v);
                reached &= cavern.Contains(tile);
                Open(shape, tile, lair.Floor);
            }

            if (reached)
                break;
        }

        // The other ways in: a passage out from the cavern's middle to each side, to a chamber a stair comes down into.
        var chambers = SideChambers(lair, position, axis);
        for (var i = 0; i < chambers.Count; i++)
        {
            var sign = i % 2 == 0 ? 1 : -1;
            for (var u = 0; u <= SideCentre(lair) - SideHalf - 1; u++)
            {
                for (var v = -1; v <= 1; v++)
                {
                    Open(shape, At(sign * u, centreV + v), lair.Floor);
                }
            }

            foreach (var tile in chambers[i])
            {
                Open(shape, tile, lair.Floor);
            }

            shape.MoreArrivals.Add(chambers[i]);
        }

        // The boss waits past the middle, out of reach of the rest room; its hoard is behind it.
        // Out of reach of the landing too, which lies further off than the room.
        var restTiles = Tiles(restBounds).Concat(landing).ToList();
        var boss = centre;
        for (var v = 0; v < radius - 2; v++)
        {
            boss = At(0, centreV + v);
            if (restTiles.All(t => Distance(t, boss) > lair.SafeDistance))
                break;
        }

        var hoard = At(0, centreV + Math.Max(Along(boss - centre, axis) + 3, radius - 3));
        if (!cavern.Contains(hoard))
            hoard = boss + axis;

        if (lair.Bosses.Count > 0)
        {
            shape.Place(boss, lair.Bosses[random.Next(lair.Bosses.Count)]);
            shape.Boss = boss;
        }
        shape.Occupied.Add(hoard);
        shape.Hoard = hoard;

        // The rest room's things: the bonfire, the supplies, somewhere to sleep.
        var rest = new CFSiteRoom(restBounds, encounter: false) { Kind = restKind?.ID, Back = axis };
        shape.Rooms.Add(rest);
        if (restKind != null)
        {
            var doorways = new HashSet<Vector2i> { backDoor };
            for (var u = -1; u <= 1; u++)
            {
                doorways.Add(At(u, front));
            }

            CFRoomDresser.Dress(shape, rest, restKind, doorways, new HashSet<Vector2i>(), random);
        }

        // What lies about the cavern, kept off the boss, its hoard and the mouth of the passage.
        var mouth = At(0, centreV - radius);
        foreach (var tile in CFSiteTiles.Sorted(cavern))
        {
            if (Distance(tile, boss) < 3 || Distance(tile, hoard) < 2 || Distance(tile, mouth) < 3)
                continue;

            foreach (var scatter in lair.Dressing)
            {
                if (scatter.Entities.Count == 0 || shape.Occupied.Contains(tile) || random.NextDouble() >= scatter.Chance)
                    continue;

                if (scatter.Solid && !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, scatter.Entities[random.Next(scatter.Entities.Count)], scatter.Solid);
                break;
            }
        }

        shape.Arrivals.UnionWith(landing);
        shape.Entrance = At(0, front - LandingDepth / 2 - 1);
        return new Lair(rest, boss, hoard, backDoor);
    }

    /// <summary>How deep the landing before the rest room is, along the way in.</summary>
    private const int LandingDepth = 3;

    /// <summary>
    /// The middle of the landing of a lair shaped round <paramref name="position"/> along <paramref name="axis"/>: a stair
    /// down onto it, any way round, has room on the landing for its foot.
    /// </summary>
    public static Vector2i LandingCentre(CFLairGenerator lair, Vector2i position, Vector2i axis)
    {
        return position + axis * (Front(lair) - LandingDepth / 2 - 1);
    }

    /// <summary>Half the width of a side chamber, which is square.</summary>
    private const int SideHalf = 2;

    /// <summary>How far to either side of the cavern's middle a side chamber's middle lies.</summary>
    private static int SideCentre(CFLairGenerator lair)
    {
        return Math.Max(5, lair.Radius) + lair.Rag + Math.Max(1, lair.SidePassage) + SideHalf;
    }

    /// <summary>
    /// The side chambers of a lair shaped round <paramref name="position"/> along <paramref name="axis"/>, one for each
    /// of its ways in past the first, two at the most: the first to the left of the way in, the second to the right,
    /// level with the cavern's middle. A stair from the floor above may come down into each.
    /// </summary>
    public static List<HashSet<Vector2i>> SideChambers(CFLairGenerator lair, Vector2i position, Vector2i axis)
    {
        var chambers = new List<HashSet<Vector2i>>();
        var side = new Vector2i(-axis.Y, axis.X);
        var depth = Math.Max(2, lair.RestDepth);
        var radius = Math.Max(5, lair.Radius);
        var passage = Math.Max(1, lair.Passage);
        var centreV = Front(lair) + depth + 2 + passage + radius;
        for (var i = 0; i < Math.Clamp(lair.Ways - 1, 0, 2); i++)
        {
            var sign = i % 2 == 0 ? 1 : -1;
            var middle = position + side * (sign * SideCentre(lair)) + axis * centreV;
            var chamber = new HashSet<Vector2i>();
            for (var u = -SideHalf; u <= SideHalf; u++)
            {
                for (var v = -SideHalf; v <= SideHalf; v++)
                {
                    chamber.Add(middle + side * u + axis * v);
                }
            }

            chambers.Add(chamber);
        }

        return chambers;
    }

    /// <summary>
    /// Where the rest room's front wall is along the axis, from the position. The whole length is centred on it: the
    /// landing, the wall, the room, its back wall, the passage, then the cavern.
    /// </summary>
    private static int Front(CFLairGenerator lair)
    {
        var depth = Math.Max(2, lair.RestDepth);
        var radius = Math.Max(5, lair.Radius);
        var passage = Math.Max(1, lair.Passage);
        var length = LandingDepth + 1 + depth + 1 + passage + 2 * radius + 1;
        return -length / 2 + LandingDepth;
    }

    private static void Open(CFSiteShape shape, Vector2i tile, ProtoId<Content.Shared.Maps.ContentTileDefinition> floor)
    {
        shape.Floor.Add(tile);
        shape.Walkable.Add(tile);
        shape.Tiles[tile] = floor;
    }

    private static int Along(Vector2i offset, Vector2i axis)
    {
        return offset.X * axis.X + offset.Y * axis.Y;
    }

    private static float Distance(Vector2i a, Vector2i b)
    {
        return (a - b).Length;
    }

    /// <summary>The box from one corner tile to the other, either way round, right and top exclusive.</summary>
    private static Box2i Box(Vector2i a, Vector2i b)
    {
        return new Box2i(Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b) + Vector2i.One);
    }

    private static IEnumerable<Vector2i> Tiles(Box2i box)
    {
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                yield return new Vector2i(x, y);
            }
        }
    }
}
