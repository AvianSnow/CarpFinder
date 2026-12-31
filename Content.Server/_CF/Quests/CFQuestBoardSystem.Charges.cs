using Content.Shared.CF.Adventure;
using Content.Server.CF.Adventure;
using Content.Server.CF.Companions;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.Shuttles.Components;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Quests;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Quests;

/// <summary>
/// The two quests where something is put in the players' care (<see cref="CFQuestChargeComponent"/>). Escort: a
/// person who follows the one who found them, and counts once aboard an airship. Defense and control: a ward that
/// draws waves of monsters once woken, and counts once it has stood long enough. If either dies, the quest stays
/// taken and its things are put in the adventure again on the next voyage.
/// </summary>
public sealed partial class CFQuestBoardSystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFGOAPDriverSystem _driver = default!;
    [Dependency] private CFGOAPSightSensorSystem _sight = default!;

    /// <summary>How often a person in someone's care and a ward under attack are looked at.</summary>
    private static readonly TimeSpan ChargeCheck = TimeSpan.FromSeconds(1);

    /// <summary>How near and how far from its ward, in steps, a wave comes from.</summary>
    private const int RaidMinSteps = 8;

    private const int RaidMaxSteps = 18;

    /// <summary>The smoke a person brought home leaves as they go below decks, and a broken ward leaves.</summary>
    private static readonly EntProtoId Puff = "CFSummonPuff";

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        // Gathered first: counting can finish a quest, delete the person and change the board.
        var arrived = new List<Entity<CFQuestTargetComponent>>();
        var escorts = EntityQueryEnumerator<CFQuestEscortComponent, CFQuestTargetComponent>();
        while (escorts.MoveNext(out var uid, out var escort, out var target))
        {
            if (escort.NextCheck > now)
                continue;

            escort.NextCheck = now + ChargeCheck;
            if (OnAirship(uid))
                arrived.Add((uid, target));
        }

        foreach (var ent in arrived)
        {
            Arrive(ent);
        }

        var held = new List<Entity<CFQuestTargetComponent>>();
        var defenses = EntityQueryEnumerator<CFQuestDefenseComponent, CFQuestTargetComponent>();
        while (defenses.MoveNext(out var uid, out var defense, out var target))
        {
            if (defense.NextCheck > now)
                continue;

            defense.NextCheck = now + ChargeCheck;
            if (Defend((uid, target), defense, now))
                held.Add((uid, target));
        }

        foreach (var ent in held)
        {
            Hold(ent);
        }
    }

    /// <summary>The person follows <paramref name="user"/>, as a companion that never fights, until brought aboard.</summary>
    private void StartEscort(Entity<CFQuestTargetComponent> ent, EntityUid user)
    {
        var escort = EnsureComp<CFQuestEscortComponent>(ent);
        escort.Master = user;
        escort.NextCheck = _timing.CurTime + ChargeCheck;

        _companions.Bind(user, ent);
        if (TryComp(ent, out CFCompanionComponent? companion))
        {
            companion.Peaceful = true;
            Dirty(ent, companion);
        }

        _companions.ComeAlong(ent);
        _popup.PopupEntity(Loc.GetString("cf-quest-escort-start", ("name", Name(ent))), ent, user, PopupType.Medium);
    }

    /// <summary>Aboard: the objective counts, and the person goes below decks.</summary>
    private void Arrive(Entity<CFQuestTargetComponent> ent)
    {
        if (!TryFindQuest(ent, out var board, out var entry, out var quest, out var objective))
        {
            Unbind(ent);
            return;
        }

        var master = Comp<CFQuestEscortComponent>(ent).Master;
        var payee = !TerminatingOrDeleted(master) ? master : entry.Taker ?? master;
        Unbind(ent);

        var coords = _transform.GetMoverCoordinates(ent);
        _popup.PopupCoordinates(Loc.GetString("cf-quest-escort-aboard", ("name", Name(ent))), coords, PopupType.Medium);
        Count(ent, board, entry, quest, objective, payee, null);

        SpawnAtPosition(Puff, coords);
        QueueDel(ent);
    }

    /// <summary>Lets a person go: no longer anyone's companion, or in anyone's care for a quest.</summary>
    private void Unbind(EntityUid uid)
    {
        RemComp<CFQuestEscortComponent>(uid);
        if (HasComp<CFCompanionComponent>(uid))
            RemComp<CFCompanionComponent>(uid);
    }

    /// <summary>
    /// Whether a creature stands aboard an airship: a grid of its own, not a map's ground or an island held in place,
    /// with a helm on it.
    /// </summary>
    public bool OnAirship(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || grid == xform.MapUid
            || !HasComp<ShuttleComponent>(grid) || HasComp<CFAnchoredGridComponent>(grid))
        {
            return false;
        }

        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var console))
        {
            if (console.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>The ward wakes, and the first wave is on its way.</summary>
    private void StartDefense(Entity<CFQuestTargetComponent> ent, EntityUid user, CFQuestDefense hold)
    {
        var now = _timing.CurTime;
        var defense = EnsureComp<CFQuestDefenseComponent>(ent);
        defense.Starter = user;
        defense.StartedAt = now;
        defense.NextWave = 0;
        defense.NextCheck = now + ChargeCheck;
        defense.Raiders.Clear();

        _popup.PopupEntity(Loc.GetString("cf-quest-ward-start", ("seconds", (int) hold.Seconds)), ent, PopupType.Large);
        Defend(ent, defense, now);
    }

    /// <summary>Sends the waves that are due. True once the ward has stood its time.</summary>
    private bool Defend(Entity<CFQuestTargetComponent> ent, CFQuestDefenseComponent defense, TimeSpan now)
    {
        if (Objective(ent) is not { Defense: { } hold })
        {
            StopDefense(ent);
            return false;
        }

        var elapsed = (now - defense.StartedAt).TotalSeconds;
        while (defense.NextWave < hold.Waves.Count && hold.Waves[defense.NextWave].At <= elapsed)
        {
            Raid(ent, defense, hold.Waves[defense.NextWave]);
            defense.NextWave++;
        }

        return elapsed >= hold.Seconds;
    }

    /// <summary>One wave comes at the ward from out of sight round it, and goes for it before anyone else.</summary>
    private void Raid(EntityUid ward, CFQuestDefenseComponent defense, CFQuestWave wave)
    {
        // A wave is fitted to the quest's threat for the party that woke the ward, less the raiders of earlier waves
        // still standing: waves that pile up are one fight, never past what the quest's tier allows.
        var standing = 0;
        foreach (var raider in defense.Raiders)
        {
            if (!TerminatingOrDeleted(raider) && !_mobState.IsDead(raider))
                standing += CostNow(raider, defense.Starter);
        }

        CFQuestPrototype? quest = null;
        if (TryComp(ward, out CFQuestTargetComponent? target) && TryFindQuest((ward, target), out _, out _, out var found, out _))
            quest = found;

        var coming = FitQuestGroup(quest, wave.Mobs, defense.Starter, standing);
        if (coming.Count == 0)
            return;

        var spots = Spots(Transform(ward).Coordinates, coming.Count, new HashSet<Vector2i>(), RaidMinSteps, RaidMaxSteps);
        for (var i = 0; i < coming.Count; i++)
        {
            var mob = SpawnQuestMob(coming[i].Id, spots[i], coming[i].Weak);
            defense.Raiders.Add(mob);
            EnsureComp<CFGOAPSiegeComponent>(mob).Target = ward;
            if (!TryComp(mob, out CFGOAPComponent? brain))
                continue;

            // Sent from out of earshot, it must not doze off before it gets there.
            brain.NeverSleeps = true;
            _sight.Follow((mob, brain), ward);
            brain.NextThink = TimeSpan.Zero;
            _driver.Wake((mob, brain));
        }

        _popup.PopupEntity(Loc.GetString("cf-quest-ward-wave"), ward, PopupType.MediumCaution);
    }

    /// <summary>The ward has stood: the objective counts, and the raiders left turn on whoever is about.</summary>
    private void Hold(Entity<CFQuestTargetComponent> ent)
    {
        var defense = Comp<CFQuestDefenseComponent>(ent);
        var starter = defense.Starter;
        StopDefense(ent);

        if (!TryFindQuest(ent, out var board, out var entry, out var quest, out var objective))
            return;

        var payee = !TerminatingOrDeleted(starter) ? starter : entry.Taker ?? starter;
        _popup.PopupEntity(Loc.GetString("cf-quest-ward-held"), ent, PopupType.Large);
        Count(ent, board, entry, quest, objective, payee, null);
    }

    /// <summary>Ends a ward's defense, held or not, and lets its raiders choose for themselves again.</summary>
    private void StopDefense(EntityUid ward)
    {
        if (!TryComp(ward, out CFQuestDefenseComponent? defense))
            return;

        foreach (var raider in defense.Raiders)
        {
            if (TerminatingOrDeleted(raider))
                continue;

            RemComp<CFGOAPSiegeComponent>(raider);
            if (TryComp(raider, out CFGOAPComponent? brain))
                brain.NeverSleeps = false;
        }

        RemComp<CFQuestDefenseComponent>(ward);
    }

    // MobStateComponent + MobStateChangedEvent belongs to SharedStunSystem, so this listens to the broadcast.
    [SubscribeLocalEvent]
    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead && TryComp(args.Target, out CFQuestTargetComponent? target))
            Lost((args.Target, target));
    }

    /// <summary>
    /// A person or ward in the players' care died. The quest stays taken, and its things are put in the adventure again
    /// on the next voyage.
    /// </summary>
    private void Lost(Entity<CFQuestTargetComponent> ent)
    {
        if (!TryFindQuest(ent, out var board, out var entry, out var quest, out var objective) ||
            (!objective.Escort && objective.Defense == null))
        {
            return;
        }

        var ward = objective.Defense != null;
        var said = Loc.GetString(ward ? "cf-quest-ward-lost" : "cf-quest-escort-lost",
            ("name", Name(ent)), ("quest", Loc.GetString(quest.Name)));
        var coords = _transform.GetMoverCoordinates(ent);
        _popup.PopupCoordinates(said, coords, PopupType.LargeCaution);
        if (entry.Taker is { } taker && !TerminatingOrDeleted(taker))
            _popup.PopupEntity(said, taker, taker, PopupType.LargeCaution);

        StopDefense(ent);
        Unbind(ent);
        RemComp<CFQuestTargetComponent>(ent);
        entry.PlacedOn = null;

        // A ward does not lie there broken: it crumbles.
        if (ward)
        {
            SpawnAtPosition(Puff, coords);
            QueueDel(ent);
        }

        UpdateUi(board);
    }

    /// <summary>
    /// Lets go of everything in a quest's care, as it is given up or done some other way: a person no longer follows,
    /// and a ward's defense stops.
    /// </summary>
    private void Release(EntityUid board, CFQuestEntry entry)
    {
        var found = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFQuestTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            if (target.Board == board && target.EntryId == entry.Id)
                found.Add(uid);
        }

        foreach (var uid in found)
        {
            StopDefense(uid);
            if (HasComp<CFQuestEscortComponent>(uid))
                Unbind(uid);
        }
    }

    /// <summary>Whether a quest's objective wants an item handed over.</summary>
    private bool Wants(Entity<CFQuestTargetComponent> ent)
    {
        return Objective(ent)?.Wants != null;
    }

    /// <summary>The objective a placed target is for, or null when its quest is gone.</summary>
    private CFQuestObjective? Objective(Entity<CFQuestTargetComponent> ent)
    {
        return TryFindQuest(ent, out _, out _, out _, out var objective) ? objective : null;
    }

    /// <summary>The board, quest and objective a placed target belongs to, whoever asks.</summary>
    private bool TryFindQuest(
        Entity<CFQuestTargetComponent> ent,
        out Entity<CFQuestBoardComponent> board,
        out CFQuestEntry entry,
        out CFQuestPrototype quest,
        out CFQuestObjective objective)
    {
        board = default;
        entry = default!;
        quest = default!;
        objective = default!;

        if (ent.Comp.Board is not { } boardUid || !TryComp(boardUid, out CFQuestBoardComponent? comp) ||
            Find((boardUid, comp), ent.Comp.EntryId) is not { } found ||
            !_prototypes.TryIndex(found.Quest, out var proto) ||
            ent.Comp.Objective >= proto.Objectives.Count)
        {
            return false;
        }

        board = (boardUid, comp);
        entry = found;
        quest = proto;
        Pad(entry, quest);
        objective = proto.Objectives[ent.Comp.Objective];
        return true;
    }
}

/// <summary>A person following someone home for a quest. They count once aboard an airship.</summary>
[RegisterComponent]
public sealed partial class CFQuestEscortComponent : Component
{
    /// <summary>Who they follow, and who is paid when they are brought aboard.</summary>
    [ViewVariables]
    public EntityUid Master;

    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>A quest's ward under attack: when its defense began, and what it has drawn so far.</summary>
[RegisterComponent]
public sealed partial class CFQuestDefenseComponent : Component
{
    /// <summary>Who woke it, and who is paid when it holds.</summary>
    [ViewVariables]
    public EntityUid Starter;

    [ViewVariables]
    public TimeSpan StartedAt;

    /// <summary>The next of the defense's waves to come.</summary>
    [ViewVariables]
    public int NextWave;

    [ViewVariables]
    public List<EntityUid> Raiders = new();

    [ViewVariables]
    public TimeSpan NextCheck;
}
