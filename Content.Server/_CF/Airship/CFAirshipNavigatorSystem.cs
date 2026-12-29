using Content.Server.CF.Adventure;
using Content.Shared.CF;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Party;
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
using Content.Shared.SSDIndicator;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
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
    [Dependency] private IConfigurationManager _config = default!;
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
        KeepReturnsClear();

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent>();
        while (query.MoveNext(out var uid, out var navigator))
        {
            if (navigator.Voyage != CFVoyage.Landed)
                continue;

            if (navigator.ReturnAt == null)
                WatchCoreLimit((uid, navigator), now);

            if ((navigator.ReturnAt ?? navigator.CoreBy) is not { } at || at > now)
                continue;

            // Stock may still hold the airship in its FTL cooldown: TryReturn then refuses, and it tries again next tick.
            TryReturn((uid, navigator), null);
        }
    }

    /// <summary>Minutes left to find the core at which everyone at the adventure is told so.</summary>
    private static readonly int[] CoreWarnings = { 10, 5, 1 };

    /// <summary>
    /// Starts the time the crew has to break the dungeon core, if the adventure has one. Out of time, the airship takes
    /// them home without it. Nothing else ends an adventure while someone living is there.
    /// </summary>
    private void StartCoreLimit(Entity<CFAirshipNavigatorComponent> ent)
    {
        ent.Comp.CoreBy = null;
        var minutes = _config.GetCVar(CFCVars.VoyageCoreMinutes);
        if (minutes <= 0 || ent.Comp.Planet is not { } planet)
            return;

        var floors = Floors(planet, ent.Comp.Network);
        var cores = EntityQueryEnumerator<CFDungeonCoreComponent, TransformComponent>();
        while (cores.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !floors.Contains(map))
                continue;

            ent.Comp.CoreBy = _timing.CurTime + TimeSpan.FromMinutes(minutes);
            ent.Comp.CoreWarned = int.MaxValue;
            TellEveryone(ent, Loc.GetString("cf-airship-core-limit", ("minutes", (int) MathF.Ceiling(minutes))));
            return;
        }
    }

    private void WatchCoreLimit(Entity<CFAirshipNavigatorComponent> ent, TimeSpan now)
    {
        if (ent.Comp.CoreBy is not { } by)
            return;

        var left = by - now;
        foreach (var minutes in CoreWarnings)
        {
            if (left > TimeSpan.FromMinutes(minutes) || ent.Comp.CoreWarned <= minutes)
                continue;

            ent.Comp.CoreWarned = minutes;
            if (left > TimeSpan.FromMinutes(minutes - 0.5))
                TellEveryone(ent, Loc.GetString("cf-airship-core-limit-left", ("minutes", minutes)));
        }

        if (left > TimeSpan.Zero || ent.Comp.CoreWarned == 0)
            return;

        ent.Comp.CoreWarned = 0;
        TellEveryone(ent, Loc.GetString("cf-airship-core-limit-over"));
    }

    /// <summary>Shows a message to every player at the voyage's adventure or aboard its airship.</summary>
    public void TellEveryone(Entity<CFAirshipNavigatorComponent> ent, string text)
    {
        if (ent.Comp.Planet is not { } planet)
            return;

        var floors = Floors(planet, ent.Comp.Network);
        EntityUid? airship = TryGetAirship(ent, out var ship) ? ship.Owner : null;
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is { } map && floors.Contains(map) || airship != null && xform.GridUid == airship)
                _popup.PopupEntity(text, uid, uid, PopupType.Large);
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

                StartCoreLimit((uid, navigator));
            }
            else if (navigator.Voyage == CFVoyage.Returning && args.MapUid != navigator.Planet)
            {
                if (navigator.Planet is { } planet)
                    _planets.DeleteDestination(planet, navigator.Network);

                Forget(navigator);
            }

            UpdateUi((uid, navigator));
        }
    }

    /// <summary>
    /// A jump begins some seconds after it is ordered. On the way out, whoever is aboard by then is the crew. On the
    /// way home, whoever stepped off meanwhile, or died off the deck, is brought
    /// aboard again: the world goes as the airship lands at home.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnFtlStarted(ref FTLStartedEvent args)
    {
        var query = EntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var navigator, out var xform))
        {
            if (xform.GridUid != args.Entity)
                continue;

            if (navigator.Voyage == CFVoyage.Outbound)
                MusterFor(navigator, SignOnCrew(args.Entity));
            else if (navigator.Voyage == CFVoyage.Returning)
                BringAboard((uid, navigator), args.Entity);
        }
    }

    private static void Forget(CFAirshipNavigatorComponent navigator)
    {
        navigator.Planet = null;
        navigator.Network = null;
        navigator.ReturnAt = null;
        navigator.CoreBy = null;
        navigator.Adventure = null;
        navigator.Voyage = CFVoyage.Home;
    }

    /// <summary>Its voyage's world is gone without the airship coming home from it: it can pick another.</summary>
    public void ForgetVoyage(Entity<CFAirshipNavigatorComponent> ent)
    {
        Forget(ent.Comp);
        UpdateUi(ent);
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

        // Signed on before anything is built, since what waits there is built for them.
        if (TryGetAirship(ent, out var boarded))
            SignOnCrew(boarded);

        CFDestination? destination;
        try
        {
            ent.Comp.Muster = new CFMuster();
            destination = await Prepare(adventure, user, ent.Comp);
        }
        catch (Exception e)
        {
            // Nobody awaits a launch, so an error here would leave the navigator preparing for the rest of the round.
            Log.Error($"Adventure {adventure.ID} could not be built: {e}");
            destination = null;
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

        // Whatever becomes of the airship, the world is known and goes once nobody is there (CFVoyageCleanupSystem).
        var world = EnsureComp<CFVoyageWorldComponent>(target.Map);
        world.Navigator = ent;
        world.Network = target.Network;
        world.Home = ent.Comp.Home.Value;

        if (target.Landing is { } landing)
            _shuttle.FTLToCoordinates(airship, airship.Comp, landing, Angle.Zero);
        else
            _shuttle.FTLToDock(airship, airship.Comp, target.Beside!.Value);

        UpdateUi(ent);
        return true;
    }

    /// <summary>
    /// The jump out has begun, so nobody else can board: where the crew is not the one the adventure's fights were set
    /// out for, they are set out again for it.
    /// </summary>
    private void MusterFor(CFAirshipNavigatorComponent navigator, List<EntityUid> aboard)
    {
        var muster = navigator.Muster;
        navigator.Muster = null;
        if (muster == null)
            return;

        // Sized from one who is up and there, so nobody dead or away is counted.
        foreach (var member in aboard)
        {
            if (_mobState.IsDead(member) || TryComp(member, out SSDIndicatorComponent? ssd) && ssd.IsSSD)
                continue;

            var crew = _experience.Party(member);
            if (crew != navigator.MusteredFor)
                muster.Again(crew.Level, crew.Size, mob => Del(mob));

            navigator.MusteredFor = crew;
            return;
        }
    }

    /// <summary>Makes every character aboard the airship one crew, and returns them.</summary>
    private List<EntityUid> SignOnCrew(EntityUid airship)
    {
        var aboard = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFPlayerCharacterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == airship)
                aboard.Add(uid);
        }

        _experience.SignOn(aboard);
        return aboard;
    }

    /// <summary>Loads a player-made adventure's map, or builds a random one's and puts the crew's quests in it.</summary>
    private async Task<CFDestination?> Prepare(CFAdventurePrototype adventure, EntityUid user,
        CFAirshipNavigatorComponent navigator)
    {
        CFDestination? destination;
        if (adventure.Kind == CFAdventureKind.PlayerMade)
        {
            destination = _planets.LoadMade(adventure);
        }
        else
        {
            var site = _prototypes.Index(adventure.Planet!.Value);
            navigator.MusteredFor = _experience.Party(user);
            var partySize = navigator.MusteredFor.Size;
            var muster = navigator.Muster;
            // An adventure with a world is a small planet below: sky to sink through, hills, and the site.
            var planet = adventure.World != null
                ? await _below.BuildVoyage(adventure, site, partySize, _random.Next(), queue: false, paced: true, muster: muster)
                : await _planets.Generate(site, adventure.Level, partySize, _random.Next(), adventure.Site, paced: true, muster: muster);
            destination = planet is { } built ? new CFDestination(built.Map, built.Landing, null, built.Network) : null;

            // The quests the crew holds here: their item, quarry and objectives go in round the site's deepest point.
            if (planet is { } world && !TerminatingOrDeleted(world.Map))
            {
                try
                {
                    _quests.PlaceQuests(adventure.ID, world.Map, world.Deepest, user,
                        HasComp<CFPlanetBelowComponent>(world.Map) ? _below.QuestGround(world.Map) : null, muster,
                        world.Entrance);
                }
                catch (Exception e)
                {
                    // The world stands and the voyage can go without them. Thrown on, the world would be lost track of.
                    Log.Error($"The quests of {adventure.ID} could not be placed: {e}");
                }
            }
        }

        return destination;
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
            _quests.AdventureQuests(), ent.Comp.CoreBy);
        _ui.SetUiState(ent.Owner, CFAirshipNavigatorUiKey.Key, state);
    }
}
