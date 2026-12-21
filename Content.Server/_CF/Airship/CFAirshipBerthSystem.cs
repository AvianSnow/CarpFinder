using Content.Server.CF.Adventure;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Shuttles.Systems;
using Content.Shared.CF.Adventure;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server.CF.Airship;

/// <summary>
/// Moors an airship at each <see cref="CFAirshipBerthComponent"/> marker as its map starts. Stock's
/// <c>GridSpawn</c> only sets a grid somewhere near the station, and its <c>GridFill</c> needs a docking port on
/// both sides, which a small airship has not got.
/// </summary>
public sealed partial class CFAirshipBerthSystem : EntitySystem
{
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFAirshipBerthComponent> ent, ref MapInitEvent args)
    {
        TryMoor(ent, out _);
    }

    /// <summary>Loads the berth's airship and sets it on the marker. False when the file is not one grid.</summary>
    public bool TryMoor(Entity<CFAirshipBerthComponent> ent, out EntityUid airship)
    {
        airship = default;
        var xform = Transform(ent);
        if (xform.MapUid is not { } map)
            return false;

        if (!TryLoad(ent.Comp.Path, out var loaded, out var scratch))
        {
            Log.Error($"Airship berth {ToPrettyString(ent)}: {ent.Comp.Path} is not a file with one grid.");
            return false;
        }

        var grid = loaded.Value;
        var rotation = _transform.GetWorldRotation(xform);
        var centre = grid.Comp.LocalAABB.Center;
        var position = _transform.GetWorldPosition(xform) - rotation.RotateVec(centre);

        _transform.SetCoordinates(grid.Owner, Transform(grid.Owner), new EntityCoordinates(map, position), rotation);
        _maps.DeleteMap(scratch);

        airship = grid.Owner;
        ent.Comp.Airship = airship;
        ClearBerth(xform.MapID, grid, _transform.GetWorldMatrix(grid.Owner).TransformBox(grid.Comp.LocalAABB));
        return true;
    }

    /// <summary>
    /// Loads a saved airship onto a scratch map of its own. The caller moves the grid to where it goes and then
    /// deletes the scratch map. Loaded apart because the map it is meant for may be in the middle of its own map
    /// init, as stock's grid fill does. A file saved with savemap holds a map round the grid, and one saved with
    /// savegrid does not, so neither category is asked for.
    /// </summary>
    public bool TryLoad(ResPath path, [NotNullWhen(true)] out Entity<MapGridComponent>? grid, out MapId scratch)
    {
        grid = null;
        _maps.CreateMap(out scratch);
        var options = new MapLoadOptions
        {
            MergeMap = scratch,
            DeserializationOptions = DeserializationOptions.Default,
        };

        if (!_loader.TryLoadGeneric(path, out var result, options) || result.Grids.Count != 1)
        {
            _maps.DeleteMap(scratch);
            return false;
        }

        grid = result.Grids.First();
        return true;
    }

    /// <summary>
    /// Stock's grid spawn sets its ruins near the station before the map inits, so before any airship is moored,
    /// and one may lie on a berth. Whatever floats within <see cref="FlightRoom"/> of the airship, and is neither
    /// the station nor another berth's airship, is set down again clear of every grid.
    /// </summary>
    private void ClearBerth(MapId mapId, Entity<MapGridComponent> airship, Box2 bounds)
    {
        var near = new List<Entity<MapGridComponent>>();
        _maps.FindGridsIntersecting(mapId, bounds.Enlarged(FlightRoom), ref near);

        foreach (var other in near)
        {
            if (other.Owner == airship.Owner || HasComp<BecomesStationComponent>(other) || HasComp<StationMemberComponent>(other))
                continue;

            if (IsMoored(other))
                continue;

            _shuttle.TryFTLProximity(other.Owner, airship.Owner);
        }
    }

    private bool IsMoored(EntityUid grid)
    {
        var berths = AllEntityQuery<CFAirshipBerthComponent>();
        while (berths.MoveNext(out var berth))
        {
            if (berth.Airship == grid)
                return true;
        }

        return false;
    }

    /// <summary>Tiles kept free of other floating grids round a moored airship, so it has room to cast off.</summary>
    private const float FlightRoom = 6f;
}
