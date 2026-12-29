using Content.Server.CF.Adventure;
using Content.Shared.CF.Airship;
using System.Numerics;
using Content.Shared.CF.Adventure;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Airship;

/// <summary>
/// The airship yard console: a crew picks an airship and it is loaded into the nearest empty sky beside the grid the
/// console stands on, flush against its edge, so they can walk aboard.
/// </summary>
public sealed partial class CFAirshipYardSystem : EntitySystem
{
    [Dependency] private CFAirshipNavigatorSystem _navigators = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFAirshipBerthSystem _berths = default!;

    [SubscribeLocalEvent]
    private void OnCall(Entity<CFAirshipYardComponent> ent, ref CFAirshipYardCallMessage args)
    {
        // Tied to the player, not the character: a new character after a respawn still has the old one's airship.
        NetUserId? player = TryComp(args.Actor, out ActorComponent? actor) ? actor.PlayerSession.UserId : null;
        TryCall(ent, args.Airship, args.Actor, player, out _);
    }

    /// <summary>
    /// Loads the airship beside the console's grid, as <paramref name="player"/>'s. A player who called one that still
    /// exists gets no other, at any console. Says why not to <paramref name="user"/>.
    /// </summary>
    public bool TryCall(
        Entity<CFAirshipYardComponent> ent,
        ProtoId<CFAirshipPrototype> id,
        EntityUid? user,
        NetUserId? player,
        out EntityUid airship)
    {
        airship = default;

        // The id comes from a player's client: it may name nothing.
        if (!_prototypes.TryIndex(id, out var proto))
            return false;

        if (player != null && HasAirship(player.Value))
            return Refuse(ent, user, "cf-airship-yard-has-ship");

        var xform = Transform(ent);
        if (xform.GridUid is not { } home || xform.MapUid is not { } map || !TryComp(home, out MapGridComponent? homeGrid))
            return Refuse(ent, user, "cf-airship-yard-no-ground");

        if (!_berths.TryLoad(proto.Path, out var loaded, out var scratch))
        {
            Log.Error($"Airship yard {ToPrettyString(ent)}: {proto.Path} is not a file with one grid.");
            return Refuse(ent, user, "cf-airship-yard-no-room");
        }

        var ship = loaded.Value;
        var console = _maps.TileIndicesFor(home, homeGrid, xform.Coordinates);
        if (!TryFindBerth((home, homeGrid), xform.MapID, console, ship, ent.Comp.SearchTiles, out var position, out var rotation))
        {
            _maps.DeleteMap(scratch);
            return Refuse(ent, user, "cf-airship-yard-no-room");
        }

        _transform.SetCoordinates(ship.Owner, Transform(ship.Owner), new EntityCoordinates(map, position), rotation);
        _maps.DeleteMap(scratch);

        if (player != null)
            EnsureComp<CFCalledAirshipComponent>(ship.Owner).Player = player.Value;

        airship = ship.Owner;

        if (user != null)
            _popup.PopupEntity(Loc.GetString("cf-airship-yard-called", ("ship", Loc.GetString(proto.Name))), ent, user.Value);

        return true;
    }

    /// <summary>
    /// As <see cref="TryFindRoom"/>, giving where in the world the airship's grid goes and how it is turned there.
    /// </summary>
    public bool TryFindBerth(
        Entity<MapGridComponent> home,
        MapId mapId,
        Vector2i console,
        Entity<MapGridComponent> ship,
        int searchTiles,
        out Vector2 position,
        out Angle rotation)
    {
        position = default;
        rotation = Angle.Zero;
        if (!TryFindRoom(home, mapId, console, ship, searchTiles, out var local, out var turn))
            return false;

        // The spot is worked out on the home grid, which a round may have turned and shifted with its whole map.
        var (_, homeRotation, homeMatrix) = _transform.GetWorldPositionRotationMatrix(home);
        rotation = homeRotation + turn;
        position = Vector2.Transform(local, homeMatrix) - rotation.RotateVec(ship.Comp.LocalAABB.Center);
        return true;
    }

    /// <summary>Whether an airship this player called from a yard console still exists.</summary>
    public bool HasAirship(NetUserId player)
    {
        var ships = AllEntityQuery<CFCalledAirshipComponent>();
        while (ships.MoveNext(out var called))
        {
            if (called.Player == player)
                return true;
        }

        return false;
    }

    private bool Refuse(EntityUid console, EntityUid? user, string message)
    {
        if (user != null)
            _popup.PopupEntity(Loc.GetString(message), console, user.Value);

        return false;
    }

