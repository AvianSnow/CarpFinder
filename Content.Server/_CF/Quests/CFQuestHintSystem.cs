using System.Linq;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Party;
using Content.Shared.CF.Quests;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Quests;

/// <summary>What Seek told a player: a trail of footprints, a glint, or only a line.</summary>
public sealed record CFQuestHint(EntityUid Target, List<CFRouteStep> Trail, bool Glint, string? Line);

/// <summary>
/// Seek also looks for the next thing the seeker's company's quests want: a success leaves a short run of footprints
/// toward it, a failure still says which way.
/// </summary>
public sealed partial class CFQuestHintSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFQuestBoardSystem _quests = default!;
    [Dependency] private CFQuestRouteSystem _route = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>The DC by the quest's level, 1 to 5.</summary>
    private static readonly int[] Dcs = { 15, 16, 18, 19, 20 };

    private const int ShortTrail = 6;
    private const int LongTrail = 15;

    /// <summary>30 feet: nearer the spot Sought than this and the thing itself glints.</summary>
    private const float GlintTiles = 6f;

    private const int SearchSteps = 400;

    private static readonly TimeSpan Held = TimeSpan.FromSeconds(10);

    private readonly record struct Candidate(EntityUid Target, CFQuestEntry Entry, CFQuestPrototype Quest);

    [SubscribeLocalEvent]
    private void OnSeek(ref CFSeekEvent args)
    {
        var seeker = args.Seeker;
        if (Pick(seeker) is not var (candidate, route))
            return;

        var held = EnsureComp<CFQuestHintedComponent>(seeker);
        if (_timing.CurTime >= held.Until)
        {
            var dc = Dcs[Math.Clamp(candidate.Quest.Level, 1, Dcs.Length) - 1];
            held.Degree = CFDefense.Roll(_random, _conditions.PerceptionModifier(seeker), dc);
            held.Until = _timing.CurTime + Held;
        }

        Tell(seeker, candidate, Build(seeker, args.Spot, held.Degree, candidate, route));
    }

    /// <summary>What a Seek round <paramref name="spot"/> with this degree of success finds, or null with nothing to find.</summary>
    public CFQuestHint? Answer(EntityUid seeker, MapCoordinates spot, CFDegree degree)
    {
        return Pick(seeker) is var (candidate, route) ? Build(seeker, spot, degree, candidate, route) : null;
    }

    /// <summary>The open quest thing nearest the seeker on foot, else in a straight line, and the walk to it.</summary>
    private (Candidate, List<CFRouteStep>?)? Pick(EntityUid seeker)
    {
        var found = new List<Candidate>();
        var here = Transform(seeker).MapUid;
        var query = EntityQueryEnumerator<CFQuestHintComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var hint, out var xform))
        {
            if (here == null || xform.MapUid is not { } map || !_route.SameStack(here.Value, map) ||
                _quests.OpenEntry(seeker, hint.Board, hint.EntryId) is not var (entry, quest) ||
                !StillWanted(uid, entry, quest))
            {
                continue;
            }

            found.Add(new Candidate(uid, entry, quest));
        }

        if (found.Count == 0)
            return null;

        var goals = found.Select(c => Transform(c.Target).Coordinates).ToList();
        var route = _route.Find(Transform(seeker).Coordinates, goals, SearchSteps, out var goal);
        if (route != null)
            return (found[goal], route);

        var from = _transform.GetWorldPosition(seeker);
        return (found.MinBy(c => (_transform.GetWorldPosition(c.Target) - from).LengthSquared()), null);
    }

    private bool StillWanted(EntityUid uid, CFQuestEntry entry, CFQuestPrototype quest)
    {
        if (TryComp(uid, out CFQuestTargetComponent? target))
        {
            if (target.Used || target.Objective >= quest.Objectives.Count || HasComp<CFQuestEscortComponent>(uid) ||
                HasComp<CFQuestDefenseComponent>(uid))
            {
                return false;
            }

            var previous = target.Objective - 1;
            return !quest.Objectives[target.Objective].AfterPrevious || previous < 0 ||
                   entry.Done.Count > previous && entry.Done[previous] >= quest.Objectives[previous].Amount;
        }

        // A quarry is wanted while it lives, a crate while something is still in it.
        if (HasComp<MobStateComponent>(uid))
            return _mobState.IsAlive(uid);

        return HasComp<ContainerManagerComponent>(uid) &&
               _containers.GetAllContainers(uid).Any(c => c.ContainedEntities.Count > 0);
    }

    private CFQuestHint Build(EntityUid seeker, MapCoordinates spot, CFDegree degree, Candidate candidate,
        List<CFRouteStep>? route)
    {
        var target = candidate.Target;
        var there = _route.Step(Transform(target).Coordinates);
        var start = _route.Step(Transform(seeker).Coordinates);
        var where = start is { } a && there is { } b ? _route.Where(a, b) : Loc.GetString("cf-quest-where-near");
        var trail = new List<CFRouteStep>();

        if (!degree.IsSuccess())
            return new CFQuestHint(target, trail, false, Loc.GetString("cf-quest-hint-fail", ("where", where)));

        if (route == null)
            return new CFQuestHint(target, trail, false, Loc.GetString("cf-quest-hint-level", ("where", where)));

        var at = _transform.GetMapCoordinates(target);
        if (at.MapId == spot.MapId && (at.Position - spot.Position).Length() <= GlintTiles)
            return new CFQuestHint(target, trail, true, Loc.GetString("cf-quest-hint-glint"));

        var length = degree == CFDegree.CriticalSuccess ? LongTrail : ShortTrail;
        trail.AddRange(route.Skip(1).TakeWhile(s => s.Map == route[0].Map).Take(length));

        // Footprints stay on the seeker's level, so say which way the stairs lead.
        var line = there is { } end && end.Map != route[0].Map
            ? Loc.GetString("cf-quest-hint-level", ("where", where))
            : Loc.GetString("cf-quest-hint-trail");
        return new CFQuestHint(target, trail, false, line);
    }

    /// <summary>The line to the seeker, and the sight of it to the seeker and their company on the same map.</summary>
    private void Tell(EntityUid seeker, Candidate candidate, CFQuestHint hint)
    {
        if (hint.Line != null)
            _popup.PopupEntity(hint.Line, seeker, seeker, PopupType.Large);

        EntityEventArgs? sight = hint.Glint
            ? new CFQuestGlintEvent(GetNetCoordinates(Transform(hint.Target).Coordinates))
            : hint.Trail.Count > 0
                ? new CFQuestFootprintsEvent(hint.Trail.Select(s => GetNetCoordinates(_route.ToCoordinates(s))).ToList())
                : null;
        if (sight == null)
            return;

        var map = Transform(seeker).MapUid;
        var viewers = EntityQueryEnumerator<CFPlayerCharacterComponent, ActorComponent, TransformComponent>();
        while (viewers.MoveNext(out var uid, out _, out var actor, out var xform))
        {
            if (xform.MapUid == map && (uid == seeker || _quests.MayWorkOn(uid, candidate.Entry)))
                RaiseNetworkEvent(sight, actor.PlayerSession);
        }
    }
}
