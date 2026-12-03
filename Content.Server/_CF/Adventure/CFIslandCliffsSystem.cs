using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Sets a cliff face round the rim of a floating island (<see cref="CFIslandCliffsComponent"/>) as it is map
/// initialised, which is when a ruin is loaded into a round. Every empty tile beside the island gets a piece: an inner
/// corner where the island is on two sides of it at right angles, otherwise a straight edge for each side the island
/// is on, and an outer corner where the island only touches it at a corner.
/// </summary>
public sealed partial class CFIslandCliffsSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly Vector2i North = new(0, 1);
    private static readonly Vector2i South = new(0, -1);
    private static readonly Vector2i East = new(1, 0);
    private static readonly Vector2i NorthWest = new(-1, 1);

    private static readonly Vector2i[] Cardinals = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private static readonly Vector2i[] Diagonals = { new(1, 1), new(1, -1), new(-1, -1), new(-1, 1) };

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFIslandCliffsComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<MapGridComponent>(ent, out var grid))
            return;

        Build((ent.Owner, grid), ent.Comp);
    }

    /// <summary>Puts a cliff piece on every empty tile round the grid's floor. Returns how many it put.</summary>
    public int Build(Entity<MapGridComponent> grid, CFIslandCliffsComponent cliffs)
    {
        var island = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTilesEnumerator(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
        {
            island.Add(tile.Value.GridIndices);
        }

        var sky = new HashSet<Vector2i>();
        foreach (var tile in island)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var next = tile + new Vector2i(x, y);
                    if (!island.Contains(next))
                        sky.Add(next);
                }
            }
        }

        var placed = 0;
        var sides = new List<Vector2i>(4);
        foreach (var tile in CFSiteTiles.Sorted(sky))
        {
            sides.Clear();
            foreach (var side in Cardinals)
            {
                if (island.Contains(tile + side))
                    sides.Add(side);
            }

            if (sides.Count == 2 && sides[0] + sides[1] != Vector2i.Zero)
            {
                // The island on two sides at right angles: one curved piece, turned so its south and east are those two.
                var turns = InnerTurns(sides[0], sides[1]);
                Place(grid, cliffs.InnerCorner, tile, Turn(South, turns), turns);
                placed++;
            }
            else
            {
                foreach (var side in sides)
                {
                    Place(grid, cliffs.Straight, tile, side, TurnsFor(North, side));
                    placed++;
                }
            }

            foreach (var corner in Diagonals)
            {
                // Only where the island touches this tile at that corner alone: beside an edge the straight piece ends it.
                if (island.Contains(tile + corner)
                    && !island.Contains(tile + new Vector2i(corner.X, 0))
                    && !island.Contains(tile + new Vector2i(0, corner.Y)))
                {
                    Place(grid, cliffs.OuterCorner, tile, corner, TurnsFor(NorthWest, corner));
                    placed++;
                }
            }
        }

        return placed;
    }

    /// <summary>
    /// Spawns a piece on the island tile at <paramref name="tile"/> + <paramref name="island"/>, turned a quarter
    /// <paramref name="turns"/> times anticlockwise. Its sprite is offset one tile out, so it draws on the sky tile.
    /// </summary>
    private void Place(Entity<MapGridComponent> grid, EntProtoId proto, Vector2i tile, Vector2i island, int turns)
    {
        var host = tile + island;
        var piece = SpawnAttachedTo(proto, new EntityCoordinates(grid, _maps.TileCenterToVector(grid, host)));
        _transform.SetLocalRotation(piece, new Angle(turns * Math.PI / 2));
    }

    /// <summary>A tile offset turned a quarter anticlockwise <paramref name="turns"/> times, as an entity's rotation turns it.</summary>
    private static Vector2i Turn(Vector2i offset, int turns)
    {
        for (var i = 0; i < turns; i++)
        {
            offset = new Vector2i(-offset.Y, offset.X);
        }

        return offset;
    }

    /// <summary>How many quarter turns take <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static int TurnsFor(Vector2i from, Vector2i to)
    {
        for (var turns = 0; turns < 4; turns++)
        {
            if (Turn(from, turns) == to)
                return turns;
        }

        return 0;
    }

    /// <summary>How many quarter turns take the inner corner's south and east to the two sides given, in any order.</summary>
    private static int InnerTurns(Vector2i a, Vector2i b)
    {
        for (var turns = 0; turns < 4; turns++)
        {
            var south = Turn(South, turns);
            var east = Turn(East, turns);
            if (south == a && east == b || south == b && east == a)
                return turns;
        }

        return 0;
    }
}