    /// <summary>
    /// Finds where the middle of the airship's tiles goes, in the home grid's own coordinates, and how far it is
    /// turned: the spot nearest the console, in any of the four quarter turns, where none of its tiles lies over a
    /// tile of the home grid, one of them has the home grid's floor right beside it, no other grid is in the way and
    /// nothing hangs in the sky there.
    /// </summary>
    public bool TryFindRoom(
        Entity<MapGridComponent> home,
        MapId mapId,
        Vector2i console,
        Entity<MapGridComponent> ship,
        int searchTiles,
        out Vector2 local,
        out Angle turn)
    {
        local = default;
        turn = Angle.Zero;

        var centre = ship.Comp.LocalAABB.Center;
        var tiles = new List<Vector2>();
        var enumerator = _maps.GetAllTiles(ship, ship.Comp);
        while (enumerator.MoveNext(out var tile))
        {
            tiles.Add(new Vector2(tile.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f) - centre);
        }

        if (tiles.Count == 0)
            return false;

        // Each quarter turn's tile centres round the middle, and the half tile that lines them up with the home grid.
        var turned = new List<(Angle Turn, Vector2 Shift, List<Vector2> Tiles)>();
        for (var quarter = 0; quarter < 4; quarter++)
        {
            var angle = Angle.FromDegrees(quarter * 90);
            var rotated = new List<Vector2>(tiles.Count);
            foreach (var tile in tiles)
            {
                var spot = angle.RotateVec(tile);
                rotated.Add(new Vector2(MathF.Round(spot.X * 2f) / 2f, MathF.Round(spot.Y * 2f) / 2f));
            }

            var first = rotated[0];
            var shift = new Vector2(0.5f - (first.X - MathF.Floor(first.X)), 0.5f - (first.Y - MathF.Floor(first.Y)));
            turned.Add((angle, shift, rotated));
        }

        var offsets = new List<Vector2i>();
        for (var x = -searchTiles; x <= searchTiles; x++)
        {
            for (var y = -searchTiles; y <= searchTiles; y++)
            {
                offsets.Add(new Vector2i(x, y));
            }
        }

        offsets.Sort((a, b) => a.LengthSquared.CompareTo(b.LengthSquared));

        var homeMatrix = _transform.GetWorldMatrix(home);
        var near = new List<Entity<MapGridComponent>>();

        foreach (var offset in offsets)
        {
            foreach (var (angle, shift, rotated) in turned)
            {
                var middle = new Vector2(console.X + offset.X, console.Y + offset.Y) + shift;
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                var free = true;
                var flush = false;

                foreach (var tile in rotated)
                {
                    var spot = middle + tile;
                    var indices = new Vector2i((int) MathF.Floor(spot.X), (int) MathF.Floor(spot.Y));
                    if (!_maps.GetTileRef(home, home.Comp, indices).Tile.IsEmpty)
                    {
                        free = false;
                        break;
                    }

                    // A tile with the home grid's floor right beside it is where the crew steps aboard.
                    flush = flush
                            || !_maps.GetTileRef(home, home.Comp, indices + Vector2i.Up).Tile.IsEmpty
                            || !_maps.GetTileRef(home, home.Comp, indices + Vector2i.Down).Tile.IsEmpty
                            || !_maps.GetTileRef(home, home.Comp, indices + Vector2i.Left).Tile.IsEmpty
                            || !_maps.GetTileRef(home, home.Comp, indices + Vector2i.Right).Tile.IsEmpty;

                    min = Vector2.Min(min, spot - new Vector2(0.5f, 0.5f));
                    max = Vector2.Max(max, spot + new Vector2(0.5f, 0.5f));
                }

                if (!free || !flush)
                    continue;

                // A little smaller than the hull, so what stands on the home grid's edge beside it does not count.
                var box = homeMatrix.TransformBox(new Box2(min, max).Enlarged(-0.1f));

                near.Clear();
                _maps.FindGridsIntersecting(mapId, box, ref near);
                if (near.Exists(grid => grid.Owner != home.Owner))
                    continue;

                // Nor where an airship that is away will come back to.
                if (_navigators.Held(mapId, box, ship.Owner))
                    continue;

                if (SkyIsBlocked(mapId, box))
                    continue;

                local = middle;
                turn = angle;
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether something that is on no grid hangs in the sky there, such as a mapped cliff face.</summary>
    private bool SkyIsBlocked(MapId mapId, Box2 box)
    {
        foreach (var uid in _lookup.GetEntitiesIntersecting(mapId, box, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (HasComp<MapGridComponent>(uid) || HasComp<MapComponent>(uid))
                continue;

            if (Transform(uid).GridUid == null)
                return true;
        }

        return false;
    }
}
