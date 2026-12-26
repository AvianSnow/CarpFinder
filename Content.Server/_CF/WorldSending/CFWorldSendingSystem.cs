using System.Numerics;
using Content.Server.CF.Airship;
using Content.Server.Procedural;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weather;
using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.CF.WorldSending;

/// <summary>
/// Sends an adventure's maps and grids only to the players on it, and the rest (the castle, the planet below it, the
/// airships) only to players in the game, not to the lobby. The engine sends every map and grid to every client,
/// the lobby included, whatever its range or budget (<see cref="PvsOverrideSystem"/>): with three voyages out, someone
/// joining was sent 211 KB of worlds they would never see, on top of 8 KB for the castle.
/// </summary>
/// <remarks>
/// A player gets a world as soon as something they look through is on it, or they are aboard the airship on its way
/// there, one map or grid a tick, nearest first: sent all at once a large world would not fit in one game state
/// ("Game states have a size limit" in <c>ss14rules.md</c>). They keep it until it is deleted, because a client does not
/// take a grid leaving its view well. What stands on the grids goes by range as always.
/// <para>
/// The home worlds go the same way, from the tick a player has a body or a ghost: what it stands on at once, then the
/// maps, the z-networks naming them, and the grids. Back in the lobby they keep what they have and are sent no more.
/// </para>
/// </remarks>
public sealed partial class CFWorldSendingSystem : EntitySystem
{
    [Dependency] private CFAirshipNavigatorSystem _navigators = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Maps and grids made since the last game state. The engine has just marked them to go to everyone.</summary>
    private readonly List<EntityUid> _made = new();

    private readonly HashSet<EntityUid> _worlds = new();

    /// <summary>How many of the home grids a player is sent a tick.</summary>
    private const int HomeGridsPerTick = 4;

    // What follows only repeats what the entities themselves say, or is about connected clients. None of it is saved.

    private readonly HashSet<EntityUid> _homeMaps = new();
    private readonly HashSet<EntityUid> _homeNetworks = new();
    private readonly HashSet<EntityUid> _homeGrids = new();

    /// <summary>What each connected player has been sent of the home worlds.</summary>
    private readonly Dictionary<NetUserId, HashSet<EntityUid>> _homeSent = new();

    /// <summary>A creature elsewhere that a player is shown, as a GM is the character they chose.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _shown = new();

    private readonly List<EntityUid> _eyes = new();
    private readonly List<(EntityUid Uid, EntityUid? Map)> _riders = new();

