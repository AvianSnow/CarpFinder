using Content.Shared.CF.Adventure;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Adventure;
using Content.Server.Decals;
using Content.Server.Shuttles.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Decals;
using Content.Shared.Gravity;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Server.CF.ZLevels.Mapping;

/// <summary>
/// Makes a z-level part of the world, for the mapping commands and the round start. Every grid on the level that is
/// not an airship is anchored (<see cref="CFAnchoredGridComponent"/>), so a ship that rams a floor or a patch of
/// roof stops against it. A level that is itself a grid is first turned into a map holding a grid, because the
/// engine never checks a ship against a map-grid and ships flew through it. Optionally every grid gets air.
/// </summary>
public sealed partial class CFZLevelSettleSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private CFAnchoredGridSystem _anchor = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    /// <summary>
    /// Settles one level map. Returns how many grids were anchored, and whether the map had to stop being a grid.
    /// With <paramref name="ungrid"/> a map that is its own grid becomes a map holding one, unless it is a planet
    /// (it has a biome), whose ground has to stay the map.
    /// </summary>
    public (int Anchored, bool Ungridded) Settle(EntityUid map, bool fillAir, bool ungrid)
    {
        if (!TryComp(map, out MapComponent? mapComp))
            return (0, false);

        var ungridded = ungrid && HasComp<MapGridComponent>(map) && !HasComp<BiomeComponent>(map)
            && Ungrid(map, mapComp.MapId);

        var ships = ShipGrids();
        var grids = new List<Entity<MapGridComponent>>();
        foreach (var grid in _maps.GetAllGrids(mapComp.MapId))
        {
            if (grid.Owner != map && !ships.Contains(grid.Owner))
                grids.Add(grid);
        }

        foreach (var grid in grids)
        {
            _anchor.Anchor(grid);
            if (fillAir)
                FillAir(grid);
        }

        return (grids.Count, ungridded);
    }

    /// <summary>
    /// Anchors the grids a level brought when it was loaded for a round, airships apart. A level saved before its
    /// grids were anchored, or with a patch of roof painted after, is held still all the same. A map that is its
    /// own grid (a planet level) is left as it is.
    /// </summary>
    public void AnchorLoaded(EntityUid map, IEnumerable<Entity<MapGridComponent>> grids)
    {
        var ships = ShipGrids();
        foreach (var grid in grids)
        {
            if (grid.Owner != map && !ships.Contains(grid.Owner))
                _anchor.Anchor(grid);
        }
    }

    /// <summary>Grids with a helm on them are airships, which must stay free to fly.</summary>
    private HashSet<EntityUid> ShipGrids()
    {
        var ships = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                ships.Add(grid);
        }

        return ships;
    }

    /// <summary>Every floor tile of the grid gets standard air, as stock's fixgridatmos gives it.</summary>
    public void FillAir(Entity<MapGridComponent> grid)
    {
        var atmos = EnsureComp<GridAtmosphereComponent>(grid);
        EnsureComp<GasTileOverlayComponent>(grid);
        _atmos.RebuildGridAtmosphere((grid, atmos, grid.Comp));
    }

    /// <summary>
    /// Moves a map-grid's tiles, decals, roof, gravity and everything on it onto a new grid at the map's origin,
    /// then takes the grid off the map. Returns false when the map had no tiles, and was left as it was.
    /// </summary>
    private bool Ungrid(EntityUid map, MapId mapId)
    {
        var oldGrid = Comp<MapGridComponent>(map);

        var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
        var tileEnum = _maps.GetAllTiles(map, oldGrid);
        while (tileEnum.MoveNext(out var tileRef))
        {
            tiles.Add((tileRef.Value.GridIndices, tileRef.Value.Tile));
        }

        if (tiles.Count == 0)
            return false;

        var newGrid = _maps.CreateGridEntity(mapId);
        _maps.SetTiles(newGrid, tiles);

        // Gravity first, so nothing set down on the new grid floats. The sky map has none of its own.
        var gravity = EnsureComp<GravityComponent>(newGrid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(newGrid, gravity);

        // Roofed tiles stay roofed. Without a Roof component stock would give the new grid an implicit roof
        // over all of it.
        var newRoof = EnsureComp<RoofComponent>(newGrid);
        RemComp<ImplicitRoofComponent>(newGrid);
        if (TryComp(map, out RoofComponent? oldRoof))
        {
            foreach (var (indices, _) in tiles)
            {
                if (_roofs.IsRooved((map, oldGrid, oldRoof), indices))
                    _roofs.SetRoof((newGrid, newGrid.Comp, newRoof), indices, true);
            }
        }

        // Children of the map move to the same place on the grid, which sits at the origin unturned.
        var children = new List<EntityUid>();
        var childEnum = Transform(map).ChildEnumerator;
        while (childEnum.MoveNext(out var child))
        {
            if (child != newGrid.Owner && !HasComp<MapGridComponent>(child))
                children.Add(child);
        }

        foreach (var child in children)
        {
            var xform = Transform(child);
            var anchored = xform.Anchored;
            var rotation = xform.LocalRotation;
            var position = xform.LocalPosition;

            _xforms.SetCoordinates(child, new EntityCoordinates(newGrid, position));
            _xforms.SetLocalRotation(child, rotation);
            if (anchored)
                _xforms.AnchorEntity(child);
        }

        // Decals keep their grid-local place.
        var bounds = oldGrid.LocalAABB.Enlarged(2f);
        foreach (var (_, decal) in _decals.GetDecalsIntersecting(map, bounds))
        {
            var at = new EntityCoordinates(newGrid, decal.Coordinates + new Vector2(0.5f, 0.5f));
            _decals.TryAddDecal(decal, at, out _);
        }

        // What made the map a grid goes, leaving a plain map.
        RemComp<GridAtmosphereComponent>(map);
        RemComp<GasTileOverlayComponent>(map);
        RemComp<DecalGridComponent>(map);
        RemComp<RoofComponent>(map);
        RemComp<GravityComponent>(map);
        RemComp<MapGridComponent>(map);

        _meta.SetEntityName(newGrid, "level grid");
        return true;
    }
}
