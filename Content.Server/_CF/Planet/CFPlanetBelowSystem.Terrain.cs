using Content.Shared.CF.Planet;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Planet;

/// <summary>
/// Raises the hills and grows the trees of the planet below (stage 2), one chunk at a time with the ground. A hill is
/// a block of walls on the surface, dirt at its edge and stone inside, with the meadow on its top on the grid a level
/// up; each tier above the first is walls on the level under its top, and its top a level higher. Every tile beside higher ground has a
/// dirt-cliff slope climbing onto it, so each tier is ringed by a bank of earth that can be walked up anywhere. A tree
/// is a wooden trunk with a crown of leaves a level above it. <see cref="CFPlanetTerrain"/> plans it all.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    /// <summary>The grid a number of levels above the surface: 0 is the surface itself.</summary>
    private Entity<MapGridComponent>? GridAt(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, int level)
    {
        EntityUid? uid = level == 0 ? surface.Owner
            : level >= 1 && level <= comp.LevelGrids.Count ? comp.LevelGrids[level - 1]
            : null;

        return uid is { } grid && TryComp(grid, out MapGridComponent? gridComp) ? (grid, gridComp) : null;
    }

    /// <summary>What <paramref name="plan"/> puts in <paramref name="box"/>, a chunk of the region it was made for.</summary>
    public void Raise(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, CFPlanetTerrain terrain,
        CFRegionTerrain plan, Box2i box)
    {
        var layers = _prototypes.Index(comp.Surface).Layers;
        var caveFloor = new Tile(_prototypes.Index(comp.CaveFloor).TileId);

        // Floor laid on each level above the surface, and which of it is a tier's top, to grow plants on.
        var floors = new Dictionary<int, List<(Vector2i Index, Tile Tile)>>();
        var tops = new Dictionary<int, List<(Vector2i Index, Tile Tile)>>();
        var walls = new List<(int Level, Vector2i Tile, EntProtoId Proto)>();
        var caveTiles = new List<(Vector2i Index, Tile Tile)>();

        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                var height = plan.HeightOf(tile);
                if (height == 0)
                    continue;

                if (!_biome.TryGetTile(tile, layers, comp.Seed, (Entity<MapGridComponent>?) null, out var ground))
                    continue;

                if (plan.Caves.Contains(tile))
                    caveTiles.Add((tile, caveFloor));
                else
                    walls.Add((0, tile, Wall(comp, terrain, tile, 1)));

                // Each tier under the top is walls on its level, standing on floor of their own.
                for (var level = 1; level < height; level++)
                {
                    Add(floors, level, (tile, ground.Value));
                    walls.Add((level, tile, Wall(comp, terrain, tile, level + 1)));
                }

                if (height == 1 && plan.Pits.Contains(tile))
                    continue;

                Add(floors, height, (tile, ground.Value));
                Add(tops, height, (tile, ground.Value));
            }
        }

        _maps.SetTiles(surface, surface.Comp, caveTiles);
        foreach (var (level, laid) in floors)
        {
            if (GridAt(comp, surface, level) is { } grid)
                _maps.SetTiles(grid, grid.Comp, laid);
        }

        foreach (var (level, tile, proto) in walls)
        {
            if (GridAt(comp, surface, level) is { } grid)
                Place(proto, grid, tile, flora: false);
        }

        foreach (var (tile, slope) in plan.Slopes)
        {
            if (!CFPlanetRules.InBox(box, tile) || GridAt(comp, surface, slope.Level) is not { } grid)
                continue;

            var proto = slope.Piece switch
            {
                CFSlopePiece.Straight => comp.Ramp,
                CFSlopePiece.Outer => comp.RampCorner,
                _ => comp.RampInner,
            };

            Place(proto, grid, tile, flora: false, slope.Rotation);
        }

        var trunks = new HashSet<(int, Vector2i)>();
        foreach (var tree in plan.Trees)
        {
            if (!CFPlanetRules.InBox(box, tree.Trunk) || GridAt(comp, surface, tree.Level) is not { } trunkGrid ||
                GridAt(comp, surface, tree.Level + 1) is not { } crownGrid)
            {
                continue;
            }

            Place(comp.Trunks[Math.Clamp(tree.Wood, 0, comp.Trunks.Count - 1)], trunkGrid, tree.Trunk, flora: true);
            trunks.Add((tree.Level, tree.Trunk));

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

        // The tops grow the meadow's own plants, but not where a trunk or a slope stands.
        foreach (var (level, laid) in tops)
        {
            if (GridAt(comp, surface, level) is not { } grid)
                continue;

            Grow(comp, grid, laid, tile => trunks.Contains((level, tile)) || plan.Slopes.ContainsKey(tile));
        }
    }

    private static void Add<T>(Dictionary<int, List<T>> lists, int level, T item)
    {
        if (!lists.TryGetValue(level, out var list))
        {
            list = new List<T>();
            lists[level] = list;
        }

        list.Add(item);
    }

    /// <summary>A tier's wall: dirt where it shows at that tier's edge, stone inside, now and then an ore vein.</summary>
    private static EntProtoId Wall(CFPlanetBelowComponent comp, CFPlanetTerrain terrain, Vector2i tile, int tier)
    {
        if (terrain.IsEdge(tile, tier))
            return comp.HillEdge;

        if (comp.Ores.Count > 0 && terrain.Roll(tile, 41 + tier) < comp.Terrain.OreChance)
            return comp.Ores[(int) (terrain.Roll(tile, 42 + tier * 7) * comp.Ores.Count) % comp.Ores.Count];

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
