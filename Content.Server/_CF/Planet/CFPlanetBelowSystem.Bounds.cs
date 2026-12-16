using Content.Shared.CF.Planet;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Planet;

/// <summary>
/// A voyage's world is a box: the landing field, the site and the road, grown by a margin. Nothing is queued or laid
/// outside it, and an indestructible band of earth stands along its rim on the surface and on every level grid.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    /// <summary>
    /// Fixes <see cref="CFPlanetBelowComponent.Bounds"/> from the landing field and <paramref name="areas"/> (the site,
    /// its ground, and the road between lies inside their union), and keeps hills and trees off the band. Call before
    /// the first region is queued.
    /// </summary>
    public void FixBounds(Entity<CFPlanetBelowComponent> ent, IEnumerable<Box2i> areas)
    {
        var comp = ent.Comp;
        var landing = new Box2i(comp.Centre - new Vector2i(comp.LandingRadius, comp.LandingRadius),
            comp.Centre + new Vector2i(comp.LandingRadius, comp.LandingRadius));
        var bounds = CFPlanetRules.VoyageBounds(landing, areas, comp.BoundMargin);
        comp.Bounds = bounds;

        foreach (var strip in CFPlanetRules.EdgeBand(bounds, comp.EdgeThickness))
        {
            // Grown to keep hills and trees clear of the band, but never past the bounds, where nothing is laid.
            var grown = Grown(strip, 4);
            comp.Keep.Add(new Box2i(Math.Max(grown.Left, bounds.Left), Math.Max(grown.Bottom, bounds.Bottom),
                Math.Min(grown.Right, bounds.Right), Math.Min(grown.Top, bounds.Top)));
        }
    }

    /// <summary>
    /// Where a quest's things may stand in the world on <paramref name="top"/>: on the surface, a tile the terrain
    /// leaves alone (in the site's kept ground), inside the bounds and clear of the edge band and the 4 tiles beside it.
    /// Any other grid has no such rule.
    /// </summary>
    public Func<EntityUid, Vector2i, bool> QuestGround(EntityUid top)
    {
        if (!TryComp(top, out CFPlanetBelowComponent? comp) || comp.SurfaceMap is not { } surface)
            return (_, _) => true;

        return (grid, tile) =>
        {
            if (grid != surface)
                return true;

            if (!InBounds(comp, tile))
                return false;

            var kept = comp.KeepTiles.Contains(tile);
            if (!kept)
            {
                foreach (var box in comp.Keep)
                {
                    if (CFPlanetRules.InBox(box, tile))
                    {
                        kept = true;
                        break;
                    }
                }
            }

            if (!kept)
                return false;

            if (comp.Bounds is { } bounds)
            {
                foreach (var strip in CFPlanetRules.EdgeBand(bounds, comp.EdgeThickness))
                {
                    if (CFPlanetRules.InBox(Grown(strip, 4), tile))
                        return false;
                }
            }

            return true;
        };
    }

    /// <summary>Whether a tile is inside the bounds. Always, when the world has none.</summary>
    public bool InBounds(CFPlanetBelowComponent comp, Vector2i tile)
    {
        return comp.Bounds is not { } bounds || CFPlanetRules.InBox(bounds, tile);
    }

    /// <summary>
    /// Puts the edge wall on every band tile in <paramref name="chunk"/>, on the surface and on each level grid, with
    /// the biome's ground under it where a grid has none.
    /// </summary>
    private void RaiseEdge(CFPlanetBelowComponent comp, Entity<MapGridComponent> surface, Box2i chunk)
    {
        if (comp.Bounds is not { } bounds)
            return;

        var layers = _prototypes.Index(comp.Surface).Layers;
        var grids = new List<Entity<MapGridComponent>> { surface };
        foreach (var uid in comp.LevelGrids)
        {
            if (TryComp(uid, out MapGridComponent? gridComp))
                grids.Add((uid, gridComp));
        }

        foreach (var strip in CFPlanetRules.EdgeBand(bounds, comp.EdgeThickness))
        {
            var left = Math.Max(strip.Left, chunk.Left);
            var bottom = Math.Max(strip.Bottom, chunk.Bottom);
            var right = Math.Min(strip.Right, chunk.Right);
            var top = Math.Min(strip.Top, chunk.Top);
            for (var x = left; x < right; x++)
            {
                for (var y = bottom; y < top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (!_biome.TryGetTile(tile, layers, comp.Seed, (Entity<MapGridComponent>?) null, out var ground))
                        continue;

                    foreach (var grid in grids)
                    {
                        if (!_maps.TryGetTileRef(grid, grid.Comp, tile, out var existing) || existing.Tile.IsEmpty)
                            _maps.SetTile(grid, grid.Comp, tile, ground.Value);

                        var edge = false;
                        var toDelete = new List<EntityUid>();
                        var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
                        while (anchored.MoveNext(out var found))
                        {
                            if (Prototype(found.Value)?.ID == comp.EdgeWall.Id)
                                edge = true;
                            else
                                toDelete.Add(found.Value);
                        }

                        foreach (var other in toDelete)
                        {
                            QueueDel(other);
                        }

                        if (!edge)
                            Place(comp.EdgeWall, grid, tile, flora: false);
                    }
                }
            }
        }
    }
}
