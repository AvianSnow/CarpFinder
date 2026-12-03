using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Adventure;

/// <summary>
/// Sets a cliff face round the rim of a floating island (<see cref="CFIslandCliffsComponent"/>) as it is map
/// initialised, which is when a ruin is loaded into a round. Where each piece goes is <see cref="CFCliffRim"/>:
/// the island is the high ground, and every empty tile beside it the low.
/// </summary>
public sealed partial class CFIslandCliffsSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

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

        var pieces = CFCliffRim.Pieces(island.Contains, sky);
        foreach (var piece in pieces)
        {
            var proto = piece.Piece switch
            {
                CFCliffPiece.Straight => cliffs.Straight,
                CFCliffPiece.OuterCorner => cliffs.OuterCorner,
                _ => cliffs.InnerCorner,
            };

            Place(grid, proto, piece);
        }

        return pieces.Count;
    }

    private void Place(Entity<MapGridComponent> grid, EntProtoId proto, CFCliffPlacement piece)
    {
        var uid = SpawnAttachedTo(proto, new EntityCoordinates(grid, _maps.TileCenterToVector(grid, piece.Host)));
        _transform.SetLocalRotation(uid, piece.Rotation);
    }
}