    public override void Initialize()
    {
        base.Initialize();
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    /// <summary>
    /// Keeps a world from everyone who is not on it. Call it in the same tick its maps are made, before a state goes
    /// out with them. Grids made on them later are kept back by themselves.
    /// </summary>
    public void Hide(EntityUid world, IEnumerable<EntityUid> maps, EntityUid? network = null)
    {
        var hidden = EnsureComp<CFHiddenWorldComponent>(world);
        AddMap((world, hidden), world);
        foreach (var map in maps)
        {
            AddMap((world, hidden), map);
        }

        if (network is not { } linked)
            return;

        hidden.Network = linked;
        _homeNetworks.Remove(linked);
        _pvs.RemoveForceSend(linked);
    }

    /// <summary>
    /// A new z-network, which names maps or grids from nullspace and so is in nobody's range. It goes to every player in
    /// the game, unless it is handed to <see cref="Hide"/>.
    /// </summary>
    public void ShareNetwork(EntityUid network)
    {
        _homeNetworks.Add(network);
    }

    /// <summary>
    /// Says that a player is shown a creature wherever it is, or no longer is. They are sent the world it is on, and
    /// keep it, because a client does not take a map or grid leaving its view well.
    /// </summary>
    public void Show(ICommonSession session, EntityUid? creature)
    {
        if (creature is { } uid)
            _shown[session.UserId] = uid;
        else
            _shown.Remove(session.UserId);
    }

    /// <summary>A map made as part of the world <paramref name="of"/> is on, if that world is hidden.</summary>
    public void HideWith(EntityUid? of, EntityUid map)
    {
        if (TryComp(of, out CFHiddenMapComponent? part) && TryComp(part.World, out CFHiddenWorldComponent? hidden))
            AddMap((part.World, hidden), map);
    }

    private void AddMap(Entity<CFHiddenWorldComponent> world, EntityUid map)
    {
        EnsureComp<CFHiddenMapComponent>(map).World = world;
        if (!world.Comp.Maps.Contains(map))
            world.Comp.Maps.Add(map);

        _homeMaps.Remove(map);

        // A planet's ground is a map and a grid in one. It goes with the maps.
        _pvs.RemoveForceSend(map);
    }

    [SubscribeLocalEvent]
    private void OnGridMade(GridInitializeEvent args)
    {
        _made.Add(args.EntityUid);
    }

    [SubscribeLocalEvent]
    private void OnMapMade(MapCreatedEvent args)
    {
        _made.Add(args.Uid);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        // The engine forgets what it was sending them too. Back again, they are sent it anew.
        _homeSent.Remove(args.Session.UserId);
        _shown.Remove(args.Session.UserId);
        var worlds = AllEntityQuery<CFHiddenWorldComponent>();
        while (worlds.MoveNext(out _, out var world))
        {
            world.Sent.Remove(args.Session.UserId);
        }
    }

    /// <summary>
    /// Works out what goes in the next game state. The server's entry point calls it after every system has updated and
    /// just before the states are sent, so nothing made this tick slips out to everyone first.
    /// </summary>
    public void BeforeStatesAreSent()
    {
        KeepBackNew();
        Forget(_homeMaps);
        Forget(_homeNetworks);
        Forget(_homeGrids);
        foreach (var had in _homeSent.Values)
        {
            Forget(had);
        }

        FindRiders();

        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            _eyes.Clear();
            if (session.AttachedEntity is { } body && !TerminatingOrDeleted(body))
                _eyes.Add(body);
            foreach (var eye in session.ViewSubscriptions)
            {
                if (!TerminatingOrDeleted(eye))
                    _eyes.Add(eye);
            }

            if (_shown.TryGetValue(session.UserId, out var shown) && !TerminatingOrDeleted(shown))
                _eyes.Add(shown);

            _worlds.Clear();
            foreach (var eye in _eyes)
            {
                AddWorldOf(eye);
            }

            // Nothing to look through is the lobby.
            if (_eyes.Count > 0)
                SendHome(session);

            foreach (var world in _worlds)
            {
                if (TryComp(world, out CFHiddenWorldComponent? hidden))
                    hidden.Sent.TryAdd(session.UserId, new HashSet<EntityUid>());
            }

            var worlds = AllEntityQuery<CFHiddenWorldComponent>();
            while (worlds.MoveNext(out _, out var hidden))
            {
                if (hidden.Sent.TryGetValue(session.UserId, out var sent))
                    SendMore(hidden, session, sent);
            }

            foreach (var (rider, map) in _riders)
            {
                if (map is { } on && Has(session, on))
                    _pvs.AddForceSend(rider, session);
            }
        }
    }

    /// <summary>Whether a player has been sent a map.</summary>
    private bool Has(ICommonSession session, EntityUid map)
    {
        if (_homeSent.TryGetValue(session.UserId, out var home) && home.Contains(map))
            return true;

        return TryComp(map, out CFHiddenMapComponent? part) && TryComp(part.World, out CFHiddenWorldComponent? hidden)
            && hidden.Sent.TryGetValue(session.UserId, out var sent) && sent.Contains(map);
    }

    private void Forget(HashSet<EntityUid> uids)
    {
        uids.RemoveWhere(uid => TerminatingOrDeleted(uid));
    }

    /// <summary>
    /// Weather, the mark of a ship about to arrive, and explosions, which stock sends to everyone. The first two take the
    /// map they are on with them, and an explosion makes the client spawn a light on its map. They go to whoever has it.
    /// </summary>
    private void FindRiders()
    {
        _riders.Clear();
        var weather = AllEntityQuery<WeatherStatusEffectComponent, TransformComponent>();
        while (weather.MoveNext(out var uid, out _, out var xform))
        {
            _riders.Add((uid, xform.MapUid));
        }

        var arrivals = AllEntityQuery<FtlVisualizerComponent, TransformComponent>();
        while (arrivals.MoveNext(out var uid, out _, out var xform))
        {
            _riders.Add((uid, xform.MapUid));
        }

        var explosions = AllEntityQuery<ExplosionVisualsComponent>();
        while (explosions.MoveNext(out var uid, out var explosion))
        {
            _riders.Add((uid, _map.TryGetMap(explosion.Epicenter.MapId, out var map) ? map : null));
        }

        foreach (var (uid, _) in _riders)
        {
            _pvs.RemoveGlobalOverride(uid);
        }
    }

