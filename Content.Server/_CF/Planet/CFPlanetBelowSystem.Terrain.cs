using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Planet;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Planet;

/// <summary>
/// Raises the hills and grows the trees of the planet below (stage 2), one chunk at a time with the ground. A hill is a
/// block of walls on the surface, dirt at its edge and stone inside, with the meadow on its top on the grid a level up,
/// a cliff round that top and dirt-cliff ramps up its sides. A tree is a wooden trunk with a crown of leaves on
/// the level above it. <see cref="CFPlanetTerrain"/> plans it all.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    private static readonly CFIslandCliffsComponent Cliffs = new();

    private static readonly Vector2i[] Around =
    {
        new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1),
    };

    /// <summary>What <paramref name="plan"/> puts in <paramref name="box"/>, a chunk of the region it was made for.</summary>
    public void Raise(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFPlanetTerrain terrain,
        CFRegionTerrain plan, Box2i box)
    {
        Entity<MapGridComponent>? raised = comp.RaisedGrid is { } r && TryComp(r, out MapGridComponent? rGrid) ? (r, rGrid) : null;
        Entity<MapGridComponent>? canopy = comp.CanopyGrid is { } c && TryComp(c, out MapGridComponent? cGrid) ? (c, cGrid) : null;
        var layers = _prototypes.Index(comp.Surface).Layers;
        var caveFloor = new Tile(_prototypes.Index(comp.CaveFloor).TileId);

        var tops = new List<(Vector2i Index, Tile Tile)>();
        var caveTiles = new List<(Vector2i Index, Tile Tile)>();
        var low = new HashSet<Vector2i>();

        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (plan.Ramps.TryGetValue(tile, out var up))
                    Place(comp.Ramp, surface, tile, flora: false, CFPlanetTerrain.RampRotation(up));

                if (!plan.Hills.Contains(tile))
                    continue;

                if (_biome.TryGetTile(tile, layers, comp.Seed, (Entity<MapGridComponent>?) null, out var top))
                    tops.Add((tile, top.Value));

                foreach (var side in Around)
                {
                    if (!terrain.IsHill(tile + side))
                        low.Add(tile + side);
                }

                if (plan.Caves.Contains(tile))
                {
                    caveTiles.Add((tile, caveFloor));
                    continue;
                }

                Place(Wall(comp, terrain, tile), surface, tile, flora: false);
            }
        }

        _maps.SetTiles(surface, surface.Comp, caveTiles);

        if (raised is { } level)
        {
            _maps.SetTiles(level, level.Comp, tops);

            // The cliff round each hill's top, but never drawn over a way up.
            foreach (var piece in CFCliffRim.Pieces(terrain.IsHill, low))
            {
                if (!CFPlanetRules.InBox(box, piece.Host) || plan.Ramps.ContainsKey(CFCliffRim.DrawnOn(piece)))
                    continue;

                var proto = piece.Piece switch
                {
                    CFCliffPiece.Straight => Cliffs.Straight,
                    CFCliffPiece.OuterCorner => Cliffs.OuterCorner,
                    _ => Cliffs.InnerCorner,
                };

                var uid = SpawnAttachedTo(proto, new EntityCoordinates(level, _maps.TileCenterToVector(level, piece.Host)));
                _transform.SetLocalRotation(uid, piece.Rotation);
            }
        }

        foreach (var tree in plan.Trees)
        {
            if (!CFPlanetRules.InBox(box, tree.Trunk))
                continue;

            var under = tree.OnHill ? raised : surface;
            var above = tree.OnHill ? canopy : raised;
            if (under is not { } trunkGrid || above is not { } crownGrid)
                continue;

            Place(comp.Trunks[Math.Clamp(tree.Wood, 0, comp.Trunks.Count - 1)], trunkGrid, tree.Trunk, flora: true);

            // The crown stands on floor of its own, hidden under the leaves.
            var crown = CFPlanetTerrain.Crown(tree.Trunk, comp.Terrain.CrownRadius);
            var floor = new List<(Vector2i, Tile)>();
            foreach (var leaf in crown)
            {
                if (_biome.TryGetTile(leaf, layers, comp.Seed, (Entity<MapGridComponent>?) null, out var tile))
                    floor.Add((leaf, tile.Value));
            }

            _maps.SetTiles(crownGrid, crownGrid.Comp, floor);
            foreach (var leaf in crown)
            {
                Place(tree.Autumn ? comp.AutumnLeaves : comp.Leaves, crownGrid, leaf, flora: false);
            }
        }

        // The hills' tops grow the meadow's own plants, but not where a trunk stands.
        if (raised is { } plateau)
        {
            var trunks = new HashSet<Vector2i>();
            foreach (var tree in plan.Trees)
            {
                if (tree.OnHill)
                    trunks.Add(tree.Trunk);
            }

            Grow(comp, plateau, tops, trunks.Contains);
        }
    }

    /// <summary>A hill's wall: dirt where it shows, stone inside, now and then an ore vein.</summary>
    private static EntProtoId Wall(CFPlanetBelowComponent comp, CFPlanetTerrain terrain, Vector2i tile)
    {
        if (terrain.IsEdge(tile))
            return comp.HillEdge;

        if (comp.Ores.Count > 0 && terrain.Roll(tile, 41) < comp.Terrain.OreChance)
            return comp.Ores[(int) (terrain.Roll(tile, 42) * comp.Ores.Count) % comp.Ores.Count];

        return comp.HillStone;
    }

    /// <summary>Spawns something anchored on a tile of a grid.</summary>
    private void Place(EntProtoId proto, Entity<MapGridComponent> grid, Vector2i tile, bool flora, Angle rotation = default)
    {
        var uid = Spawn(proto, _maps.GridTileToLocal(grid, grid.Comp, tile));
        var xform = Transform(uid);
        if (rotation != Angle.Zero)
            _transform.SetLocalRotation(uid, rotation, xform);

        if (!xform.Anchored)
            _transform.AnchorEntity((uid, xform), grid, tile);

        if (flora)
            EnsureComp<CFPlanetFloraComponent>(uid);
    }
}
