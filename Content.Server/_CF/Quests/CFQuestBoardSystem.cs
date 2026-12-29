using Content.Server.CF.Paper;
using Content.Shared.CF.Paper;
using System.Text;
using System.Linq;
using Content.Server.CF.Character;
using Content.Server.CF.Shop;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Content.Shared.CF.Quests;
using Content.Shared.CF.Shop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.CF.Quests;

/// <summary>
/// Runs quest boards: posts quests, writes the paper for one a player takes, takes in what is handed over, counts the
/// kills of the taker's company, puts a taken quest's items in the next generated site's crate, and pays coins and XP
/// when a quest is done. Built after stock's cargo bounty console.
/// </summary>
public sealed partial class CFQuestBoardSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private CFPaperCheckSystem _paperTags = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFCoinSystem _coins = default!;
    [Dependency] private CFPartySystem _party = default!;
    [Dependency] private CFShopSystem _shop = default!;

    /// <summary>The board sprite has paper for 0 to 4 open quests.</summary>
    private const int MaxPaperLevel = 4;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFQuestBoardComponent> ent, ref MapInitEvent args)
    {
        Fill(ent);
    }

    [SubscribeLocalEvent]
    private void OnUiOpened(Entity<CFQuestBoardComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    [SubscribeLocalEvent]
    private void OnTake(Entity<CFQuestBoardComponent> ent, ref CFQuestTakeMessage args)
    {
        TryTake(ent, args.Actor, args.Id);
    }

    [SubscribeLocalEvent]
    private void OnReprint(Entity<CFQuestBoardComponent> ent, ref CFQuestReprintMessage args)
    {
        if (Find(ent, args.Id) is not { Taker: not null } entry || !MayWorkOn(args.Actor, entry))
            return;

        Print(ent, args.Actor, entry);
    }

    [SubscribeLocalEvent]
    private void OnAbandon(Entity<CFQuestBoardComponent> ent, ref CFQuestAbandonMessage args)
    {
        if (Find(ent, args.Id) is not { Taker: not null } entry || !MayWorkOn(args.Actor, entry))
            return;

        Release(ent, entry);
        entry.Taker = null;
        entry.TakerName = null;
        entry.Seeded = false;
        _popup.PopupEntity(Loc.GetString("cf-quest-abandoned", ("quest", QuestName(entry))), ent, args.Actor);
        UpdateUi(ent);
        Changed();
    }

    // Both InteractUsing handlers of this system are ordered alike, or the engine refuses to start.
    [SubscribeLocalEvent(before: [typeof(PaperSystem)])]
    private void OnInteractUsing(Entity<CFQuestBoardComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryHandIn(ent, args.User, args.Used);
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFQuestBoardComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using is not { } used || !Wanted(ent, args.User, used))
            return;

        var user = args.User;
        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("cf-quest-verb-hand-in"),
            Act = () => TryHandIn(ent, user, used),
        });
    }

    /// <summary>Takes an open quest for <paramref name="user"/> and gives them its paper.</summary>
    public bool TryTake(Entity<CFQuestBoardComponent> ent, EntityUid user, int id)
    {
        // The id comes from a player's client: it may name nothing.
        if (Find(ent, id) is not { } entry)
            return false;

        if (entry.Taker != null && !Deleted(entry.Taker))
        {
            _popup.PopupEntity(Loc.GetString("cf-quest-already-taken", ("name", entry.TakerName ?? string.Empty)),
                ent, user);
            return false;
        }

        entry.Taker = user;
        entry.TakerName = Identity.Name(user, EntityManager);
        _popup.PopupEntity(Loc.GetString("cf-quest-taken", ("quest", QuestName(entry))), ent, user);
        Print(ent, user, entry, force: true);

        // What the quest hands over to be carried, such as a parcel to deliver.
        if (_prototypes.TryIndex(entry.Quest, out var quest))
        {
            foreach (var carried in quest.Carry)
            {
                // A free hand, else the backpack, else the ground at their feet.
                _shop.Give(user, SpawnAttachedTo(carried, Transform(user).Coordinates));
            }
        }

        UpdateUi(ent);
        Changed();
        return true;
    }

    /// <summary>
    /// Hands in <paramref name="item"/>, or what it holds if it is a bag or a sack, toward the quests the user's
    /// company has taken here. What a quest still needs is used up; the rest stays. Finishing a quest pays for it.
    /// </summary>
    public bool TryHandIn(Entity<CFQuestBoardComponent> ent, EntityUid user, EntityUid item)
    {
        if (TryComp(item, out CFQuestPaperComponent? contract) && contract.Board == ent.Owner)
            return TrySubmit(ent, user, (item, contract));

        var anyTaken = false;
        var handedIn = 0;
        foreach (var entry in new List<CFQuestEntry>(ent.Comp.Quests))
        {
            if (entry.Taker == null || !MayWorkOn(user, entry)
                || !_prototypes.TryIndex(entry.Quest, out var quest))
            {
                continue;
            }

            anyTaken = true;
            Pad(entry, quest);
            var given = 0;
            for (var i = 0; i < quest.Items.Count; i++)
            {
                var need = quest.Items[i].Amount - entry.Delivered[i];
                foreach (var candidate in Candidates(item))
                {
                    if (need <= 0)
                        break;

                    if (Deleted(candidate) || !Matches(quest.Items[i], candidate))
                        continue;

                    var taken = Consume(candidate, need);
                    entry.Delivered[i] += taken;
                    need -= taken;
                    given += taken;
                }
            }

            if (given == 0)
                continue;

            handedIn += given;
            if (IsDone(quest, entry))
                MarkReady(ent, user, entry, quest);
            else
                _popup.PopupEntity(Loc.GetString("cf-quest-handed-in", ("quest", Loc.GetString(quest.Name))), ent, user);
        }

        if (handedIn > 0)
        {
            UpdateUi(ent);
            return true;
        }

        _popup.PopupEntity(Loc.GetString(anyTaken ? "cf-quest-not-wanted" : "cf-quest-none-taken"), ent, user);
        return false;
    }

    /// <summary>Whether a taken quest here wants <paramref name="item"/> or something in it, from this user.</summary>
    public bool Wanted(Entity<CFQuestBoardComponent> ent, EntityUid user, EntityUid item)
    {
        foreach (var entry in ent.Comp.Quests)
        {
            if (entry.Taker == null || !MayWorkOn(user, entry) || !_prototypes.TryIndex(entry.Quest, out var quest))
                continue;

            Pad(entry, quest);
            for (var i = 0; i < quest.Items.Count; i++)
            {
                if (entry.Delivered[i] >= quest.Items[i].Amount)
                    continue;

                foreach (var candidate in Candidates(item))
                {
                    if (Matches(quest.Items[i], candidate))
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="item"/> is one of the things <paramref name="wanted"/> asks for.</summary>
    public bool Matches(CFQuestItem wanted, EntityUid item)
    {
        if (wanted.Whitelist != null && _whitelist.IsValid(wanted.Whitelist, item))
            return true;

        return IsOneOf(item, wanted.Entities);
    }

    /// <summary>Whether <paramref name="creature"/> is one of those <paramref name="wanted"/> asks to be slain.</summary>
    public bool Matches(CFQuestKill wanted, EntityUid creature)
    {
        return IsOneOf(creature, wanted.Entities);
    }

    /// <summary>Whether the entity's prototype is one of <paramref name="ids"/> or a child of one.</summary>
    private bool IsOneOf(EntityUid uid, List<EntProtoId> ids)
    {
        if (ids.Count == 0 || MetaData(uid).EntityPrototype is not { } prototype)
            return false;

        foreach (var parent in _prototypes.EnumerateParents<EntityPrototype>(prototype, includeSelf: true))
        {
            foreach (var id in ids)
            {
                if (parent.ID == id.Id)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Counts a kill toward every taken quest the killer's company holds that wants it, once each. Finishing the last
    /// of a quest pays it at once, to the killer's owner when that is a character, else to the taker.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnCreatureSlain(ref CFCreatureSlainEvent args)
    {
        var killer = _party.OwnerOf(args.Killer);
        var query = EntityQueryEnumerator<CFQuestBoardComponent>();
        var done = new List<(Entity<CFQuestBoardComponent> Board, CFQuestEntry Entry, CFQuestPrototype Quest)>();
        while (query.MoveNext(out var uid, out var board))
        {
            var changed = false;
            foreach (var entry in board.Quests)
            {
                if (entry.Taker == null || !MayWorkOn(killer, entry)
                    || !_prototypes.TryIndex(entry.Quest, out var quest) || quest.Kills.Count == 0)
                {
                    continue;
                }

                Pad(entry, quest);
                for (var i = 0; i < quest.Kills.Count; i++)
                {
                    var kill = quest.Kills[i];
                    if (entry.Slain[i] >= kill.Amount || !Matches(kill, args.Target))
                        continue;

                    entry.Slain[i]++;
                    changed = true;
                    _popup.PopupEntity(Loc.GetString("cf-quest-slain",
                            ("quest", Loc.GetString(quest.Name)),
                            ("slain", entry.Slain[i]),
                            ("amount", kill.Amount),
                            ("what", Loc.GetString(kill.Name))),
                        killer, killer);

                    if (IsDone(quest, entry))
                        done.Add(((uid, board), entry, quest));

                    // One kill fills one line of a quest.
                    break;
                }
            }

            if (changed)
                UpdateUi((uid, board));
        }

        foreach (var (board, entry, quest) in done)
        {
            var told = HasComp<CFExperienceComponent>(killer) || entry.Taker is not { } taker || Deleted(taker)
                ? killer
                : taker;
            MarkReady(board, told, entry, quest);
        }
    }

    /// <summary>
    /// The items of every quest taken since it was last seeded, marking each seeded. A generated site's treasure
    /// crate calls this and holds what it returns, so a fetch quest's plushie can be found.
    /// </summary>
    public List<EntProtoId> TakeSeeds()
    {
        var seeds = new List<EntProtoId>();
        var query = EntityQueryEnumerator<CFQuestBoardComponent>();
        while (query.MoveNext(out _, out var board))
        {
            foreach (var entry in board.Quests)
            {
                // A quest in an adventure puts its things there instead (PlaceQuests).
                if (entry.Taker == null || entry.Seeded || !_prototypes.TryIndex(entry.Quest, out var quest)
                    || quest.Adventure != null)
                {
                    continue;
                }

                entry.Seeded = true;
                Pad(entry, quest);
                for (var i = 0; i < quest.Items.Count; i++)
                {
                    var item = quest.Items[i];
                    if (!item.Seed || item.Entities.Count == 0)
                        continue;

                    for (var n = entry.Delivered[i]; n < item.Amount; n++)
                    {
                        seeds.Add(item.Entities[0]);
                    }
                }
            }
        }

        return seeds;
    }

    /// <summary>The item itself, then whatever is in it.</summary>
    private List<EntityUid> Candidates(EntityUid item)
    {
        var list = new List<EntityUid> { item };
        if (TryComp(item, out StorageComponent? storage))
            list.AddRange(storage.Container.ContainedEntities);

        return list;
    }

    /// <summary>Uses up to <paramref name="need"/> of the item: part of a stack, or the whole thing. Returns how many.</summary>
    private int Consume(EntityUid item, int need)
    {
        if (TryComp(item, out StackComponent? stack) && stack.Count > need)
        {
            _stacks.SetCount((item, stack), stack.Count - need);
            return need;
        }

        var count = stack?.Count ?? 1;
        Del(item);
        return count;
    }

    /// <summary>One count per item and kill, in case the quest's lists grew after it was posted.</summary>
    private static void Pad(CFQuestEntry entry, CFQuestPrototype quest)
    {
        while (entry.Delivered.Count < quest.Items.Count)
        {
            entry.Delivered.Add(0);
        }

        while (entry.Slain.Count < quest.Kills.Count)
        {
            entry.Slain.Add(0);
        }

        while (entry.Done.Count < quest.Objectives.Count)
        {
            entry.Done.Add(0);
        }
    }

    private static bool IsDone(CFQuestPrototype quest, CFQuestEntry entry)
    {
        for (var i = 0; i < quest.Items.Count; i++)
        {
            if (entry.Delivered[i] < quest.Items[i].Amount)
                return false;
        }

        for (var i = 0; i < quest.Kills.Count; i++)
        {
            if (entry.Slain[i] < quest.Kills[i].Amount)
                return false;
        }

        for (var i = 0; i < quest.Objectives.Count; i++)
        {
            if (entry.Done[i] < quest.Objectives[i].Amount)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Takes a finished quest off the board, posts another in its place, and pays for it. The board comes first:
    /// should paying fail, the window still shows the quest gone and the new one posted, rather than the finished quest
    /// left on the board with every line done.
    /// </summary>
    private void Complete(Entity<CFQuestBoardComponent> ent, EntityUid user, CFQuestEntry entry, CFQuestPrototype quest)
    {
        if (!ent.Comp.Quests.Remove(entry))
            return;

        UpdatePapers(ent, entry, completed: true);

        Release(ent, entry);
        Fill(ent);
        Changed();

        try
        {
            _coins.Pay(user, quest.Reward);
            _experience.AwardQuest(user, quest.Level, quest.Tier);
        }
        catch (Exception e)
        {
            Log.Error($"Paying {ToPrettyString(user)} for quest {quest.ID} failed: {e}");
        }

        _audio.PlayPvs(ent.Comp.CompleteSound, ent);
        _popup.PopupEntity(Loc.GetString("cf-quest-complete",
                ("quest", Loc.GetString(quest.Name)),
                ("reward", CFCoins.FormatPrice(quest.Reward))),
            ent, user, PopupType.Medium);

        // Done far from the board, as a kill or an objective is: the one who did it hears too.
        _popup.PopupEntity(Loc.GetString("cf-quest-complete",
                ("quest", Loc.GetString(quest.Name)),
                ("reward", CFCoins.FormatPrice(quest.Reward))),
            user, user, PopupType.Medium);
    }

    /// <summary>Tells the airship navigators the taken quests changed.</summary>
    private void Changed()
    {
        var ev = new CFQuestsChangedEvent();
        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    /// The taker, or anyone in the taker's company, may hand in, print or give up a quest. A taker who is gone
    /// leaves it to whoever comes along.
    /// </summary>
    /// <summary>
    /// The quest of that number on <paramref name="board"/>, if it is taken, not yet done and
    /// <paramref name="user"/>'s company's to work on.
    /// </summary>
    public (CFQuestEntry Entry, CFQuestPrototype Quest)? OpenEntry(EntityUid user, EntityUid board, int id)
    {
        if (!TryComp(board, out CFQuestBoardComponent? comp) ||
            Find((board, comp), id) is not { Taker: not null, Ready: false } entry ||
            !MayWorkOn(user, entry) || !_prototypes.TryIndex(entry.Quest, out var quest))
        {
            return null;
        }

        return (entry, quest);
    }

    public bool MayWorkOn(EntityUid user, CFQuestEntry entry)
    {
        if (entry.Taker is not { } taker || taker == user || Deleted(taker))
            return true;

        return _factions.GetAlliance(user, taker) == CFAlliance.Party;
    }

    private void Print(Entity<CFQuestBoardComponent> ent, EntityUid user, CFQuestEntry entry, bool force = false)
    {
        if (!_prototypes.TryIndex(entry.Quest, out var quest))
            return;

        if (!force && _timing.CurTime < ent.Comp.NextPrint)
            return;

        ent.Comp.NextPrint = _timing.CurTime + ent.Comp.PrintDelay;

        var paper = SpawnAttachedTo(ent.Comp.Paper, Transform(ent).Coordinates);
        _metaData.SetEntityName(paper, Loc.GetString("cf-quest-paper-name", ("quest", Loc.GetString(quest.Name))));
        if (TryComp(paper, out PaperComponent? paperComp))
            _paper.SetContent((paper, paperComp), PaperText(quest, entry, completed: false));

        var link = EnsureComp<CFQuestPaperComponent>(paper);
        link.Board = ent.Owner;
        link.Entry = entry.Id;

        _hands.TryPickupAnyHand(user, paper);
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
    }

    private const string Gold = "#d4af37";
    // Em dashes: the paper font has them, where box-drawing lines come out as missing glyphs. Short enough not to wrap.
    private const string Rule = "——————————————————————";

    private static string Esc(string text) => FormattedMessage.EscapeText(text);

    /// <summary>
    /// A quest's contract, after a layout the user drew: a gold title, when it was issued and a blank for the
    /// adventurer, the briefing, the objectives with a box each, field notes to fill in, the reward, a signature line
    /// and the board's seal. Only the objectives (<see cref="ObjectivesBlock"/>) and the seal are ever written again.
    /// </summary>
    private string PaperText(CFQuestPrototype quest, CFQuestEntry entry, bool completed)
    {
        var text = new StringBuilder();
        text.Append($"[color={Gold}][head=2]").Append(Esc(Loc.GetString(quest.Name).ToUpperInvariant())).Append("[/head][/color]\n");
        text.Append("[italic]").Append(Esc(Loc.GetString("cf-quest-paper-issued"))).Append("[/italic] ")
            .Append(_paperTags.Today()).Append('\n');
        text.Append("[italic]").Append(Esc(Loc.GetString("cf-quest-paper-adventurer"))).Append("[/italic] ")
            .Append(CFPaperChecks.FormTag).Append('\n');
        text.Append($"[color={Gold}]{Rule}[/color]\n");
        text.Append("[head=3]").Append(Esc(Loc.GetString("cf-quest-paper-briefing"))).Append("[/head]\n");
        text.Append("[mono]").Append(Esc(Loc.GetString(quest.Description))).Append("[/mono]\n");

        text.Append(ObjectivesBlock(quest, entry, completed));

        text.Append(NotesHeading()).Append('\n');
        text.Append("[bullet/] [italic]").Append(Esc(Loc.GetString("cf-quest-paper-hazards"))).Append("[/italic] ")
            .Append(CFPaperChecks.FormTag).Append('\n');
        text.Append("[bullet/] [italic]").Append(Esc(Loc.GetString("cf-quest-paper-loot"))).Append("[/italic] ")
            .Append(CFPaperChecks.FormTag).Append('\n');
        text.Append($"[color={Gold}]{Rule}[/color]\n");

        // The XP for the taker's level as the paper is printed; a party of more than four nearby shares less.
        var mine = entry.Taker is { } taker ? CompOrNull<CFCombatantComponent>(taker)?.Level ?? 1 : 1;
        text.Append("[bolditalic]").Append(Esc(Loc.GetString("cf-quest-paper-reward-label"))).Append("[/bolditalic] ")
            .Append(Esc(Loc.GetString("cf-quest-paper-reward",
                ("reward", CFCoins.FormatPrice(quest.Reward)),
                ("xp", CFExperienceAwards.QuestXp(quest.Tier, quest.Level - mine)),
                ("mine", mine),
                ("tier", Loc.GetString(CFQuestText.TierKey(quest.Tier))),
                ("level", quest.Level))))
            .Append('\n');

        if (quest.Adventure is { } where && _prototypes.TryIndex(where, out var adventure))
        {
            text.Append("[italic]").Append(Esc(Loc.GetString("cf-quest-paper-where-label"))).Append("[/italic] ")
                .Append(Esc(Loc.GetString("cf-quest-paper-where", ("adventure", Loc.GetString(adventure.Name))))).Append('\n');
        }

        text.Append("[italic]").Append(Esc(Loc.GetString("cf-quest-paper-signature"))).Append("[/italic] ")
            .Append(CFPaperChecks.SignatureTag).Append('\n');
        text.Append(SealLine(sealedOn: null)).Append('\n');
        return text.ToString();
    }

    /// <summary>
    /// The objectives, from their heading to the field notes: a box per thing to bring, slay or see to, ticked as it
    /// is done, with how far along it is, and a last line once every one is.
    /// </summary>
    private string ObjectivesBlock(CFQuestPrototype quest, CFQuestEntry entry, bool completed)
    {
        var text = new StringBuilder();
        text.Append(ObjectivesHeading(quest)).Append('\n');

        var n = 0;
        void Task(string name, int have, int amount, string line, string color)
        {
            n++;
            have = completed ? amount : Math.Min(have, amount);
            text.Append(CFPaperChecks.Tick(have >= amount))
                .Append(" [bold]").Append(Esc(Loc.GetString("cf-quest-paper-task", ("n", n)))).Append("[/bold] ")
                .Append(Esc(Loc.GetString(name)))
                .Append($" [color={color}](")
                .Append(Esc(Loc.GetString(line, ("amount", amount), ("have", have))))
                .Append(")[/color]\n");
        }

        for (var i = 0; i < quest.Items.Count; i++)
        {
            Task(quest.Items[i].Name, At(entry.Delivered, i), quest.Items[i].Amount, "cf-quest-paper-task-bring", "#d4af37");
        }

        for (var i = 0; i < quest.Kills.Count; i++)
        {
            Task(quest.Kills[i].Name, At(entry.Slain, i), quest.Kills[i].Amount, "cf-quest-paper-task-slay", "#d9534f");
        }

        for (var i = 0; i < quest.Objectives.Count; i++)
        {
            Task(quest.Objectives[i].Name, At(entry.Done, i), quest.Objectives[i].Amount, "cf-quest-paper-task-do", "#1f75bb");
        }

        if (completed)
        {
            text.Append(CFPaperChecks.Tick(true)).Append(" [bold]")
                .Append(Esc(Loc.GetString("cf-quest-paper-completed"))).Append("[/bold]\n");
        }
        else if (entry.Ready)
        {
            text.Append(CFPaperChecks.Tick(true)).Append(" [bold]")
                .Append(Esc(Loc.GetString("cf-quest-paper-ready"))).Append("[/bold]\n");
        }

        return text.ToString();
    }

    private static int At(List<int> counts, int index)
    {
        return index < counts.Count ? counts[index] : 0;
    }

    private string ObjectivesHeading(CFQuestPrototype quest)
    {
        var count = quest.Items.Count + quest.Kills.Count + quest.Objectives.Count;
        return $"[head=3]{Esc(Loc.GetString("cf-quest-paper-objectives", ("count", count)))}[/head]";
    }

    /// <summary>Where the reader's part of a contract begins: the board never writes over it.</summary>
    private string NotesHeading()
    {
        return $"[head=3]{Esc(Loc.GetString("cf-quest-paper-notes"))}[/head]";
    }

    private string SealLine(string? sealedOn)
    {
        var label = $"[italic]{Esc(Loc.GetString("cf-quest-paper-seal"))}[/italic] ";
        return sealedOn == null
            ? label + Esc(Loc.GetString("cf-quest-paper-unsealed"))
            : label + "[bold]" + Esc(Loc.GetString("cf-quest-paper-sealed", ("date", sealedOn))) + "[/bold]";
    }

    /// <summary>
    /// Writes the objectives of each contract printed for this quest again, as far along as it now is. Everything else
    /// on the paper, the reader's notes, blanks and signature included, stays. A completed quest's contracts are
    /// sealed and stop following the board.
    /// </summary>
    private void UpdatePapers(EntityUid board, CFQuestEntry entry, bool completed)
    {
        if (!_prototypes.TryIndex(entry.Quest, out var quest))
            return;

        var start = ObjectivesHeading(quest);
        var end = NotesHeading();
        var block = ObjectivesBlock(quest, entry, completed);
        var finished = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFQuestPaperComponent, PaperComponent>();
        while (query.MoveNext(out var uid, out var link, out var paper))
        {
            if (link.Board != board || link.Entry != entry.Id)
                continue;

            var text = paper.Content;
            var from = text.IndexOf(start, StringComparison.Ordinal);
            var to = from < 0 ? -1 : text.IndexOf(end, from, StringComparison.Ordinal);
            if (from >= 0 && to > from)
                text = text[..from] + block + text[to..];

            if (completed)
            {
                text = text.Replace(SealLine(null), SealLine(_paperTags.Today()));
                finished.Add(uid);
            }

            if (text != paper.Content && text.Length <= paper.ContentSize)
                _paper.SetContent((uid, paper), text);
        }

        foreach (var uid in finished)
        {
            RemComp<CFQuestPaperComponent>(uid);
        }
    }

    /// <summary>Every line of the quest is done. It is not paid yet: the contract has to be signed and handed in.</summary>
    private void MarkReady(Entity<CFQuestBoardComponent> ent, EntityUid user, CFQuestEntry entry, CFQuestPrototype quest)
    {
        if (entry.Ready)
            return;

        entry.Ready = true;
        UpdateUi(ent);
        _popup.PopupEntity(Loc.GetString("cf-quest-ready", ("quest", Loc.GetString(quest.Name))), user, user, PopupType.Medium);
    }

    /// <summary>
    /// The user hands in a contract for a quest here. It is only taken when every line is done and someone of the
    /// taker's company has signed it; then the quest is sealed and paid to the one who handed it in.
    /// </summary>
    private bool TrySubmit(Entity<CFQuestBoardComponent> ent, EntityUid user, Entity<CFQuestPaperComponent> contract)
    {
        var entry = ent.Comp.Quests.Find(e => e.Id == contract.Comp.Entry);
        if (entry == null || !_prototypes.TryIndex(entry.Quest, out var quest))
        {
            _popup.PopupEntity(Loc.GetString("cf-quest-contract-stale"), ent, user);
            return false;
        }

        if (!MayWorkOn(user, entry))
        {
            _popup.PopupEntity(Loc.GetString("cf-quest-contract-not-yours"), ent, user);
            return false;
        }

        if (!entry.Ready)
        {
            _popup.PopupEntity(Loc.GetString("cf-quest-contract-not-done"), ent, user);
            return false;
        }

        if (!TryComp(contract, out PaperComponent? paper)
            || CFPaperChecks.HasUnsigned(paper.Content)
            || !TryComp(contract, out CFPaperSignaturesComponent? signed)
            || !signed.Signers.Any(signer => !Deleted(signer) && MayWorkOn(signer, entry)))
        {
            _popup.PopupEntity(Loc.GetString("cf-quest-contract-unsigned"), ent, user);
            return false;
        }

        Complete(ent, user, entry, quest);
        QueueDel(contract);
        UpdateUi(ent);
        return true;
    }

    /// <summary>Posts quests from the pool until the board is full, never the same one twice at once.</summary>
    public void Fill(Entity<CFQuestBoardComponent> ent)
    {
        var pool = ent.Comp.Pool.Count > 0
            ? ent.Comp.Pool.Where(id => _prototypes.HasIndex(id)).ToList()
            : _prototypes.EnumeratePrototypes<CFQuestPrototype>().Select(q => new ProtoId<CFQuestPrototype>(q.ID)).ToList();

        foreach (var entry in ent.Comp.Quests)
        {
            pool.Remove(entry.Quest);
        }

        while (ent.Comp.Quests.Count < ent.Comp.Posted && pool.Count > 0)
        {
            var pick = _random.PickAndTake(pool);
            var quest = _prototypes.Index(pick);
            var entry = new CFQuestEntry
            {
                Id = ent.Comp.NextId++,
                Quest = pick,
            };

            Pad(entry, quest);
            ent.Comp.Quests.Add(entry);
        }

        UpdateUi(ent);
    }

    private CFQuestEntry? Find(Entity<CFQuestBoardComponent> ent, int id)
    {
        foreach (var entry in ent.Comp.Quests)
        {
            if (entry.Id == id)
                return entry;
        }

        return null;
    }

    private string QuestName(CFQuestEntry entry)
    {
        return _prototypes.TryIndex(entry.Quest, out var quest) ? Loc.GetString(quest.Name) : entry.Quest.Id;
    }

    private void UpdateUi(Entity<CFQuestBoardComponent> ent)
    {
        var open = 0;
        var rows = new List<CFQuestRow>();
        foreach (var entry in ent.Comp.Quests)
        {
            if (entry.Taker != null && Deleted(entry.Taker))
            {
                entry.Taker = null;
                entry.TakerName = null;
            }

            if (entry.Taker == null)
                open++;

            UpdatePapers(ent, entry, completed: false);
            rows.Add(new CFQuestRow(entry.Id, entry.Quest, GetNetEntity(entry.Taker), entry.TakerName,
                entry.Delivered.ToArray(), entry.Slain.ToArray(), entry.Done.ToArray(), entry.Ready));
        }

        // One paper pinned on the board for each quest nobody has taken.
        _appearance.SetData(ent, StorageFillVisuals.FillLevel, Math.Min(open, MaxPaperLevel));
        _ui.SetUiState(ent.Owner, CFQuestBoardUiKey.Key, new CFQuestBoardState(rows));
    }
}
