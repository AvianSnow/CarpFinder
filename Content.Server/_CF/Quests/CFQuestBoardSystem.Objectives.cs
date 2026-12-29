using System.Linq;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Quests;
using Content.Shared.Doors.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Server.CF.Quests;

/// <summary>
/// The half of quests that happens in an adventure: when a company sets course for the adventure a quest of theirs
/// names, the quest's item, quarry and objectives are put in the world as it is built, round its deepest point; and
/// using an objective there counts toward the quest.
/// </summary>
public sealed partial class CFQuestBoardSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private CFAdjustmentSystem _adjustment = default!;
    [Dependency] private CFQuestRouteSystem _route = default!;

    /// <summary>What a fetch quest's item is left in, in its adventure.</summary>
    public static readonly EntProtoId QuestCache = "CFLargeWoodenCrate";

    /// <summary>How far, in steps, from the deepest point a quest's things may be put.</summary>
    private const int MaxSpotSteps = 40;

    /// <summary>The longest walk a chain of clues is laid along.</summary>
    private const int ChainMaxSteps = 2000;

    /// <summary>How far off that walk a clue may lie.</summary>
    private const int ChainOffStep = 2;

    /// <summary>How many tiles apart a quest's things are put where there is room.</summary>
    private const int SpotSpacing = 4;

    /// <summary>How far a filtered search goes when too few places are near.</summary>
    private const int MaxFilteredSteps = 200;

    /// <summary>
    /// How many steps from the deepest point a quest's fight (its quarry, an objective that wakes an ambush or a defense)
    /// is put at least, where there is such a place: past the 12 tiles a monster sees, so the deepest room's own
    /// encounter does not join it.
    /// </summary>
    private const int ApartFromDeepest = 18;

    /// <summary>How far, in steps, a quest's fight may be put from the deepest point.</summary>
    private const int ApartMaxSteps = 60;

    /// <summary>How many tiles apart a quarry too strong for the party, even weak, is set out, to be met one at a time.</summary>
    private const int ApartSpacing = 14;

    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>
    /// The taken quests that take place in an adventure, for the airship navigator.
    /// </summary>
    public List<CFNavigatorQuest> AdventureQuests()
    {
        var list = new List<CFNavigatorQuest>();
        var query = EntityQueryEnumerator<CFQuestBoardComponent>();
        while (query.MoveNext(out _, out var board))
        {
            foreach (var entry in board.Quests)
            {
                if (entry.Taker == null || Deleted(entry.Taker) || !_prototypes.TryIndex(entry.Quest, out var quest) ||
                    quest.Adventure is not { } adventure)
                {
                    continue;
                }

                list.Add(new CFNavigatorQuest(adventure, quest.Name, entry.TakerName ?? string.Empty));
            }
        }

        return list;
    }

    /// <summary>
    /// Puts the things of every quest <paramref name="user"/>'s company holds in <paramref name="adventure"/> into the
    /// world just built for it on <paramref name="map"/>, round <paramref name="deepest"/>: a fetch quest's item in a
    /// crate, a kill quest's quarry, and each objective. A quest whose things already stand in a world still there is
    /// left alone. Returns how many quests were placed.
    /// </summary>
    public int PlaceQuests(ProtoId<CFAdventurePrototype> adventure, EntityUid map, EntityCoordinates deepest, EntityUid user,
        Func<EntityUid, Vector2i, bool>? allowed = null, CFMuster? muster = null,
        EntityCoordinates? entrance = null)
    {
        var placed = 0;
        var taken = new HashSet<Vector2i>();
        var party = _experience.Party(user);
        var query = EntityQueryEnumerator<CFQuestBoardComponent>();
        while (query.MoveNext(out var boardUid, out var board))
        {
            foreach (var entry in board.Quests)
            {
                if (entry.Taker == null || !MayWorkOn(user, entry) || !_prototypes.TryIndex(entry.Quest, out var quest) ||
                    quest.Adventure != adventure)
                {
                    continue;
                }

                if (entry.PlacedOn is { } before && !TerminatingOrDeleted(before))
                    continue;

                Pad(entry, quest);
                Place(boardUid, entry, quest, deepest, taken, allowed, party.Level, party.Size, muster, entrance);
                entry.PlacedOn = map;
                placed++;
            }
        }

        return placed;
    }

    private void Place(EntityUid board, CFQuestEntry entry, CFQuestPrototype quest, EntityCoordinates centre,
        HashSet<Vector2i> taken, Func<EntityUid, Vector2i, bool>? allowed, int partyLevel, int partySize, CFMuster? muster,
        EntityCoordinates? entrance)
    {
        // What is still to be brought lies in a crate.
        var items = new List<EntProtoId>();
        for (var i = 0; i < quest.Items.Count; i++)
        {
            var item = quest.Items[i];
            if (!item.Seed || item.Entities.Count == 0)
                continue;

            for (var n = entry.Delivered[i]; n < item.Amount; n++)
            {
                items.Add(item.Entities[0]);
            }
        }

        if (items.Count > 0)
        {
            var crate = SpawnAtPosition(QuestCache, Spots(centre, 1, taken, allowed)[0]);
            foreach (var id in items)
            {
                Stow(crate, SpawnAtPosition(id, Transform(crate).Coordinates));
            }

            Hint(crate, board, entry);
        }

        // The quarry still to be slain: one fight, built to the quest's threat for the party. It must all appear, so
        // what costs too much comes weak; what is still too much is set out far apart, to be met one at a time. It
        // stands out of sight of the deepest room, whose own encounter would otherwise join the fight.
        var quarry = new List<EntProtoId>();
        for (var i = 0; i < quest.Kills.Count; i++)
        {
            var kill = quest.Kills[i];
            if (!kill.Spawn || kill.Entities.Count == 0)
                continue;

            for (var n = entry.Slain[i]; n < kill.Amount; n++)
            {
                quarry.Add(kill.Entities[0]);
            }
        }

        if (quarry.Count > 0)
        {
            var held = new HashSet<Vector2i>();
            CFMuster.SetOut(muster, partyLevel, partySize, (level, size) =>
            {
                var mobs = new List<EntityUid>();
                if (!centre.IsValid(EntityManager))
                    return mobs;

                // Set out again for another crew, the quarry gives up its old places first.
                taken.ExceptWith(held);
                var before = new HashSet<Vector2i>(taken);

                var budget = CFEncounterRules.Budget(CFEncounterRules.QuestThreat(quest.Tier), size);
                var (weak, cost) = CFEncounterRules.WeakenToFit(QuestLevels(quarry, level), level, budget);
                var spacing = SpotSpacing;
                if (cost > budget)
                {
                    spacing = ApartSpacing;
                    Log.Warning($"Quest {quest.ID}: its quarry costs {cost} XP for a party of {size} at level {level}, " +
                        $"over the {budget} XP its tier allows even weak, so it is set out apart.");
                }

                var spots = Spots(centre, quarry.Count, taken, ApartFromDeepest, ApartMaxSteps, allowed, spacing);
                for (var n = 0; n < quarry.Count; n++)
                {
                    var mob = SpawnQuestMob(quarry[n], spots[n], weak[n]);
                    Hint(mob, board, entry);
                    mobs.Add(mob);
                }

                held = new HashSet<Vector2i>(taken);
                held.ExceptWith(before);
                return mobs;
            });
        }

        PlaceObjectives(board, entry, quest, centre, taken, allowed, entrance);
    }

    /// <summary>
    /// Every objective, done ones too, so what was read can be read again. A chain of clues (papers, with the
    /// objective after them that waits for them) is laid along the walk from the entrance to what they lead to, and
    /// each paper says where the next one is.
    /// </summary>
    private void PlaceObjectives(EntityUid board, CFQuestEntry entry, CFQuestPrototype quest, EntityCoordinates centre,
        HashSet<Vector2i> taken, Func<EntityUid, Vector2i, bool>? allowed, EntityCoordinates? entrance)
    {
        var spots = new List<EntityCoordinates>?[quest.Objectives.Count];
        for (var i = 0; i < quest.Objectives.Count; i++)
        {
            var objective = quest.Objectives[i];

            // A person brought home, or a ward held, is not there to be found again. A chain waits for its end.
            if ((objective.Escort || objective.Defense != null) && entry.Done[i] >= objective.Amount || Chains(quest, i))
                continue;

            // An objective that wakes a fight (an ambush, a defense) stands out of sight of the deepest room, as the
            // quarry does, so its fight is not the boss room's too.
            var fights = objective.Ambush.Count > 0 || objective.Defense != null;
            spots[i] = fights
                ? Spots(centre, objective.Amount, taken, ApartFromDeepest, ApartMaxSteps, allowed)
                : Spots(centre, objective.Amount, taken, allowed);
        }

        for (var i = 0; i < quest.Objectives.Count; i++)
        {
            if (Chains(quest, i))
                spots[i] = ChainSpots(quest, quest.Objectives[i].Amount, spots[i + 1]![0], centre, taken, allowed, entrance);
        }

        var placed = new List<EntityCoordinates>();
        for (var i = 0; i < quest.Objectives.Count; i++)
        {
            if (spots[i] is not { } at)
                continue;

            var objective = quest.Objectives[i];
            for (var n = 0; n < at.Count; n++)
            {
                var target = SpawnAtPosition(objective.Target, at[n]);
                placed.Add(at[n]);
                var comp = EnsureComp<CFQuestTargetComponent>(target);
                comp.Board = board;
                comp.EntryId = entry.Id;
                comp.Objective = i;
                comp.Index = n;
                Hint(target, board, entry);
                comp.Used = n < entry.Done[i];
                if (objective.Texts.Count > 0)
                    comp.Text = objective.Texts[n % objective.Texts.Count];

                if (!TryComp(target, out CFQuestPaperClueComponent? clue))
                    continue;

                // Read clues are remembered one by one, as they may be read in any order.
                comp.Used = entry.ReadClues.Contains(new Vector2i(i, n));
                clue.WasRead = comp.Used;
                if (comp.Text is not { } story)
                    continue;

                var where = Loc.GetString("cf-quest-where-near");
                if (Chains(quest, i))
                {
                    var next = n + 1 < at.Count ? at[n + 1] : spots[i + 1]![0];
                    if (_route.Step(at[n]) is { } here && _route.Step(next) is { } there)
                        where = _route.Where(here, there);
                }

                Write((target, clue), Loc.GetString(story, ("where", where)));
            }
        }

        // After every target stands, so no sign takes another's tile.
        foreach (var at in placed)
        {
            LaySigns(at, taken, allowed, entrance);
        }
    }

    /// <summary>
    /// Strews three or four signs round a quest's thing, on free floor within a few steps of it, on the side of
    /// the entrance where there is one.
    /// </summary>
    private void LaySigns(EntityCoordinates thing, HashSet<Vector2i> taken, Func<EntityUid, Vector2i, bool>? allowed,
        EntityCoordinates? entrance)
    {
        if (_transform.GetGrid(thing) is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var start = _maps.CoordinatesToTile(gridUid, grid, thing);
        var distance = new Dictionary<Vector2i, int> { [start] = 0 };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        var free = new List<Vector2i>();
        while (open.TryDequeue(out var tile))
        {
            if (!taken.Contains(tile) && Free(gridUid, grid, tile) && (allowed == null || allowed(gridUid, tile)))
                free.Add(tile);

            if (distance[tile] >= SignSteps)
                continue;

            foreach (var step in Steps)
            {
                var next = tile + step;
                if (distance.ContainsKey(next) || !_route.Walkable(gridUid, grid, next))
                    continue;

                distance[next] = distance[tile] + 1;
                open.Enqueue(next);
            }
        }

        var count = _random.Next(3, 5);
        _random.Shuffle(free);
        if (entrance is { } from && from.IsValid(EntityManager))
        {
            var door = _transform.ToMapCoordinates(from).Position;
            free = free
                .OrderBy(tile => (_transform.ToMapCoordinates(_maps.GridTileToLocal(gridUid, grid, tile)).Position - door)
                    .LengthSquared())
                .Take(Math.Max(free.Count / 2, count))
                .ToList();
            _random.Shuffle(free);
        }

        for (var n = 0; n < count && n < free.Count; n++)
        {
            taken.Add(free[n]);
            SpawnAtPosition(_random.Pick(Signs), _maps.GridTileToLocal(gridUid, grid, free[n]));
        }
    }

    private const int SignSteps = 5;
    private static readonly EntProtoId[] Signs = { "CFQuestSignBlood", "CFQuestSignCloth", "CFQuestSignLantern" };

    /// <summary>Lets Seek find a thing this quest put down.</summary>
    private void Hint(EntityUid uid, EntityUid board, CFQuestEntry entry)
    {
        var hint = EnsureComp<CFQuestHintComponent>(uid);
        hint.Board = board;
        hint.EntryId = entry.Id;
    }

    /// <summary>Whether an objective is papers leading to the objective after it.</summary>
    private bool Chains(CFQuestPrototype quest, int index)
    {
        return index + 1 < quest.Objectives.Count && quest.Objectives[index + 1].AfterPrevious &&
               _prototypes.TryIndex(quest.Objectives[index].Target, out var target) &&
               target.TryComp(out CFQuestPaperClueComponent? _, Factory);
    }

    /// <summary>
    /// <paramref name="count"/> places spread along the walk from <paramref name="entrance"/> to
    /// <paramref name="end"/>, the first nearest the entrance. With no such walk they lie round
    /// <paramref name="centre"/> like anything else.
    /// </summary>
    private List<EntityCoordinates> ChainSpots(CFQuestPrototype quest, int count, EntityCoordinates end,
        EntityCoordinates centre, HashSet<Vector2i> taken, Func<EntityUid, Vector2i, bool>? allowed,
        EntityCoordinates? entrance)
    {
        List<CFRouteStep>? walk = null;
        if (entrance is { } from)
        {
            var goals = new List<EntityCoordinates> { end };
            // Only on ground that is kept: a walk that crosses a coming hill or tree would leave a clue under it.
            walk = _route.Find(from, goals, ChainMaxSteps, out _, allowed);
        }

        if (walk == null)
        {
            Log.Warning($"Quest {quest.ID}: no walk from the entrance, so its clues lie round the deepest point.");
            return Spots(centre, count, taken, allowed);
        }

        var spots = new List<EntityCoordinates>(count);
        for (var n = 0; n < count; n++)
        {
            var step = walk[(walk.Count - 1) * (2 * n + 1) / (2 * count)];
            spots.Add(Spots(_route.ToCoordinates(step), 1, taken, 1, ChainOffStep, allowed)[0]);
        }

        return spots;
    }

    /// <summary>
    /// The level of each creature, from its prototype. Something with no combat stats counts as more than 4 levels
    /// below the party: it costs nothing against a budget.
    /// </summary>
    private List<int> QuestLevels(IReadOnlyList<EntProtoId> mobs, int partyLevel)
    {
        var levels = new List<int>(mobs.Count);
        foreach (var id in mobs)
        {
            levels.Add(_prototypes.TryIndex(id, out var proto) && proto.TryComp(out CFCombatantComponent? combat, Factory)
                ? combat.Level
                : partyLevel + CFExperienceAwards.MinRelative - 1);
        }

        return levels;
    }

    /// <summary>A quest's monster, weak when its fight's budget says so.</summary>
    private EntityUid SpawnQuestMob(EntProtoId id, EntityCoordinates where, bool weak)
    {
        var mob = SpawnAtPosition(id, where);
        if (weak)
            _adjustment.Adjust(mob, CFAdjustmentKind.Weak);

        return mob;
    }

    /// <summary>
    /// Fits a quest's group that may come smaller (an ambush, a wave) to the quest's threat for
    /// <paramref name="user"/>'s party, less <paramref name="alreadyThere"/> XP of its own side still standing: weak
    /// first, then the costliest left out. Returns each kept creature and whether it is weak.
    /// </summary>
    private List<(EntProtoId Id, bool Weak)> FitQuestGroup(CFQuestPrototype? quest, IReadOnlyList<EntProtoId> mobs,
        EntityUid user, int alreadyThere = 0)
    {
        var (partyLevel, partySize) = _experience.Party(user);
        var threat = CFEncounterRules.QuestThreat(quest?.Tier ?? CFQuestTier.Moderate);
        var budget = Math.Max(0, CFEncounterRules.Budget(threat, partySize) - alreadyThere);
        var (keep, weak, _) = CFEncounterRules.TrimToFit(QuestLevels(mobs, partyLevel), partyLevel, budget);

        var fitted = new List<(EntProtoId, bool)>();
        for (var i = 0; i < mobs.Count; i++)
        {
            if (keep[i])
                fitted.Add((mobs[i], weak[i]));
        }

        if (fitted.Count < mobs.Count)
            Log.Info($"Quest {quest?.ID}: {mobs.Count - fitted.Count} of {mobs.Count} creatures left out, over the {budget} XP a party of {partySize} at level {partyLevel} has left.");

        return fitted;
    }

    /// <summary>What a creature already in the world costs <paramref name="user"/>'s party, weak or not as it stands.</summary>
    private int CostNow(EntityUid mob, EntityUid user)
    {
        if (!TryComp(mob, out CFCombatantComponent? combat))
            return 0;

        // A weak creature's level is already one lower on its stats.
        return CFEncounterRules.Cost(combat.Level, _experience.Party(user).Level, false);
    }

    private void Stow(EntityUid crate, EntityUid item)
    {
        if (TryComp(crate, out StorageComponent? storage) &&
            _storage.Insert(crate, item, out _, storageComp: storage, playSound: false))
        {
            return;
        }

        if (TryComp(crate, out EntityStorageComponent? box))
            _entityStorage.Insert(item, crate, box);
    }

    /// <summary>
    /// <paramref name="count"/> places round <paramref name="centre"/> a creature could walk to from it: floor with
    /// nothing solid on it, through doors, up to <see cref="MaxSpotSteps"/> steps away, spread
    /// <see cref="SpotSpacing"/> apart where there is room and never on one in <paramref name="taken"/>, which it adds to.
    /// With nowhere at all, the centre itself.
    /// </summary>
    public List<EntityCoordinates> Spots(EntityCoordinates centre, int count, HashSet<Vector2i> taken)
    {
        return Spots(centre, count, taken, 1, MaxSpotSteps);
    }

    /// <summary>
    /// As the plain overload, and both a place and the way to it keep to tiles where <paramref name="allowed"/> says so
    /// (the grid and tile).
    /// </summary>
    public List<EntityCoordinates> Spots(EntityCoordinates centre, int count, HashSet<Vector2i> taken,
        Func<EntityUid, Vector2i, bool>? allowed)
    {
        return Spots(centre, count, taken, 1, MaxSpotSteps, allowed);
    }

    /// <summary>
    /// As <see cref="Spots(EntityCoordinates, int, HashSet{Vector2i})"/>, only between <paramref name="minSteps"/> and
    /// <paramref name="maxSteps"/> steps from the centre where there is such a place, and nearer where there is not.
    /// </summary>
    public List<EntityCoordinates> Spots(EntityCoordinates centre, int count, HashSet<Vector2i> taken, int minSteps,
        int maxSteps, Func<EntityUid, Vector2i, bool>? allowed = null, int spacing = SpotSpacing)
    {
        var spots = new List<EntityCoordinates>();
        if (count <= 0)
            return spots;

        if (_transform.GetGrid(centre) is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
        {
            for (var i = 0; i < count; i++)
            {
                spots.Add(centre);
            }

            return spots;
        }

        var start = _maps.CoordinatesToTile(gridUid, grid, centre);
        var distance = new Dictionary<Vector2i, int>();
        var free = new List<Vector2i>();
        var near = new List<Vector2i>();

        // With a filter, too few places within reach are looked for further out before any is stacked on the centre.
        var limits = allowed != null && maxSteps < MaxFilteredSteps ? new[] { maxSteps, MaxFilteredSteps } : new[] { maxSteps };
        foreach (var limit in limits)
        {
            distance.Clear();
            free.Clear();
            near.Clear();
            distance[start] = 0;
            var open = new Queue<Vector2i>();
            open.Enqueue(start);
            while (open.TryDequeue(out var tile))
            {
                var steps = distance[tile];
                if (tile != start && !taken.Contains(tile) && Free(gridUid, grid, tile) &&
                    (allowed == null || allowed(gridUid, tile)))
                {
                    (steps >= minSteps ? free : near).Add(tile);
                }

                if (steps >= limit)
                    continue;

                foreach (var step in Steps)
                {
                    var next = tile + step;
                    if (distance.ContainsKey(next) || !_route.Walkable(gridUid, grid, next))
                        continue;

                    // The way there stays on ground that is allowed too: a tile the terrain will raise a hill or a tree
                    // on is no way through, and a spot behind it could not be reached.
                    if (allowed != null && !allowed(gridUid, next))
                        continue;

                    distance[next] = steps + 1;
                    open.Enqueue(next);
                }
            }

            if (free.Count + near.Count >= count)
                break;
        }

        _random.Shuffle(free);
        if (free.Count < count)
        {
            // Too little room that far out: the furthest of the nearer places.
            near.Sort((a, b) => distance[b].CompareTo(distance[a]));
            free.AddRange(near);
        }

        var chosen = new List<Vector2i>();
        // As far apart as asked where there is room, then the usual spacing, then side by side.
        foreach (var apartBy in new[] { Math.Max(spacing, 1), SpotSpacing, 1 })
        {
            foreach (var tile in free)
            {
                if (chosen.Count >= count)
                    break;

                if (chosen.Contains(tile))
                    continue;

                var apart = true;
                foreach (var other in chosen)
                {
                    if (Math.Abs(other.X - tile.X) + Math.Abs(other.Y - tile.Y) < apartBy)
                    {
                        apart = false;
                        break;
                    }
                }

                if (apart)
                    chosen.Add(tile);
            }
        }

        foreach (var tile in chosen)
        {
            taken.Add(tile);
            spots.Add(_maps.GridTileToLocal(gridUid, grid, tile));
        }

        if (spots.Count < count && allowed != null)
            Log.Warning($"Quest spots: only {spots.Count} of {count} places found on allowed ground, the rest stand on {centre}.");

        while (spots.Count < count)
        {
            spots.Add(centre);
        }

        return spots;
    }

    /// <summary>Floor with nothing solid and no door on it, where a quest's thing can stand.</summary>
    private bool Free(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid) || HasComp<CFQuestTargetComponent>(uid) ||
                TryComp(uid, out CFDangerousTileComponent? danger) && !danger.Temporary)
            {
                return false;
            }

            if (TryComp(uid, out PhysicsComponent? body) && body.CanCollide && body.Hard)
                return false;
        }

        return true;
    }

    [SubscribeLocalEvent]
    private void OnTargetActivate(Entity<CFQuestTargetComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        TryBeginObjective(ent, args.User, null);
    }

    private void Write(Entity<CFQuestPaperClueComponent> clue, string story)
    {
        clue.Comp.Story = story;
        _paper.SetContent(clue.Owner, story);
    }

    /// <summary>Before stock paper, so a pen or a stamp on a clue writes nothing.</summary>
    [SubscribeLocalEvent(before: [typeof(PaperSystem)])]
    private void OnTargetInteractUsing(Entity<CFQuestTargetComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // A person or a ward is used with an empty hand, so a healer's toolkit still treats them.
        if (HasComp<MobStateComponent>(ent) && !Wants(ent))
            return;

        args.Handled = true;
        TryBeginObjective(ent, args.User, args.Used);
    }

    [SubscribeLocalEvent]
    private void OnTargetExamined(Entity<CFQuestTargetComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (HasComp<CFQuestEscortComponent>(ent))
        {
            args.PushMarkup(Loc.GetString("cf-quest-escort-examine"));
            return;
        }

        if (TryComp(ent, out CFQuestDefenseComponent? defense) && Objective(ent) is { Defense: { } hold })
        {
            var left = Math.Max(0, (int) Math.Ceiling(hold.Seconds - (_timing.CurTime - defense.StartedAt).TotalSeconds));
            args.PushMarkup(Loc.GetString("cf-quest-ward-examine", ("seconds", left)));
            return;
        }

        if (ent.Comp.Used)
        {
            args.PushMarkup(Loc.GetString("cf-quest-target-examine-done"));
            if (ent.Comp.Text is { } text && !HasComp<CFQuestPaperClueComponent>(ent))
                args.PushText(Loc.GetString(text));
        }
        else
        {
            args.PushMarkup(Loc.GetString("cf-quest-target-examine-todo"));
        }
    }

    /// <summary>
    /// Starts using a quest's objective: whatever it waits on, it is refused with a popup saying why, and otherwise
    /// takes the objective's time.
    /// </summary>
    public bool TryBeginObjective(Entity<CFQuestTargetComponent> ent, EntityUid user, EntityUid? used)
    {
        if (OpenIfRead(ent, user))
            return true;

        if (ObjectiveRefusal(ent, user, used, out _, out var objective) is { } refusal)
        {
            _popup.PopupEntity(refusal, ent, user);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, user, objective!.Seconds, new CFQuestObjectiveDoAfterEvent(), ent,
            target: ent, used: objective.Wants != null ? used : null)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        return _doAfter.TryStartDoAfter(args);
    }

    [SubscribeLocalEvent]
    private void OnObjectiveDoAfter(Entity<CFQuestTargetComponent> ent, ref CFQuestObjectiveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        FinishObjective(ent, args.User, args.Used);
    }

    /// <summary>
    /// Counts the objective done, with no wait: what the do-after ends in, and what tests call. Refused for the same
    /// reasons as <see cref="TryBeginObjective"/>.
    /// </summary>
    public bool FinishObjective(Entity<CFQuestTargetComponent> ent, EntityUid user, EntityUid? used)
    {
        if (OpenIfRead(ent, user))
            return true;

        if (ObjectiveRefusal(ent, user, used, out var found, out var objective) is { } refusal)
        {
            _popup.PopupEntity(refusal, ent, user);
            return false;
        }

        var (board, entry, quest) = found!.Value;
        if (objective!.Escort)
        {
            StartEscort(ent, user);
            return true;
        }

        if (objective.Defense != null)
        {
            StartDefense(ent, user, objective.Defense);
            return true;
        }

        Count(ent, board, entry, quest, objective, user, used);
        return true;
    }

    /// <summary>A paper already read opens for anyone, with no wait, even once its quest is paid.</summary>
    private bool OpenIfRead(EntityUid uid, EntityUid user)
    {
        if (!TryComp(uid, out CFQuestPaperClueComponent? clue) || !clue.WasRead)
            return false;

        _ui.TryOpenUi(uid, PaperUiKey.Key, user);
        return true;
    }

    /// <summary>Counts one of an objective done, says so, wakes its ambush, and finishes the quest with the last.</summary>
    private void Count(
        Entity<CFQuestTargetComponent> ent,
        Entity<CFQuestBoardComponent> board,
        CFQuestEntry entry,
        CFQuestPrototype quest,
        CFQuestObjective objective,
        EntityUid user,
        EntityUid? used)
    {
        ent.Comp.Used = true;
        entry.Done[ent.Comp.Objective]++;

        if (objective.Wants != null && used is { } item)
            Del(item);

        // A paper is opened to be read; its story is not shouted over it.
        var isPaper = TryComp(ent, out CFQuestPaperClueComponent? paper);
        if (isPaper)
        {
            paper!.WasRead = true;
            entry.ReadClues.Add(new Vector2i(ent.Comp.Objective, ent.Comp.Index));
            _ui.TryOpenUi(ent.Owner, PaperUiKey.Key, user);
        }

        var said = !isPaper && ent.Comp.Text is { } text
            ? Loc.GetString(text)
            : Loc.GetString("cf-quest-target-done",
                ("done", entry.Done[ent.Comp.Objective]),
                ("amount", objective.Amount),
                ("what", Loc.GetString(objective.Name)));
        _popup.PopupEntity(said, ent, user, PopupType.Large);

        // What lay in wait wakes round it, as much of it as the quest's threat allows for the party.
        var lying = FitQuestGroup(quest, objective.Ambush, user);
        var ambush = Spots(Transform(ent).Coordinates, lying.Count, new HashSet<Vector2i>());
        for (var i = 0; i < lying.Count; i++)
        {
            SpawnQuestMob(lying[i].Id, ambush[i], lying[i].Weak);
        }

        UpdateUi(board);
        if (IsDone(quest, entry))
            MarkReady(board, user, entry, quest);
    }

    /// <summary>
    /// Why <paramref name="user"/> cannot use the objective now, as text to show them, or null when they can. Finds
    /// the board, the entry and the objective on the way.
    /// </summary>
    private string? ObjectiveRefusal(
        Entity<CFQuestTargetComponent> ent,
        EntityUid user,
        EntityUid? used,
        out (Entity<CFQuestBoardComponent> Board, CFQuestEntry Entry, CFQuestPrototype Quest)? found,
        out CFQuestObjective? objective)
    {
        found = null;
        objective = null;

        if (!TryComp(ent.Comp.Board, out CFQuestBoardComponent? board) ||
            Find((ent.Comp.Board!.Value, board), ent.Comp.EntryId) is not { Taker: not null } entry ||
            !MayWorkOn(user, entry) ||
            !_prototypes.TryIndex(entry.Quest, out var quest) ||
            ent.Comp.Objective >= quest.Objectives.Count)
        {
            return Loc.GetString("cf-quest-target-not-yours");
        }

        Pad(entry, quest);
        objective = quest.Objectives[ent.Comp.Objective];

        if (ent.Comp.Used || entry.Done[ent.Comp.Objective] >= objective.Amount)
            return Loc.GetString("cf-quest-target-already");

        if (HasComp<CFQuestEscortComponent>(ent))
            return Loc.GetString("cf-quest-escort-already");

        if (HasComp<CFQuestDefenseComponent>(ent))
            return Loc.GetString("cf-quest-ward-already");

        if (HasComp<MobStateComponent>(ent) && !_mobState.IsAlive(ent))
            return Loc.GetString("cf-quest-target-fallen");

        if (objective.AfterPrevious && ent.Comp.Objective > 0)
        {
            var before = quest.Objectives[ent.Comp.Objective - 1];
            if (entry.Done[ent.Comp.Objective - 1] < before.Amount)
                return Loc.GetString("cf-quest-target-not-yet", ("what", Loc.GetString(before.Name)));
        }

        if (objective.Wants is { } wants && (used is not { } item || !IsOneOf(item, new List<EntProtoId> { wants })))
        {
            var name = _prototypes.TryIndex(wants, out var wanted) ? wanted.Name : wants.Id;
            return Loc.GetString("cf-quest-target-wants", ("item", name));
        }

        found = ((ent.Comp.Board.Value, board), entry, quest);
        return null;
    }
}

/// <summary>
/// One of a quest's objectives, put in its adventure: which board and quest it belongs to, and whether it is done.
/// </summary>
[RegisterComponent]
public sealed partial class CFQuestTargetComponent : Component
{
    [ViewVariables]
    public EntityUid? Board;

    /// <summary>The quest's number on its board.</summary>
    [ViewVariables]
    public int EntryId;

    /// <summary>Which of the quest's objectives this is.</summary>
    [ViewVariables]
    public int Objective;

    /// <summary>Which copy of that objective.</summary>
    [ViewVariables]
    public int Index;

    /// <summary>What it says when used, and on examine after.</summary>
    [ViewVariables]
    public LocId? Text;

    [ViewVariables]
    public bool Used;
}
