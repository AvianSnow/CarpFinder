using Content.Server.CF.Adventure;
using Content.Shared.CF.Airship;
using System.Numerics;
using Content.Server.CF.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Physics;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.Airship;

/// <summary>
/// What a helm adds to stock's shuttle console: taking the airship up or down a z-level, and a speed mode that caps
/// how fast it flies. Both are asked for from buttons on the helm's nav screen (<c>CFHelmControls</c>).
/// </summary>
public sealed partial class CFAirshipHelmSystem : EntitySystem
{
    public const string NoneUp = "cf-airship-level-none-up";
    public const string OutsideWorld = "cf-airship-outside-world";
    public const string NoneDown = "cf-airship-level-none-down";
    public const string Docked = "cf-airship-level-docked";
    public const string BlockedUp = "cf-airship-level-blocked-up";
    public const string BlockedDown = "cf-airship-level-blocked-down";
    public const string NoGround = "cf-airship-land-no-ground";
    public const string Landed = "cf-airship-land-landed";
    public const string NotLanded = "cf-airship-land-not-landed";
    public const string GroundMissing = "cf-airship-land-hole";
    public const string WayDown = "cf-airship-land-way-down";

    /// <summary>How far down Land looks for the ground.</summary>
    public const int MaxLandLevels = 16;

