using Content.Server.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Party;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Spawners.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.Airship;

/// <summary>
/// Ends voyages nobody can end any more. An adventure lasts as long as a living player character is there or aboard.
/// Once every hero there is dead, the airship carries them home for the people there to raise. With no hero there at
/// all for <see cref="CFVoyageWorldComponent.AbandonAfter"/>, it goes home empty. A world whose airship is lost is
/// deleted, its dead sent home first. Left standing, each world costs memory for the rest of the round.
/// </summary>
public sealed partial class CFVoyageCleanupSystem : EntitySystem
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);

    /// <summary>How long an airship that cannot jump home is given before its world goes with it still there.</summary>
    private static readonly TimeSpan ReturnTries = TimeSpan.FromMinutes(5);

    [Dependency] private CFAirshipNavigatorSystem _navigators = default!;
    [Dependency] private CFPlanetSystem _planets = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private TimeSpan _nextCheck;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        var worlds = AllEntityQuery<CFVoyageWorldComponent>();
        while (worlds.MoveNext(out var uid, out var world))
        {
            Check((uid, world), now);
        }
    }

    private void Check(Entity<CFVoyageWorldComponent> world, TimeSpan now)
    {
        var owned = TryComp(world.Comp.Navigator, out CFAirshipNavigatorComponent? navigator) && navigator.Planet == world.Owner;

        // In a jump the airship is on neither map, and the jump ends by itself.
        if (owned && navigator!.Voyage is CFVoyage.Outbound or CFVoyage.Returning)
        {
            world.Comp.EmptySince = null;
            return;
        }

        EntityUid? airship = owned && _navigators.TryGetAirship(world.Comp.Navigator, out var ship) ? ship.Owner : null;
        var floors = _navigators.Floors(world, world.Comp.Network);
        var (living, dead) = HeroesAt(floors, airship);
        if (living)
        {
            world.Comp.EmptySince = null;
            world.Comp.FallenSince = null;
            return;
        }

        world.Comp.EmptySince ??= now;
        var empty = now - world.Comp.EmptySince.Value;
        var wait = world.Comp.AbandonAfter;
        if (dead)
        {
            world.Comp.FallenSince ??= now;
            empty = now - world.Comp.FallenSince.Value;
            wait = world.Comp.FallenAfter;
        }
        else
        {
            world.Comp.FallenSince = null;
        }

        if (empty < wait)
            return;

        // The airship goes home with everyone aboard, and the world goes as usual once it lands. It may be refused for
        // a while (the FTL cooldown).
        if (airship != null)
        {
            var voyage = (world.Comp.Navigator, navigator!);
            if (_navigators.TryReturn(voyage, null))
            {
                Log.Info($"No hero is alive at {ToPrettyString(world)}: its airship goes home.");
                if (dead)
                    _navigators.TellEveryone(voyage, Loc.GetString("cf-airship-all-fallen"));
                return;
            }

            if (empty < wait + ReturnTries)
                return;
        }

        Log.Info($"No hero is alive at {ToPrettyString(world)} and no airship to bring home: it is deleted.");
        SendHome(floors, world.Comp.Home);
        if (owned)
            _navigators.ForgetVoyage((world.Comp.Navigator, navigator!));

        _planets.DeleteDestination(world, world.Comp.Network);
    }

    /// <summary>
    /// Whether living and dead player characters are there or aboard. One whose player has disconnected counts as any
    /// other: its body is removed in its own time by the upkeep of empty bodies.
    /// </summary>
    private (bool Living, bool Dead) HeroesAt(HashSet<EntityUid> floors, EntityUid? airship)
    {
        var dead = false;
        var characters = AllEntityQuery<CFPlayerCharacterComponent, TransformComponent>();
        while (characters.MoveNext(out var uid, out _, out var xform))
        {
            if ((xform.MapUid is not { } map || !floors.Contains(map)) && (airship == null || xform.GridUid != airship))
                continue;

            if (!_mobState.IsDead(uid))
                return (true, dead);

            dead = true;
        }

        return (false, dead);
    }

    /// <summary>
    /// Everyone still there, who would be deleted with the world: the dead go to where newcomers arrive at home, which
    /// is on solid ground, and ghosts to where the airship left from.
    /// </summary>
    private void SendHome(HashSet<EntityUid> floors, EntityCoordinates home)
    {
        if (!home.IsValid(EntityManager))
            return;

        var ground = home;
        var spawns = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out var spawn, out var at))
        {
            if (spawn.SpawnType != SpawnPointType.LateJoin || at.MapUid is not { } map || floors.Contains(map))
                continue;

            ground = at.Coordinates;
            break;
        }

        var left = new List<(EntityUid Uid, EntityCoordinates To)>();
        var everything = AllEntityQuery<TransformComponent>();
        while (everything.MoveNext(out var uid, out var xform))
        {
            if (xform.MapUid is not { } map || !floors.Contains(map))
                continue;

            if (HasComp<CFPlayerCharacterComponent>(uid))
                left.Add((uid, ground));
            else if (HasComp<ActorComponent>(uid) && HasComp<GhostComponent>(uid))
                left.Add((uid, home));
        }

        foreach (var (uid, to) in left)
        {
            if (HasComp<CFPlayerCharacterComponent>(uid))
                _navigators.LetGo(uid);
            _transform.SetCoordinates(uid, to);
        }
    }
}
