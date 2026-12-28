using System.Linq;
using System.Numerics;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.Server.CF.Airship;

/// <summary>
/// Brings everyone at an adventure aboard as the airship leaves: the living, the dead, the ones whose player is
/// away, and ghosts. A player who has taken over a monster stays with the monsters. Each gets a seat and is buckled in, and with no seat left a place in the middle of the deck.
/// </summary>
public sealed partial class CFAirshipNavigatorSystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>Every map of a voyage's world: its levels, and the gap between two of them an airship may hang in.</summary>
    public HashSet<EntityUid> Floors(EntityUid planet, EntityUid? networkUid)
    {
        var floors = new HashSet<EntityUid> { planet };
        if (TryComp(networkUid, out CFZMapNetworkComponent? network))
            floors.UnionWith(network.ZLevelByEntity.Keys);

        var gaps = AllEntityQuery<CFZTransitMapComponent>();
        while (gaps.MoveNext(out var uid, out var gap))
        {
            if (floors.Contains(gap.LowerMap) || floors.Contains(gap.UpperMap))
                floors.Add(uid);
        }

        return floors;
    }

    /// <summary>
    /// Moves every player character and every ghost still at the adventure, on any of its floors and off the airship,
    /// to a safe place aboard, so nobody is left behind.
    /// </summary>
    private void BringAboard(Entity<CFAirshipNavigatorComponent> ent, EntityUid airship)
    {
        if (ent.Comp.Planet is not { } planet || TerminatingOrDeleted(planet) || !TryComp(airship, out MapGridComponent? deck))
            return;

        var floors = Floors(planet, ent.Comp.Network);
        var bodies = new List<EntityUid>();
        var ghosts = new List<EntityUid>();
        var query = AllEntityQuery<TransformComponent>();
        while (query.MoveNext(out var uid, out var xform))
        {
            if (xform.MapUid is not { } map || !floors.Contains(map) || xform.GridUid == airship)
                continue;

            if (HasComp<CFPlayerCharacterComponent>(uid))
                bodies.Add(uid);
            // Not every player in a body of its own: one in a monster's is the monster.
            else if (HasComp<ActorComponent>(uid) && HasComp<GhostComponent>(uid))
                ghosts.Add(uid);
        }

        if (bodies.Count == 0 && ghosts.Count == 0)
            return;

        // The jump knocks down whoever is not buckled in, so the living have first call on the seats.
        var seats = FreeSeats(airship);
        var spots = DeckSpots((airship, deck), ent);
        var spot = 0;
        foreach (var body in bodies.OrderBy(b => _mobState.IsDead(b)))
        {
            LetGo(body);
            if (TrySeat(body, seats))
                continue;

            _transform.SetCoordinates(body, spots[spot++ % spots.Count]);
        }

        foreach (var ghost in ghosts)
        {
            _transform.SetCoordinates(ghost, spots[0]);
        }
    }

    /// <summary>Frees a body from whatever holds it where it is: a seat, a locker, a grab, someone dragging it.</summary>
    public void LetGo(EntityUid body)
    {
        if (TryComp(body, out BuckleComponent? buckle) && buckle.Buckled)
            _buckle.Unbuckle((body, buckle), null);

        _conditions.ReleaseGrab(body);
        if (TryComp(body, out PullableComponent? pullable) && pullable.Puller != null)
            _pulling.TryStopPull(body, pullable);

        if (_containers.TryGetOuterContainer(body, Transform(body), out var container))
            _containers.TryRemoveFromContainer(body, true);

        _physics.SetLinearVelocity(body, Vector2.Zero);
    }

    private bool TrySeat(EntityUid body, List<EntityUid> seats)
    {
        for (var i = 0; i < seats.Count; i++)
        {
            _transform.SetCoordinates(body, Transform(seats[i]).Coordinates);
            if (!_buckle.TryBuckle(body, null, seats[i], popup: false))
                continue;

            seats.RemoveAt(i);
            return true;
        }

        return false;
    }

    private List<EntityUid> FreeSeats(EntityUid airship)
    {
        var seats = new List<EntityUid>();
        var query = EntityQueryEnumerator<StrapComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var strap, out var xform))
        {
            // Only what is fixed to the deck: a creature that can be ridden is a strap too.
            if (xform.GridUid == airship && xform.Anchored && strap.Enabled && strap.BuckledEntities.Count == 0)
                seats.Add(uid);
        }

        return seats;
    }

    /// <summary>
    /// Where to stand on the deck, best first: clear tiles with deck all round them, nearest its middle. On a deck too
    /// narrow for that, any clear tile, and at the last the navigator itself. Never empty.
    /// </summary>
    private List<EntityCoordinates> DeckSpots(Entity<MapGridComponent> deck, EntityUid navigator)
    {
        var middle = deck.Comp.LocalAABB.Center;
        var clear = new List<(bool Inside, float Distance, EntityCoordinates At)>();
        var tiles = _maps.GetAllTiles(deck, deck.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var index = tile!.Value.GridIndices;
            if (_turf.IsSpace(tile.Value) || _turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask))
                continue;

            var inside = true;
            for (var x = -1; x <= 1 && inside; x++)
            {
                for (var y = -1; y <= 1 && inside; y++)
                {
                    inside = _maps.TryGetTileRef(deck, deck.Comp, index + new Vector2i(x, y), out var beside) && !_turf.IsSpace(beside);
                }
            }

            var at = _maps.GridTileToLocal(deck, deck.Comp, index);
            clear.Add((inside, (at.Position - middle).LengthSquared(), at));
        }

        if (clear.Count == 0)
            return new List<EntityCoordinates> { Transform(navigator).Coordinates };

        if (clear.Any(c => c.Inside))
            clear.RemoveAll(c => !c.Inside);

        return clear.OrderBy(c => c.Distance).Select(c => c.At).ToList();
    }
}