    /// <summary>How long a ship takes to rise or sink one level.</summary>
    public static readonly TimeSpan ClimbTime = TimeSpan.FromSeconds(3);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;
    [Dependency] private CFZLevelsSystem _levels = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private CFPlanetSystem _planets = default!;
    [Dependency] private CFPlanetBelowSystem _below = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Stock's console system listens to its own messages on this key. These three are ours alone.
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<CFAirshipLevelMessage>(OnLevel);
            subs.Event<CFAirshipSpeedMessage>(OnSpeed);
            subs.Event<CFAirshipLandMessage>(OnLand);
            subs.Event<CFAirshipVerticalInputMessage>(OnVerticalInput);
        });
    }

    private void OnOpened(Entity<ShuttleConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (Transform(ent).GridUid is { } ship)
            EnsureHelm(ship);
    }

    private void OnLevel(Entity<ShuttleConsoleComponent> ent, ref CFAirshipLevelMessage args)
    {
        TryBegin(ent, args.Actor, args.Up, out _);
    }

    private void OnLand(Entity<ShuttleConsoleComponent> ent, ref CFAirshipLandMessage args)
    {
        if (args.Land)
            TryLand(ent, args.Actor, out _);
        else
            TryTakeOff(ent, args.Actor, out _);
    }

    private void OnSpeed(Entity<ShuttleConsoleComponent> ent, ref CFAirshipSpeedMessage args)
    {
        if (Transform(ent).GridUid is { } ship)
            SetMode(ship, args.Mode);
    }

    /// <summary>
    /// Gives a ship its speed mode, Cruise to begin with. Null for a grid that is no shuttle.
    /// </summary>
    public CFAirshipHelmComponent? EnsureHelm(EntityUid ship)
    {
        if (!TryComp(ship, out ShuttleComponent? shuttle))
            return null;

        if (TryComp(ship, out CFAirshipHelmComponent? helm) && helm.FullSpeed > 0f)
            return helm;

        helm = EnsureComp<CFAirshipHelmComponent>(ship);
        helm.FullSpeed = shuttle.BaseMaxLinearVelocity;
        Apply((ship, helm), shuttle);
        return helm;
    }

    /// <summary>Sets a ship's speed mode. A value that is no mode changes nothing.</summary>
    public bool SetMode(EntityUid ship, CFAirshipSpeedMode mode)
    {
        if (!Enum.IsDefined(mode) || EnsureHelm(ship) is not { } helm)
            return false;

        if (helm.Mode == mode)
            return true;

        helm.Mode = mode;
        Dirty(ship, helm);
        Apply((ship, helm), Comp<ShuttleComponent>(ship));
        return true;
    }

    /// <summary>The top speed a mode gives this ship, in tiles a second. Never more than the ship's own.</summary>
    public static float SpeedOf(CFAirshipHelmComponent helm, CFAirshipSpeedMode mode)
    {
        return mode switch
        {
            CFAirshipSpeedMode.Docking => MathF.Min(helm.DockingSpeed, helm.FullSpeed),
            CFAirshipSpeedMode.Cruise => MathF.Min(helm.CruiseSpeed, helm.FullSpeed),
            _ => helm.FullSpeed,
        };
    }

    /// <summary>
    /// Stock's mover never pushes a piloted shuttle past its BaseMaxLinearVelocity, so the mode is that number.
    /// A ship already faster than a new, lower cap is not braked: it only gets no more push.
    /// </summary>
    private static void Apply(Entity<CFAirshipHelmComponent> ship, ShuttleComponent shuttle)
    {
        shuttle.BaseMaxLinearVelocity = SpeedOf(ship.Comp, ship.Comp.Mode);
    }

    /// <summary>
    /// Starts the helm's ship rising or sinking one level. It takes <see cref="ClimbTime"/>, and nobody steers it
    /// meanwhile. Refused where there is no level that way, while docked, and when floor or another ship is in the
    /// way there: <paramref name="refusal"/> is then the locale id of the reason, which <paramref name="user"/> is told.
    /// Sinking onto a planet's ground asks what <see cref="TryLand"/> asks.
    /// </summary>
    public bool TryBegin(EntityUid console, EntityUid? user, bool up, out string? refusal)
    {
        return TryClimb(console, user, up ? 1 : -1, out refusal);
    }

    /// <summary>
    /// Sets the helm's ship down on the ground below, however many levels down it is, in one climb: the planet
    /// below the castle or a voyage world's. Refused with no ground below, when anything on a level between is in
    /// the way (a tree's crown, a hill, a roof), and when the ground under the hull is no place to land
    /// (<see cref="GroundRefusal"/>).
    /// </summary>
    public bool TryLand(EntityUid console, EntityUid? user, out string? refusal)
    {
        refusal = null;
        if (Transform(console).MapUid is not { } map)
            return false;

        if (IsLanded(map))
            return Refuse(console, user, Landed, out refusal);

        if (GroundOffset(map) is not { } offset)
            return Refuse(console, user, NoGround, out refusal);

        return TryClimb(console, user, offset, out refusal);
    }

    /// <summary>
    /// Lifts the helm's ship off the ground to where it can fly free: over a planet below, the first level above
    /// all its hills and trees (<see cref="CruisingOffset"/>), or the level above anywhere else.
    /// </summary>
    public bool TryTakeOff(EntityUid console, EntityUid? user, out string? refusal)
    {
        refusal = null;
        if (Transform(console).MapUid is not { } map)
            return false;

        if (!IsLanded(map))
            return Refuse(console, user, NotLanded, out refusal);

        return TryClimb(console, user, CruisingOffset(map), out refusal);
    }

    /// <summary>
    /// Whether a ship on this map is set down on the ground. A planet's ground is the map's own grid, and stock and
    /// <see cref="SetDown"/> both make a ship static there.
    /// </summary>
    public bool IsLanded(EntityUid map)
    {
        return HasComp<MapGridComponent>(map);
    }

    /// <summary>
    /// How many levels down the ground is from <paramref name="map"/>: the first level below that is a map-grid.
    /// Null when there is none within <see cref="MaxLandLevels"/>.
    /// </summary>
    public int? GroundOffset(EntityUid map)
    {
        for (var offset = -1; offset >= -MaxLandLevels; offset--)
        {
            if (!_levels.TryMapOffset(map, offset, out var level))
                return null;

            if (HasComp<MapGridComponent>(level))
                return offset;
        }

        return null;
    }

    /// <summary>
    /// How many levels a ship on <paramref name="ground"/> rises to take off: past every level a planet below grows
    /// hills and trees on, so it flies free over all of them, or 1 on ground that is no planet's. Never past the top.
    /// </summary>
    public int CruisingOffset(EntityUid ground)
    {
        var offset = 1;
        var planets = EntityQueryEnumerator<CFPlanetBelowComponent>();
        while (planets.MoveNext(out var planet))
        {
            if (planet.SurfaceMap == ground)
                offset = CFPlanetBelowSystem.GridLevels(planet) + 1;
        }

        while (offset > 1 && !_levels.TryMapOffset(ground, offset, out _))
        {
            offset--;
        }

        return offset;
    }

    /// <summary>
    /// Starts the ship climbing <paramref name="offset"/> levels, up or down. Every level on the way is checked, and
    /// the ground too when the ship comes to it.
    /// </summary>
    private bool TryClimb(EntityUid console, EntityUid? user, int offset, out string? refusal)
    {
        refusal = null;
        var xform = Transform(console);
        var up = offset > 0;

        if (offset == 0 ||
            xform.GridUid is not { } ship ||
            !TryComp(ship, out MapGridComponent? grid) ||
            !TryComp(ship, out ShuttleComponent? shuttle) ||
            Jumping(ship) ||
            xform.MapUid is not { } map)
        {
            return false;
        }

        // A climb under way is finished first.
        if (HasComp<CFAirshipClimbComponent>(ship))
            return false;

        // This also covers a map that has no levels at all.
        if (!_levels.TryMapOffset(map, offset, out _))
            return Refuse(console, user, up ? NoneUp : NoneDown, out refusal);

        if (IsDocked(ship))
            return Refuse(console, user, Docked, out refusal);

        if (ClimbRefusal((ship, grid), map, offset) is { } reason)
            return Refuse(console, user, reason, out refusal);

        Halt(ship);
        shuttle.Enabled = false;

        var climb = AddComp<CFAirshipClimbComponent>(ship);
        climb.Offset = offset;
        climb.EndsAt = _timing.CurTime + ClimbTime;
        climb.Duration = ClimbTime;
        climb.Helm = console;
        Dirty(ship, climb);

        // A sinking ship moves at once, and its climb is drawn shrinking back to size on the level below: drawn
        // smaller than itself on the old level, its real floor would show round it (CFAirshipClimbScale).
        if (!up && !MoveShip(ship, offset))
        {
            RemComp<CFAirshipClimbComponent>(ship);
            shuttle.Enabled = true;
            return Refuse(console, user, BlockedDown, out refusal);
        }

        _popup.PopupEntity(Loc.GetString(up ? "cf-airship-level-rising" : "cf-airship-level-sinking"),
            console, Filter.BroadcastGrid(ship), true, PopupType.Medium);
        return true;
    }

    /// <summary>
    /// Why the ship, where it floats now on <paramref name="map"/>, cannot climb <paramref name="offset"/> levels:
    /// the locale id of the reason, or null when it can. Each level on the way must be clear, and a level that is the
    /// ground (a map-grid) must be a place to land.
    /// </summary>
    public string? ClimbRefusal(Entity<MapGridComponent> ship, EntityUid map, int offset)
    {
        if (!_levels.TryGetGridNetwork(ship.Owner, out var network))
            return DeckRefusal(ship, map, offset);

        foreach (var member in network.Comp.Grids)
        {
            if (TerminatingOrDeleted(member) || HasComp<CFAnchoredGridComponent>(member) ||
                HasComp<MapComponent>(member) || Jumping(member) ||
                !TryComp(member, out MapGridComponent? grid) || Transform(member).MapUid is not { } current)
                return offset > 0 ? BlockedUp : BlockedDown;

            if (IsDocked(member))
                return Docked;

            if (TryComp(current, out CFZTransitMapComponent? transit))
                current = offset > 0 ? transit.LowerMap : transit.UpperMap;

            if (DeckRefusal((member, grid), current, offset, network.Comp.Grids) is { } reason)
                return reason;
        }

        return null;
    }

    private string? DeckRefusal(Entity<MapGridComponent> ship, EntityUid map, int offset,
        HashSet<EntityUid>? moving = null)
    {
        var step = Math.Sign(offset);

        // A voyage world is only laid inside its bounds: past them there is nothing to sink onto.
        if (step < 0 && IsOutsideWorld(ship, map))
            return OutsideWorld;

        for (var at = step; at != offset + step; at += step)
        {
            if (!_levels.TryMapOffset(map, at, out var level))
                return step > 0 ? NoneUp : NoneDown;

            if (Blocked(ship, level, moving))
                return step > 0 ? BlockedUp : BlockedDown;

            if (step < 0 && IsLanded(level) && GroundRefusal(ship, level) is { } reason)
                return reason;
        }

        return null;
    }

    /// <summary>Whether any corner of the hull's world box lies outside the bounds of the voyage world on <paramref name="map"/>.</summary>
    private bool IsOutsideWorld(Entity<MapGridComponent> ship, EntityUid map)
    {
        if (!TryComp(map, out CFPlanetBelowComponent? world) || world.Bounds == null)
            return false;

        var box = _transform.GetWorldMatrix(ship).TransformBox(ship.Comp.LocalAABB);
        foreach (var corner in new[] { box.BottomLeft, box.BottomRight, box.TopLeft, box.TopRight })
        {
            if (!_below.InBounds(world, new Vector2i((int) MathF.Floor(corner.X), (int) MathF.Floor(corner.Y))))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Why the ground under the hull, on <paramref name="ground"/>, is no place to set down: no ground under some of
    /// it (a hole, a way down into a cellar or crypt, or a region not laid yet), or stairs, a slope or a ladder that
    /// the hull would cover. Walls and the like are <see cref="Blocked"/>'s. Null when it is clear.
    /// </summary>
    public string? GroundRefusal(Entity<MapGridComponent> ship, EntityUid ground)
    {
        if (!TryComp(ground, out MapGridComponent? groundGrid))
            return null;

        var matrix = _transform.GetWorldMatrix(ship);
        var tiles = _maps.GetAllTiles(ship, ship.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var centre = Vector2.Transform(
                new Vector2(tile!.Value.GridIndices.X + 0.5f, tile.Value.GridIndices.Y + 0.5f) * ship.Comp.TileSize, matrix);
            var below = _maps.WorldToTile(ground, groundGrid, centre);

            if (_maps.GetTileRef(ground, groundGrid, below).Tile.IsEmpty)
                return GroundMissing;

            var anchored = _maps.GetAnchoredEntities(ground, groundGrid, below);
            while (anchored.MoveNext(out var uid))
            {
                if (HasComp<CFZLevelHighGroundComponent>(uid) || HasComp<CFLadderComponent>(uid))
                    return WayDown;
            }
        }

        return null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdatePilotVerticalFlight(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out var grid, out var xform))
        {
            if (now < climb.EndsAt)
                continue;

            Finish((ship, climb), grid, xform);
        }
    }

    private void Finish(Entity<CFAirshipClimbComponent> ship, MapGridComponent grid, TransformComponent xform)
    {
        if (ship.Comp.PilotControlled)
            return;

        var offset = ship.Comp.Offset;
        var helm = ship.Comp.Helm;
        RemCompDeferred<CFAirshipClimbComponent>(ship);

        if (TryComp(ship, out ShuttleComponent? shuttle))
            shuttle.Enabled = true;

        // A voyage that began meanwhile has the ship now. A sinking ship moved as its climb began.
        if (Jumping(ship) || offset < 0)
            return;

        if (xform.MapUid is not { } map || !_levels.TryMapOffset(map, offset, out _))
            return;

        // Another ship may have come over or under this one while it climbed.
        if (IsDocked(ship) || ClimbRefusal((ship, grid), map, offset) != null)
        {
            if (helm is { } at && !TerminatingOrDeleted(at))
            {
                _popup.PopupEntity(Loc.GetString(offset > 0 ? BlockedUp : BlockedDown), at,
                    Filter.BroadcastGrid(ship), true, PopupType.Medium);
            }

            return;
        }

        MoveShip(ship, offset);
    }

    /// <summary>Takes the ship and everything aboard to the level so many levels away, standing still.</summary>
    private bool MoveShip(EntityUid ship, int offset)
    {
        if (_levels.TryGetGridNetwork(ship, out var network))
        {
            foreach (var member in network.Comp.Grids)
            {
                if (!MoveDeck(member, offset))
                    return false;
            }

            return true;
        }

        return MoveDeck(ship, offset);
    }

    private bool MoveDeck(EntityUid ship, int offset)
    {
        Halt(ship);

        if (!_levels.TryMove(ship, offset))
            return false;

        Halt(ship);
        SetDown(ship);

        // Those aboard kept their parent, the ship, so nothing told them they changed level.
        _levels.ResyncChildren(ship);
        _consoles.RefreshShuttleConsoles(ship);
        return true;
    }

    /// <summary>
    /// Sets the ship down on a planet's ground, or lets it fly anywhere else, as stock does at the end of a jump
    /// (<c>ShuttleSystem</c>'s FTL arrival): a planet's ground is the map's own grid, and a ship on it is a static
    /// body that cannot be steered. Without this a ship that jumped to a planet stayed static on every level it rose
    /// to, and one that sank onto the ground stayed free to fly through it. On the ground the biome is kept from
    /// growing trees and rocks inside the hull.
    /// </summary>
    private void SetDown(EntityUid ship)
    {
        if (Transform(ship).MapUid is { } map && HasComp<MapGridComponent>(map))
        {
            _shuttles.Disable(ship);
            _planets.ReserveUnder(ship, map);

            // The planet below the castle grows no more once laid, so the hull crushes what grew there instead.
            if (HasComp<CFPlanetGroundComponent>(map))
                _planets.ClearLanding(ship, map, floraOnly: true);
        }
        else
        {
            _shuttles.Enable(ship);
        }
    }

    /// <summary>A climb that is cut short, by deleting the component or the ship, still gives the helm back.</summary>
    [SubscribeLocalEvent]
    private void OnClimbShutdown(Entity<CFAirshipClimbComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.PilotControlled)
        {
            OnPilotClimbShutdown(ent);
            return;
        }

        if (!TerminatingOrDeleted(ent) && TryComp(ent, out ShuttleComponent? shuttle))
            shuttle.Enabled = true;
    }

    /// <summary>
    /// Whether the ship is in a jump. Stock keeps <see cref="FTLComponent"/> on a ship for its cooldown after it
    /// lands, a minute by default, only to hold off the next jump: the ship is home and may change level.
    /// </summary>
    private bool Jumping(EntityUid ship)
    {
        return TryComp(ship, out FTLComponent? ftl) && ftl.State is not (FTLState.Cooldown or FTLState.Available);
    }

    private void Halt(EntityUid ship)
    {
        _physics.SetLinearVelocity(ship, Vector2.Zero);
        _physics.SetAngularVelocity(ship, 0f);
    }

    private bool Refuse(EntityUid console, EntityUid? user, string reason, out string? refusal)
    {
        refusal = reason;
        if (user != null)
            _popup.PopupEntity(Loc.GetString(reason), console, user.Value);

        return false;
    }

    /// <summary>Whether any dock on the ship holds on to another.</summary>
    public bool IsDocked(EntityUid ship)
    {
        var docks = EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out var dock, out var xform))
        {
            if (xform.GridUid == ship && dock.Docked)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the ship, where it floats now, would come to lie on floor of another grid on that map: an island,
    /// a level that is its own grid, or another ship.
    /// </summary>
    public bool Blocked(Entity<MapGridComponent> ship, EntityUid targetMap, HashSet<EntityUid>? moving = null)
    {
        if (!TryComp(targetMap, out MapComponent? mapComp))
            return true;

        // Under a village is earth that grows wherever a player is near, through a ship's own floor as well.
        if (TryComp(targetMap, out BiomeComponent? earth) && earth.Template == CFAdventureSiteSystem.BasementEarth)
            return true;

        var bounds = _transform.GetWorldMatrix(ship).TransformBox(ship.Comp.LocalAABB);
        var near = new List<Entity<MapGridComponent>>();
        _maps.FindGridsIntersecting(mapComp.MapId, bounds, ref near);

        // A level that is its own grid, as the Sky Castle's upper floors are, may not be among them.
        if (TryComp(targetMap, out MapGridComponent? mapGrid))
        {
            var listed = false;
            foreach (var other in near)
            {
                listed |= other.Owner == targetMap;
            }

            if (!listed)
                near.Add((targetMap, mapGrid));
        }

        if (near.Count == 0)
            return false;

        // A planet's ground is the map's own grid, and a ship sinks onto it as it lands after a jump: only what
        // stands on it (a wall, a tree, a rock) is in the way.
        var ground = (HasComp<BiomeComponent>(targetMap) || HasComp<CFPlanetGroundComponent>(targetMap)) &&
                     HasComp<MapGridComponent>(targetMap)
            ? targetMap
            : (EntityUid?) null;

        foreach (var tile in _maps.GetAllTiles(ship, ship.Comp))
        {
            var world = _maps.GridTileToWorldPos(ship, ship.Comp, tile.GridIndices);

            foreach (var other in near)
            {
                if (other.Owner == ship.Owner || moving?.Contains(other.Owner) == true)
                    continue;

                var there = _maps.WorldToTile(other, other.Comp, world);
                if (_maps.GetTileRef(other, other.Comp, there).Tile.IsEmpty)
                    continue;

                if (other.Owner != ground || Obstructed(other, there))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether something hard is anchored on the tile, which a landing ship would come down on.</summary>
    private bool Obstructed(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            // Trees and rocks of the planet below are crushed as the ship sets down (CFPlanetSystem.ClearLanding).
            if (HasComp<CFPlanetFloraComponent>(uid))
                continue;

            if (TryComp(uid, out PhysicsComponent? body) && body.CanCollide && body.Hard &&
                (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
            {
                return true;
            }
        }

        return false;
    }
}
