using Content.Shared.CF.Gathering;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.Terrain;

/// <summary>
/// Which of the rules' terrains a creature stands in. The game has no map of terrains, so this reads them off the floor,
/// the roof, and the water, trees and rocks close by. A place can be more than one.
/// </summary>
public sealed partial class CFSurroundingsSystem : EntitySystem
{
    /// <summary>How far to look for water, trees and rocks, in tiles.</summary>
    public const int Range = 5;

    private const int ShoreRange = 2;
    private const int TreesForForest = 3;
    private const int RocksForMountain = 3;

    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;

    public bool IsIn(EntityUid uid, CFFavoredTerrain terrain) => Around(uid).Contains(terrain);

    public HashSet<CFFavoredTerrain> Around(EntityUid uid)
    {
        var found = new HashSet<CFFavoredTerrain>();
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return found;

        var here = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var roofed = TryComp(gridUid, out RoofComponent? roof) && _roof.IsRooved((gridUid, grid, roof), here);
        var floor = _map.TryGetTileRef(gridUid, grid, here, out var tile) ? _tiles[tile.Tile.TypeId].ID : string.Empty;

        var shore = false;
        var water = false;
        for (var x = -Range; x <= Range; x++)
        {
            for (var y = -Range; y <= Range; y++)
            {
                if (!_water.OpenWater(gridUid, grid, here + new Vector2i(x, y)))
                    continue;

                water = true;
                shore |= Math.Max(Math.Abs(x), Math.Abs(y)) <= ShoreRange;
            }
        }

        var trees = 0;
        var rocks = 0;
        foreach (var work in _lookup.GetEntitiesInRange<CFWorkableComponent>(xform.Coordinates, Range))
        {
            if (work.Comp.Kind == CFToolWork.Chop)
                trees++;
            else
                rocks++;
        }

        var grass = floor.Contains("Grass");
        var wild = grass || floor.Contains("Dirt") || floor.Contains("Mycelium");
        if (shore)
            found.Add(CFFavoredTerrain.Aquatic);
        if (floor.Contains("Snow") || floor.EndsWith("Ice"))
            found.Add(CFFavoredTerrain.Arctic);
        if (floor == "CFFloorSand" && !water)
            found.Add(CFFavoredTerrain.Desert);
        if (roofed)
        {
            // A wooden floor under a roof is a house.
            if (!floor.Contains("Wood") && !floor.Contains("Planks"))
                found.Add(CFFavoredTerrain.Underground);
            return found;
        }

        if (trees >= TreesForForest)
            found.Add(CFFavoredTerrain.Forest);
        else if (grass)
            found.Add(CFFavoredTerrain.Plains);
        if (rocks >= RocksForMountain)
            found.Add(CFFavoredTerrain.Mountain);
        if (water && wild)
            found.Add(CFFavoredTerrain.Swamp);
        if (xform.MapUid is { } map && HasComp<CFVoidComponent>(map) && !HasComp<BiomeComponent>(map))
            found.Add(CFFavoredTerrain.Sky);

        return found;
    }
}
