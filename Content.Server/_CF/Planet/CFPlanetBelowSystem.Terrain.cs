using System.Linq;
using Content.Server.CF.ZLevels.Roof;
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
    /// <summary>
    /// The cell of a level above the surface that holds a world tile. The levels above the ground are cut into grids
    /// of <see cref="CFPlanetBelowComponent.LevelCellSize"/> tiles a side, counted from the planet's middle as regions
    /// are, so no grid's state grows past what the engine can send a client at once.
    /// </summary>
    public static Vector2i CellOf(CFPlanetBelowComponent comp, Vector2i world)
    {
        return CFPlanetRules.RegionOf(world - comp.Centre, comp.LevelCellSize);
    }

    /// <summary>The world tile a cell's grid stands at: its tile (0, 0).</summary>
    public static Vector2i CellOrigin(CFPlanetBelowComponent comp, Vector2i cell)
    {
        return comp.Centre + cell * comp.LevelCellSize;
    }

    /// <summary>The grid of a cell of a level above the surface (1 the first), made when asked for.</summary>
    private Entity<MapGridComponent>? CellGrid(CFPlanetBelowComponent comp, int level, Vector2i cell, bool create = true)
    {
        if (level < 1 || level > comp.LevelMaps.Count)
            return null;

        if (comp.Cells.TryGetValue((level, cell), out var uid) && TryComp(uid, out MapGridComponent? found))
            return (uid, found);

        if (!create || !TryComp(comp.LevelMaps[level - 1], out MapComponent? map))
            return null;

        var made = LevelGrid(comp.LevelMaps[level - 1], map.MapId, CellOrigin(comp, cell));
        comp.Cells[(level, cell)] = made;
        return made;
    }

    /// <summary>
    /// The grid a world tile of a level stands on, and its index there. Level 0 is the surface, whose tiles are the
    /// world's. With <paramref name="owner"/>, the cell is that one whatever the tile, so a tree's whole crown is on
    /// the grid of its trunk's cell and comes and goes with it.
    /// </summary>
    private (Entity<MapGridComponent> Grid, Vector2i Tile)? Spot(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface,
        int level, Vector2i world, bool create = true, Vector2i? owner = null)
    {
        if (level == 0)
            return (surface, world);

        var cell = owner ?? CellOf(comp, world);
        if (CellGrid(comp, level, cell, create) is not { } grid)
            return null;

        return (grid, world - CellOrigin(comp, cell));
    }

    /// <summary>
    /// The grid a world tile of a level stands on and its index there, when there is one: level 0 is the surface, and
    /// a level above has a grid only in the cells something was laid in.
    /// </summary>
    public bool TryLevelTile(CFPlanetBelowComponent comp, int level, Vector2i world, out Entity<MapGridComponent> grid,
        out Vector2i tile)
    {
        grid = default;
        tile = default;
        if (level == 0)
        {
            if (comp.SurfaceMap is not { } surface || !TryComp(surface, out MapGridComponent? surfaceGrid))
                return false;

            grid = (surface, surfaceGrid);
            tile = world;
            return true;
        }

        var cell = CellOf(comp, world);
        if (CellGrid(comp, level, cell, create: false) is not { } found)
            return false;

        grid = found;
        tile = world - CellOrigin(comp, cell);
        return true;
    }

    /// <summary>Lays tiles, given by world tile, on a level: each on the grid of its cell.</summary>
    private void SetLevelTiles(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, int level,
        IEnumerable<(Vector2i World, Tile Tile)> tiles, Vector2i? owner = null)
    {
        var byGrid = new Dictionary<EntityUid, (Entity<MapGridComponent> Grid, List<(Vector2i, Tile)> Tiles)>();
        foreach (var (world, tile) in tiles)
        {
            if (Spot(comp, surface, level, world, owner: owner) is not { } spot)
                continue;

            if (!byGrid.TryGetValue(spot.Grid.Owner, out var entry))
            {
                entry = (spot.Grid, new List<(Vector2i, Tile)>());
                byGrid[spot.Grid.Owner] = entry;
            }

            entry.Tiles.Add((spot.Tile, tile));
        }

        foreach (var (grid, list) in byGrid.Values)
        {
            _maps.SetTiles(grid, grid.Comp, list);
        }
    }

    /// <summary>Spawns something anchored on a world tile of a level.</summary>
    private void PlaceOn(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, int level, Vector2i world,
        EntProtoId proto, bool flora, Angle rotation = default, Vector2i? owner = null)
    {
        if (Spot(comp, surface, level, world, owner: owner) is { } spot)
            Place(proto, spot.Grid, spot.Tile, flora, rotation);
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

                if (!TryGround(comp, layers, tile, out var ground))
                    continue;

                if (plan.Caves.Contains(tile))
                    caveTiles.Add((tile, caveFloor));
                else
                    walls.Add((0, tile, Wall(comp, terrain, tile, 1)));

                // Each tier under the top is walls on its level, standing on floor of their own.
                for (var level = 1; level < height; level++)
                {
                    Add(floors, level, (tile, ground));
                    walls.Add((level, tile, Wall(comp, terrain, tile, level + 1)));
                }

                if (height == 1 && plan.Pits.Contains(tile))
                    continue;

                Add(floors, height, (tile, ground));
                Add(tops, height, (tile, ground));
            }
        }

        _maps.SetTiles(surface, surface.Comp, caveTiles);
        foreach (var (level, laid) in floors)
        {
            SetLevelTiles(comp, surface, level, laid);
        }

        foreach (var (level, tile, proto) in walls)
        {
            PlaceOn(comp, surface, level, tile, proto, flora: false);
        }

        foreach (var (tile, slope) in plan.Slopes)
        {
            if (!CFPlanetRules.InBox(box, tile) || slope.Level > comp.LevelMaps.Count)
                continue;

            var proto = slope.Piece switch
            {
                CFSlopePiece.Straight => comp.Ramp,
                CFSlopePiece.Outer => comp.RampCorner,
                _ => comp.RampInner,
            };

            PlaceOn(comp, surface, slope.Level, tile, proto, flora: false, slope.Rotation);
        }

        var trunks = new HashSet<(int, Vector2i)>();
        foreach (var tree in plan.Trees)
        {
            if (!CFPlanetRules.InBox(box, tree.Trunk) || tree.Level > comp.LevelMaps.Count ||
                tree.Level + 1 > comp.LevelMaps.Count)
            {
                continue;
            }

            PlaceOn(comp, surface, tree.Level, tree.Trunk, comp.Trunks[Math.Clamp(tree.Wood, 0, comp.Trunks.Count - 1)], flora: true);
            trunks.Add((tree.Level, tree.Trunk));

            // The crown stands on floor of its own, hidden under the leaves, all of it on the grid of the trunk's
            // cell: a crown that reaches over a cell's edge is not cut in two when one of the cells goes.
            var owner = CellOf(comp, tree.Trunk);
            var crown = CFPlanetTerrain.Crown(tree.Trunk, comp.Terrain.CrownRadius);
            var floor = new List<(Vector2i, Tile)>();
            foreach (var leaf in crown)
            {
                if (TryGround(comp, layers, leaf, out var tile))
                    floor.Add((leaf, tile));
            }

            // Leaves let the daylight through and keep the rain off: the ground under a tree is not roofed.
            foreach (var (leaf, _) in floor)
            {
                if (Spot(comp, surface, tree.Level + 1, leaf, owner: owner) is { } spot)
                    EnsureComp<CFZLevelLightThroughComponent>(spot.Grid).Tiles.Add(spot.Tile);
            }

            SetLevelTiles(comp, surface, tree.Level + 1, floor, owner);
            foreach (var leaf in crown)
            {
                PlaceOn(comp, surface, tree.Level + 1, leaf, tree.Autumn ? comp.AutumnLeaves : comp.Leaves, flora: false, owner: owner);
            }
        }

        // The tops grow the meadow's own plants, but not where a trunk or a slope stands.
        foreach (var (level, laid) in tops)
        {
            foreach (var group in laid.GroupBy(t => CellOf(comp, t.Index)))
            {
                if (CellGrid(comp, level, group.Key) is not { } grid)
                    continue;

                Grow(comp, grid, group.ToList(), tile => trunks.Contains((level, tile)) || plan.Slopes.ContainsKey(tile),
                    CellOrigin(comp, group.Key));
            }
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
