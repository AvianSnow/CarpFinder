using Content.Server.CF.Adventure;
using Content.Shared.CF.Airship;
using System.Threading.Tasks;
using Content.Server.CF.Character;
using Content.Server.CF.Planet;
using Content.Server.CF.Quests;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Quests;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Airship;

/// <summary>
/// Runs an airship's voyage: the crew picks an adventure on the navigator, its map is built (random) or loaded
/// (player made), the airship jumps there, and when the crew asks it jumps home and the map is deleted.
/// </summary>
public sealed partial class CFAirshipNavigatorSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFPlanetSystem _planets = default!;
    [Dependency] private CFPlanetBelowSystem _below = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFQuestBoardSystem _quests = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var navigator))
        {
            if (navigator.Voyage != CFVoyage.Landed || navigator.ReturnAt is not { } at || at > now)
                continue;

            // Stock may still hold the airship in its FTL cooldown: TryReturn then refuses, and it tries again next tick.
            TryReturn((uid, navigator), null);
        }
    }

    /// <summary>
    /// Starts the countdown home: the dungeon core is broken. Everyone at the adventure is told how long they have.
    /// </summary>
    public void BeginReturn(Entity<CFAirshipNavigatorComponent> ent, IEnumerable<EntityUid> group)
    {
        if (ent.Comp.Voyage != CFVoyage.Landed || ent.Comp.ReturnAt != null)
            return;

        ent.Comp.ReturnAt = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ReturnSeconds);
        var minutes = Math.Max(1, (int) MathF.Round(ent.Comp.ReturnSeconds / 60f));
        foreach (var member in group)
        {
            _popup.PopupEntity(Loc.GetString("cf-airship-return-countdown", ("minutes", minutes)), member, member,
                PopupType.Large);
        }

        UpdateUi(ent);
    }

    /// <summary>The navigator whose voyage is at this map, on any of the adventure's floors.</summary>
    public bool TryGetNavigatorAt(EntityUid map, out Entity<CFAirshipNavigatorComponent> navigator)
    {
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Planet == map || TryComp(comp.Network, out CFZMapNetworkComponent? network)
                && network.ZLevelByEntity.ContainsKey(map))
            {
                navigator = (uid, comp);
                return true;
            }
        }

        navigator = default;
        return false;
    }

    [SubscribeLocalEvent]
    private void OnUiOpened(Entity<CFAirshipNavigatorComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    /// <summary>A quest was taken, given up or done: every navigator shows the quests beside their adventures anew.</summary>
    [SubscribeLocalEvent]
    private void OnQuestsChanged(ref CFQuestsChangedEvent args)
    {
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var navigator))
        {
            UpdateUi((uid, navigator));
        }
    }

    [SubscribeLocalEvent]
    private void OnPick(Entity<CFAirshipNavigatorComponent> ent, ref CFAirshipNavigatorPickMessage args)
    {
        // The id comes from a player's client: it may name nothing.
        if (!_prototypes.TryIndex(args.Adventure, out var adventure))
            return;

        if (ent.Comp.Voyage != CFVoyage.Home)
        {
            _popup.PopupEntity(Loc.GetString("cf-airship-busy"), ent, args.Actor);
            return;
        }

        if (!TryGetAirship(ent, out var airship))
        {
            _popup.PopupEntity(Loc.GetString("cf-airship-no-ship"), ent, args.Actor);
            return;
        }

        if (!_shuttle.CanFTL(airship, out var reason))
        {
            _popup.PopupEntity(reason, ent, args.Actor);
            return;
        }

        _ = Launch(ent, adventure, args.Actor);
    }

    [SubscribeLocalEvent]
    private void OnReturn(Entity<CFAirshipNavigatorComponent> ent, ref CFAirshipNavigatorReturnMessage args)
    {
        if (ent.Comp.Voyage != CFVoyage.Landed)
        {
            _popup.PopupEntity(Loc.GetString("cf-airship-not-landed"), ent, args.Actor);
            return;
        }

        TryReturn(ent, args.Actor);
    }

    [SubscribeLocalEvent]
    private void OnFtlCompleted(ref FTLCompletedEvent args)
    {
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var navigator, out var xform))
        {
            if (xform.GridUid != args.Entity)
                continue;

            if (navigator.Voyage == CFVoyage.Outbound && args.MapUid == navigator.Planet)
            {
                navigator.Voyage = CFVoyage.Landed;

                // A random planet keeps its pad clear already. A player-made one gets a spot cleared under the hull.
                if (navigator.Adventure is { } id && _prototypes.Index(id).Kind == CFAdventureKind.PlayerMade)
                    _planets.ClearLanding(args.Entity, args.MapUid);
            }
            else if (navigator.Voyage == CFVoyage.Returning && args.MapUid != navigator.Planet)
            {
                if (navigator.Planet is { } planet)
                    _planets.DeleteDestination(planet, navigator.Network);

                navigator.Planet = null;
                navigator.Network = null;
                navigator.ReturnAt = null;
                navigator.Adventure = null;
                navigator.Voyage = CFVoyage.Home;
            }

            UpdateUi((uid, navigator));
        }
    }

    /// <summary>The airship this navigator stands on: its grid, if that grid is a shuttle.</summary>
    public bool TryGetAirship(EntityUid navigator, out Entity<ShuttleComponent> airship)
    {
        airship = default;
        if (Transform(navigator).GridUid is not { } grid || !TryComp(grid, out ShuttleComponent? shuttle))
            return false;

        airship = (grid, shuttle);
        return true;
    }

    /// <summary>
    /// Builds or loads the adventure's map and jumps the airship to it. Checks nothing about the request:
    /// <see cref="OnPick"/> does that before calling it.
    /// </summary>
    public async Task<bool> Launch(Entity<CFAirshipNavigatorComponent> ent, CFAdventurePrototype adventure, EntityUid user)
    {
        ent.Comp.Voyage = CFVoyage.Preparing;
        ent.Comp.Adventure = adventure.ID;
        UpdateUi(ent);

        CFDestination? destination;
        if (adventure.Kind == CFAdventureKind.PlayerMade)
        {
            destination = _planets.LoadMade(adventure);
        }
        else
        {
            var site = _prototypes.Index(adventure.Planet!.Value);
            var partySize = _experience.Party(user).Size;
            // An adventure with a world is a small planet below: sky to sink through, hills, and the site.
            var planet = adventure.World != null
                ? await _below.BuildVoyage(adventure, site, partySize, _random.Next(), queue: false, paced: true)
                : await _planets.Generate(site, adventure.Level, partySize, _random.Next(), adventure.Site, paced: true);
            destination = planet is { } built ? new CFDestination(built.Map, built.Landing, null, built.Network) : null;

            // The quests the crew holds here: their item, quarry and objectives go in round the site's deepest point.
            if (planet is { } world && !TerminatingOrDeleted(world.Map))
                _quests.PlaceQuests(adventure.ID, world.Map, world.Deepest, user,
                    HasComp<CFPlanetBelowComponent>(world.Map) ? _below.QuestGround(world.Map) : null);
        }

        if (TerminatingOrDeleted(ent))
        {
            if (destination is { } orphan)
                _planets.DeleteDestination(orphan.Map, orphan.Network);
            return false;
        }

        if (destination is not { } target)
            return Abort(ent, user);

        // Checked again: the airship may have been moved or broken while the map was being built.
        if (!TryGetAirship(ent, out var airship) || !_shuttle.CanFTL(airship, out _))
        {
            _planets.DeleteDestination(target.Map, target.Network);
            return Abort(ent, user);
        }

        // Quests have reserved their spots and the voyage will go: now the whole world may be built.
        if (adventure.World != null && TryComp(target.Map, out CFPlanetBelowComponent? below))
            _below.QueueWorld((target.Map, below));

        var xform = Transform(airship);
        ent.Comp.Home = new EntityCoordinates(xform.MapUid!.Value, _transform.GetWorldPosition(xform));
        ent.Comp.HomeAngle = _transform.GetWorldRotation(xform);
        ent.Comp.Planet = target.Map;
        ent.Comp.Network = target.Network;
        ent.Comp.Voyage = CFVoyage.Outbound;

        if (target.Landing is { } landing)
            _shuttle.FTLToCoordinates(airship, airship.Comp, landing, Angle.Zero);
        else
            _shuttle.FTLToDock(airship, airship.Comp, target.Beside!.Value);

        UpdateUi(ent);
        return true;
    }

    /// <summary>Brings everyone at the adventure aboard and jumps the airship home.</summary>
    public bool TryReturn(Entity<CFAirshipNavigatorComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Home is not { } home || !TryGetAirship(ent, out var airship))
        {
            if (user != null)
                _popup.PopupEntity(Loc.GetString("cf-airship-cannot-return"), ent, user.Value);
            return false;
        }

        // Stock keeps an airship in its FTL cooldown for a while after it lands, and says so.
        if (!_shuttle.CanFTL(airship, out var reason))
        {
            if (user != null)
                _popup.PopupEntity(reason, ent, user.Value);
            return false;
        }

        BringAboard(ent, airship);
        ent.Comp.Voyage = CFVoyage.Returning;
        _shuttle.FTLToCoordinates(airship, airship.Comp, home, ent.Comp.HomeAngle);
        UpdateUi(ent);
        return true;
    }

    /// <summary>
    /// Moves every player body still at the adventure, on any of its floors and off the airship, to the navigator,
    /// so nobody is left behind.
    /// </summary>
    private void BringAboard(Entity<CFAirshipNavigatorComponent> ent, EntityUid airship)
    {
        if (ent.Comp.Planet is not { } planet)
            return;

        var floors = new HashSet<EntityUid> { planet };
        if (TryComp(ent.Comp.Network, out CFZMapNetworkComponent? network))
            floors.UnionWith(network.ZLevelByEntity.Keys);

        var destination = Transform(ent).Coordinates;
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        var left = new List<EntityUid>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is { } map && floors.Contains(map) && xform.GridUid != airship)
                left.Add(uid);
        }

        foreach (var uid in left)
        {
            _transform.SetCoordinates(uid, destination);
        }
    }

    private bool Abort(Entity<CFAirshipNavigatorComponent> ent, EntityUid user)
    {
        ent.Comp.Voyage = CFVoyage.Home;
        ent.Comp.Adventure = null;
        _popup.PopupEntity(Loc.GetString("cf-airship-failed"), ent, user);
        UpdateUi(ent);
        return false;
    }

    private void UpdateUi(Entity<CFAirshipNavigatorComponent> ent)
    {
        var state = new CFAirshipNavigatorState(ent.Comp.Voyage, ent.Comp.Adventure, ent.Comp.ReturnAt,
            _quests.AdventureQuests());
        _ui.SetUiState(ent.Owner, CFAirshipNavigatorUiKey.Key, state);
    }
}