    private void SendHome(ICommonSession session)
    {
        if (!_homeSent.TryGetValue(session.UserId, out var sent))
            _homeSent[session.UserId] = sent = new HashSet<EntityUid>();

        // The engine sends these anyway, as what holds the player's body. From now on they stay.
        foreach (var eye in _eyes)
        {
            var xform = Transform(eye);
            if (xform.MapUid is { } on && _homeMaps.Contains(on))
                Send(on);
            if (xform.GridUid is { } under && _homeGrids.Contains(under))
                Send(under);
        }

        // One map a tick, because a planet's ground is one. A player who knows a network is sent a new map at once: the
        // network may name it already.
        var known = false;
        foreach (var network in _homeNetworks)
        {
            known |= sent.Contains(network);
        }

        foreach (var map in _homeMaps)
        {
            if (Send(map) && !known)
                return;
        }

        foreach (var network in _homeNetworks)
        {
            Send(network);
        }

        for (var i = 0; i < HomeGridsPerTick; i++)
        {
            if (Nearest(_homeGrids, session, sent) is not { } grid)
                return;

            Send(grid);
        }

        return;

        bool Send(EntityUid uid)
        {
            if (!sent.Add(uid))
                return false;

            _pvs.AddForceSend(uid, session);
            return true;
        }
    }

    private void KeepBackNew()
    {
        for (var i = _made.Count - 1; i >= 0; i--)
        {
            var uid = _made[i];
            if (TerminatingOrDeleted(uid))
            {
                _made.RemoveAt(i);
                continue;
            }

            _pvs.RemoveForceSend(uid);

            // A grid not yet put on a map: nobody can see it, and it is not known whose it is. Look again next tick.
            if (Transform(uid).MapUid is not { } map)
                continue;

            _made.RemoveAt(i);

            // Stock's dungeon rooms wait on maps of their own to be copied from. Nobody ever goes there.
            if (HasComp<DungeonAtlasTemplateComponent>(map))
                continue;

            var hidden = TryComp(map, out CFHiddenMapComponent? part) ? CompOrNull<CFHiddenWorldComponent>(part.World) : null;
            if (uid == map)
            {
                if (hidden == null)
                    _homeMaps.Add(uid);
            }
            else if (hidden != null)
                hidden.Grids.Add(uid);
            else
                _homeGrids.Add(uid);
        }
    }

    /// <summary>The hidden world an entity is on, or its airship is on the way to or at.</summary>
    private void AddWorldOf(EntityUid uid)
    {
        if (!TryComp(uid, out TransformComponent? xform))
            return;

        if (TryComp(xform.MapUid, out CFHiddenMapComponent? part))
            _worlds.Add(part.World);

        if (xform.GridUid is not { } grid)
            return;

        var navigators = AllEntityQuery<CFAirshipNavigatorComponent>();
        while (navigators.MoveNext(out var navigator, out var comp))
        {
            if (comp.Planet is { } planet && _navigators.TryGetAirship(navigator, out var airship) && airship.Owner == grid)
                _worlds.Add(planet);
        }
    }

    private void SendMore(CFHiddenWorldComponent world, ICommonSession session, HashSet<EntityUid> sent)
    {
        if (Next(world, session, sent) is not { } next)
            return;

        sent.Add(next);
        _pvs.AddForceSend(next, session);
    }

    private EntityUid? Next(CFHiddenWorldComponent world, ICommonSession session, HashSet<EntityUid> sent)
    {
        foreach (var map in world.Maps)
        {
            if (!sent.Contains(map) && !TerminatingOrDeleted(map))
                return map;
        }

        if (world.Network is { } network && !sent.Contains(network) && !TerminatingOrDeleted(network))
            return network;

        Forget(world.Grids);
        return Nearest(world.Grids, session, sent);
    }

    /// <summary>The nearest to the player's body of the grids they have not been sent.</summary>
    private EntityUid? Nearest(HashSet<EntityUid> grids, ICommonSession session, HashSet<EntityUid> sent)
    {
        var at = session.AttachedEntity is { } body && !TerminatingOrDeleted(body) ? _transform.GetWorldPosition(body) : Vector2.Zero;
        EntityUid? nearest = null;
        var least = float.MaxValue;
        foreach (var grid in grids)
        {
            if (sent.Contains(grid))
                continue;

            var middle = _transform.GetWorldMatrix(grid).TransformBox(Comp<MapGridComponent>(grid).LocalAABB).Center;
            var distance = (middle - at).LengthSquared();
            if (distance >= least)
                continue;

            nearest = grid;
            least = distance;
        }

        return nearest;
    }
}
