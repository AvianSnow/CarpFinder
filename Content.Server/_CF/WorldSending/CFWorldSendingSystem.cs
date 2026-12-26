using System.Numerics;
using Content.Server.CF.Airship;
using Content.Server.Procedural;
using Content.Shared.CF.Airship;
using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server.CF.WorldSending;

/// <summary>
/// Sends an adventure's maps and grids only to the players on it. The engine sends every map and grid to every client,
/// the lobby included, whatever its range or budget (<see cref="PvsOverrideSystem"/>): with three voyages out, someone
/// joining was sent 211 KB of worlds they would never see, on top of 8 KB for the castle.
/// </summary>
/// <remarks>
/// A player gets a world as soon as something they look through is on it, or they are aboard the airship on its way
/// there, one map or grid a tick, nearest first: sent all at once a large world would not fit in one game state
/// ("Game states have a size limit" in <c>ss14rules.md</c>). They keep it until it is deleted, because a client does not
/// take a grid leaving its view well. What stands on the grids goes by range as always.
/// </remarks>
public sealed partial class CFWorldSendingSystem : EntitySystem
{
    [Dependency] private CFAirshipNavigatorSystem _navigators = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Maps and grids made since the last game state. The engine has just marked them to go to everyone.</summary>
    private readonly List<EntityUid> _made = new();

    private readonly HashSet<EntityUid> _worlds = new();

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
        _pvs.RemoveForceSend(linked);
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

        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            _worlds.Clear();
            if (session.AttachedEntity is { } body)
                AddWorldOf(body);
            foreach (var eye in session.ViewSubscriptions)
            {
                AddWorldOf(eye);
            }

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
        }
    }

    private void KeepBackNew()
    {
        foreach (var uid in _made)
        {
            if (TerminatingOrDeleted(uid) || Transform(uid).MapUid is not { } map)
                continue;

            // Stock's dungeon rooms wait on maps of their own to be copied from. Nobody ever goes there.
            if (HasComp<DungeonAtlasTemplateComponent>(map))
            {
                _pvs.RemoveForceSend(uid);
                continue;
            }

            if (uid == map || !TryComp(map, out CFHiddenMapComponent? part) || !TryComp(part.World, out CFHiddenWorldComponent? hidden))
                continue;

            hidden.Grids.Add(uid);
            _pvs.RemoveForceSend(uid);
        }

        _made.Clear();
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

        var at = session.AttachedEntity is { } body && !TerminatingOrDeleted(body) ? _transform.GetWorldPosition(body) : Vector2.Zero;
        EntityUid? nearest = null;
        var least = float.MaxValue;
        world.Grids.RemoveWhere(grid => TerminatingOrDeleted(grid));
        foreach (var grid in world.Grids)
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
