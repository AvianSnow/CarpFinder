using Content.Shared.CF.Adventure;
using System.Numerics;
using Content.Server.CF.Adventure;
using Content.Server.Station.Components;
using Content.Shared.CF.Airship;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Airship;

/// <summary>
/// The way home jumps to a fixed spot, and stock sets a grid down there whatever lies in it. So while an airship is on
/// its way back its spot is watched, and where another grid has taken it, the jump is turned to a free berth at the
/// station, or to clear sky. The dock console holds the spot meanwhile (<see cref="Held"/>).
/// </summary>
public sealed partial class CFAirshipNavigatorSystem
{
    [Dependency] private CFAirshipYardSystem _yard = default!;

    /// <summary>How far from the spot it left a returning airship looks for a station, and then for a berth at it.</summary>
    private const int BerthSearchTiles = 40;

    /// <summary>The step, and the furthest, of the search for clear sky.</summary>
    private const int SkyStep = 4;

    private const int SkyReach = 200;

    public override void Initialize()
    {
        base.Initialize();
        // The spot is changed before stock sets the grid down there.
        UpdatesBefore.Add(typeof(Content.Server.Shuttles.Systems.ShuttleSystem));
    }

    /// <summary>
    /// Whether <paramref name="box"/> lies where an airship that is away will come back to. The one asking is left out.
    /// </summary>
    public bool Held(MapId mapId, Box2 box, EntityUid except)
    {
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var navigator))
        {
            if (navigator.Voyage == CFVoyage.Home || navigator.Home is not { } home
                || !TryGetAirship(uid, out var ship) || ship.Owner == except
                || !TryComp(ship, out MapGridComponent? grid))
            {
                continue;
            }

            var target = home;
            var angle = navigator.HomeAngle;
            if (navigator.Voyage == CFVoyage.Returning && TryComp(ship, out FTLComponent? ftl))
            {
                target = ftl.TargetCoordinates;
                angle = ftl.TargetAngle;
            }
            // Still at home, in the jump's countdown: it is in the way itself.
            else if (Transform(ship).MapID == mapId)
            {
                continue;
            }

            var at = _transform.ToMapCoordinates(target);
            if (at.MapId == mapId && Footprint((ship, grid), at.Position, angle).Intersects(box))
                return true;
        }

        return false;
    }

    private static Box2 Footprint(Entity<MapGridComponent> ship, Vector2 position, Angle angle)
    {
        var box = ship.Comp.LocalAABB;
        return new Box2Rotated(box.Translated(position), angle, position).CalcBoundingBox().Enlarged(-0.1f);
    }

    /// <summary>Turns every jump home whose spot has been taken. Run each tick, before stock's arrivals.</summary>
    private void KeepReturnsClear()
    {
        // Spots already spoken for this tick, so two ships coming home together do not share one.
        var claimed = new List<Box2>();
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var navigator))
        {
            if (navigator.Voyage != CFVoyage.Returning || !TryGetAirship(uid, out var ship)
                || !TryComp(ship, out FTLComponent? ftl) || !TryComp(ship, out MapGridComponent? grid)
                || ftl.State is not (FTLState.Travelling or FTLState.Arriving))
            {
                continue;
            }

            var target = _transform.ToMapCoordinates(ftl.TargetCoordinates);
            if (target.MapId == MapId.Nullspace)
                continue;

            var airship = new Entity<MapGridComponent>(ship, grid);
            if (!Clear(airship, target.MapId, target.Position, ftl.TargetAngle, claimed)
                && TryFindSpot(airship, target, ftl.TargetAngle, claimed, out var position, out var angle))
            {
                Retarget((ship, ftl), new EntityCoordinates(_maps.GetMap(target.MapId), position), angle);
                target = new MapCoordinates(position, target.MapId);
            }

            claimed.Add(Footprint(airship, target.Position, ftl.TargetAngle));
        }
    }

    private void Retarget(Entity<FTLComponent> ship, EntityCoordinates coordinates, Angle angle)
    {
        ship.Comp.TargetCoordinates = coordinates;
        ship.Comp.TargetAngle = angle;
        Dirty(ship);

        // The outline that shows where it comes in goes with it.
        if (ship.Comp.VisualizerEntity is { } outline && !TerminatingOrDeleted(outline))
        {
            _transform.SetCoordinates(outline, coordinates);
            _transform.SetLocalRotation(outline, angle);
        }
    }

    /// <summary>Whether the airship set down here would share no tile with another grid, nor a spot another claimed.</summary>
    private bool Clear(Entity<MapGridComponent> ship, MapId mapId, Vector2 position, Angle angle, List<Box2> claimed)
    {
        var box = Footprint(ship, position, angle);
        foreach (var taken in claimed)
        {
            if (taken.Intersects(box))
                return false;
        }

        var near = new List<Entity<MapGridComponent>>();
        _maps.FindGridsIntersecting(mapId, box, ref near);
        // A ground that is the map itself is what a ship sets down on.
        near.RemoveAll(other => other.Owner == ship.Owner || HasComp<MapComponent>(other));
        if (near.Count == 0)
            return true;

        var tiles = _maps.GetAllTiles(ship, ship.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var centre = new Vector2(tile.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f) * ship.Comp.TileSize;
            var world = new MapCoordinates(position + angle.RotateVec(centre), mapId);
            foreach (var other in near)
            {
                if (_maps.TryGetTileRef(other, other.Comp, _maps.WorldToTile(other, other.Comp, world.Position), out var there)
                    && !there.Tile.IsEmpty)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// A free berth flush against the station near <paramref name="wanted"/>, where the crew can step off, and failing
    /// that the nearest clear sky.
    /// </summary>
    private bool TryFindSpot(Entity<MapGridComponent> ship, MapCoordinates wanted, Angle angle, List<Box2> claimed,
        out Vector2 position, out Angle rotation)
    {
        var middle = wanted.Position + angle.RotateVec(ship.Comp.LocalAABB.Center);
        var near = new List<Entity<MapGridComponent>>();
        _maps.FindGridsIntersecting(wanted.MapId, Box2.CenteredAround(middle, new Vector2(BerthSearchTiles * 2)), ref near);
        foreach (var station in near)
        {
            if (station.Owner == ship.Owner || HasComp<MapComponent>(station)
                || !HasComp<StationMemberComponent>(station) && !HasComp<CFAnchoredGridComponent>(station))
            {
                continue;
            }

            var console = _maps.WorldToTile(station, station.Comp, middle);
            if (_yard.TryFindBerth(station, wanted.MapId, console, ship, BerthSearchTiles, out position, out rotation)
                && Clear(ship, wanted.MapId, position, rotation, claimed))
            {
                return true;
            }
        }

        rotation = angle;
        for (var reach = SkyStep; reach <= SkyReach; reach += SkyStep)
        {
            for (var x = -reach; x <= reach; x += SkyStep)
            {
                for (var y = -reach; y <= reach; y += SkyStep)
                {
                    // The ring only: what lies inside was tried.
                    if (Math.Abs(x) != reach && Math.Abs(y) != reach)
                        continue;

                    position = wanted.Position + new Vector2(x, y);
                    if (Clear(ship, wanted.MapId, position, rotation, claimed)
                        && !Held(wanted.MapId, Footprint(ship, position, rotation), ship))
                    {
                        return true;
                    }
                }
            }
        }

        position = default;
        return false;
    }
}
