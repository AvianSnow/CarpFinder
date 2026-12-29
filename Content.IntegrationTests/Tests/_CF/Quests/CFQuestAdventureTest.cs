using Content.Shared.Item;
using Content.Shared.CF.Adventure;
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Quests;
using Content.Server.CF.Shop;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Quests;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Storage.Components;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>
/// Quests that take place in an adventure: what each kind puts in the world, how its objectives are done, that a
/// finished quest leaves the board for a new one, and that the navigator shows taken quests and forgets them again.
/// </summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestAdventureTest : GameTest
{
    private static readonly Box2i Footprint = new(-3, -3, 3, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestAdvTestHuman
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience

- type: quest
  id: QuestAdvTestDelivery
  kind: Delivery
  name: cf-quest-hermit-letter
  description: cf-quest-hermit-letter-desc
  adventure: MeadowWarren
  reward: 100
  carry: [ CFQuestParcelLetter ]
  objectives:
  - name: cf-quest-obj-hermit-letter
    target: CFQuestWaystone
    wants: CFQuestParcelLetter

- type: quest
  id: QuestAdvTestButton
  kind: PushTheButton
  name: cf-quest-sluices
  description: cf-quest-sluices-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-sluice-levers
    target: CFQuestLever
    amount: 2
    texts: [ cf-quest-text-sluice-1, cf-quest-text-sluice-2 ]
    ambush: [ CFMobGiantRat ]

- type: quest
  id: QuestAdvTestMystery
  kind: Mystery
  name: cf-quest-thief-in-hold
  description: cf-quest-thief-in-hold-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-clues
    target: CFQuestClue
    amount: 2
    texts: [ cf-quest-paper-hold-1, cf-quest-paper-hold-2 ]
  - name: cf-quest-obj-stash
    target: CFQuestCulpritStash
    afterPrevious: true
    texts: [ cf-quest-paper-hold-culprit ]

- type: quest
  id: QuestAdvTestChain
  kind: Mystery
  name: cf-quest-ransacked-farmstead
  description: cf-quest-ransacked-farmstead-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-clues
    target: CFQuestClue
    amount: 5
    texts: [ cf-quest-paper-farmstead-1, cf-quest-paper-farmstead-2, cf-quest-paper-farmstead-3, cf-quest-paper-farmstead-4, cf-quest-paper-farmstead-5 ]
  - name: cf-quest-obj-stash
    target: CFQuestCulpritStash
    afterPrevious: true
    texts: [ cf-quest-paper-farmstead-culprit ]

- type: quest
  id: QuestAdvTestLore
  kind: Lore
  name: cf-quest-hollow-stones
  description: cf-quest-hollow-stones-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-monoliths
    target: CFQuestMonolith
    amount: 2
    texts: [ cf-quest-text-hollow-1, cf-quest-text-hollow-2 ]

- type: quest
  id: QuestAdvTestKill
  kind: Kill
  name: cf-quest-cellar-vermin
  description: cf-quest-cellar-vermin-desc
  adventure: MeadowWarren
  reward: 100
  kills:
  - name: cf-quest-kill-giant-rats
    amount: 2
    entities: [ CFMobGiantRat ]
    spawn: true

- type: quest
  id: QuestAdvTestFetch
  kind: Fetch
  name: cf-quest-signet
  description: cf-quest-signet-desc
  adventure: MeadowWarren
  reward: 100
  items:
  - name: cf-quest-item-signet
    entities: [ CFQuestRelicSignet ]
";

    private CFDevMap _map = default!;

    private CFQuestBoardSystem Board => SEntMan.System<CFQuestBoardSystem>();

    /// <summary>A human holding a wallet.</summary>
    private EntityUid Human()
    {
        var mob = SEntMan.SpawnAttachedTo("CFQuestAdvTestHuman", _map.Local(1, 0));
        var wallet = SEntMan.SpawnAttachedTo("CFWallet", _map.Local(1, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(mob, wallet));
        return mob;
    }

    /// <summary>A board posting only <paramref name="quest"/>, with it taken by <paramref name="taker"/>.</summary>
    private (Entity<CFQuestBoardComponent> Board, CFQuestEntry Entry) TakenBoard(string quest, EntityUid taker)
    {
        var uid = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(-2, -2));
        var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
        board.Comp.Pool = new() { quest };
        board.Comp.Posted = 1;
        board.Comp.Quests.Clear();
        Board.Fill(board);
        var entry = board.Comp.Quests[0];
        Assert.That(Board.TryTake(board, taker, entry.Id));
        return (board, entry);
    }

    /// <summary>Puts the taker's quests in "the adventure", here a scratch map's id on the arena floor.</summary>
    private EntityUid Place(EntityUid taker)
    {
        var world = SEntMan.System<SharedMapSystem>().CreateMap(out _);
        Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker), Is.GreaterThan(0),
            "The taker's quest is put in the adventure.");
        return world;
    }

    /// <summary>Every placed objective of one quest, in the order they were put down.</summary>
    private List<Entity<CFQuestTargetComponent>> Targets(EntityUid board, CFQuestEntry entry, int objective)
    {
        var list = new List<Entity<CFQuestTargetComponent>>();
        var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            // Quest numbers are a board's own, so two boards both have a quest 1.
            if (target.Board == board && target.EntryId == entry.Id && target.Objective == objective)
                list.Add((uid, target));
        }

        return list.OrderBy(t => t.Owner.Id).ToList();
    }

    /// <summary>A quest's quarry is part of the muster: set out again for another crew, none is doubled or lost.</summary>
    [Test]
    public async Task AQuarryIsSetOutAgainForAnotherCrew()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            TakenBoard("QuestAdvTestKill", taker);
            var muster = new CFMuster();
            var world = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            var before = Rats();
            Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker, muster: muster), Is.EqualTo(1));
            var first = Rats().Except(before).ToList();

            muster.Again(1, 4, mob => SEntMan.DeleteEntity(mob));
            var again = Rats().Except(before).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(first, Has.Count.EqualTo(2));
                Assert.That(first.All(SEntMan.Deleted));
                Assert.That(again, Has.Count.EqualTo(2));
            });
        });
    }

    private List<EntityUid> Rats()
    {
        var rats = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == "CFMobGiantRat")
                rats.Add(uid);
        }

        return rats;
    }

    /// <summary>
    /// What a player found: a finished quest stayed on the board with every line done. A finished quest leaves the
    /// board and its window, a new one is posted in its place, and the navigator no longer shows it.
    /// </summary>
    [Test]
    public async Task ADeliveryIsHandedOverAndTheBoardPostsANewQuest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var (board, entry) = TakenBoard("QuestAdvTestDelivery", taker);

            // The paper took the free hand: the parcel goes to the backpack, or the ground at the taker's feet.
            var parcels = new List<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestOnlyComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "CFQuestParcelLetter")
                    parcels.Add(uid);
            }

            Assert.That(parcels, Has.Count.EqualTo(1), "Taking a delivery hands over its parcel.");
            var parcel = parcels[0];
            Assert.That(Board.AdventureQuests().Select(q => q.Adventure.Id), Is.EqualTo(new[] { "MeadowWarren" }),
                "The navigator shows the taken quest beside its adventure.");

            Place(taker);
            var stone = Targets(board, entry, 0).Single();
            Assert.That(Board.FinishObjective(stone, taker, null), Is.False, "Not without the parcel.");
            Assert.That(Board.FinishObjective(stone, taker, parcel), "The parcel is handed over at the stone.");
            Assert.That(SEntMan.Deleted(parcel), "The parcel is given up.");

            Assert.That(entry.Ready, "The delivery is done.");
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, taker, entry));
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry), "The finished quest leaves the board.");
            Assert.That(board.Comp.Quests, Has.Count.EqualTo(1), "A new quest is posted in its place.");
            Assert.That(board.Comp.Quests[0].Taker, Is.Null);
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().TryGetUiState<CFQuestBoardState>(board.Owner,
                CFQuestBoardUiKey.Key, out var state), "The window has the board's state.");
            Assert.That(state!.Quests.Select(r => r.Id), Is.EqualTo(new[] { board.Comp.Quests[0].Id }),
                "The window shows the new quest and not the finished one.");
            Assert.That(Board.AdventureQuests(), Is.Empty, "The navigator forgets it.");
            Assert.That(SEntMan.System<CFCoinSystem>().Total(taker), Is.EqualTo(100), "The quest paid.");
        });
    }

    /// <summary>Push the Button: each lever thrown wakes its ambush, and the last finishes the quest.</summary>
    [Test]
    public async Task EachLeverWakesItsAmbushAndTheLastFinishes()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var (board, entry) = TakenBoard("QuestAdvTestButton", taker);
            Place(taker);

            var levers = Targets(board, entry, 0);
            Assert.That(levers, Has.Count.EqualTo(2), "Both levers are put in the adventure.");

            int Rats() => GiantRats().Count;

            var before = Rats();
            Assert.That(Board.FinishObjective(levers[0], taker, null));
            Assert.That(Rats(), Is.EqualTo(before + 1), "Throwing a lever wakes a rat.");
            Assert.That(entry.Done, Is.EqualTo(new[] { 1 }));
            Assert.That(levers[0].Comp.Text?.Id, Is.EqualTo("cf-quest-text-sluice-1"), "Each lever says its own line.");
            Assert.That(Board.FinishObjective(levers[0], taker, null), Is.False, "A lever counts once.");

            Assert.That(Board.FinishObjective(levers[1], taker, null));
            Assert.That(entry.Ready, "The second lever finishes it.");
        });
    }

    /// <summary>Mystery: the culprit cannot be named before the clues are found. Lore: each stone copied once.</summary>
    [Test]
    public async Task TheCulpritWaitsForTheCluesAndLoreIsCopied()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var stranger = Human();
            var (board, entry) = TakenBoard("QuestAdvTestMystery", taker);
            Place(taker);

            var clues = Targets(board, entry, 0);
            var culprit = Targets(board, entry, 1).Single();
            Assert.That(Board.FinishObjective(clues[0], stranger, null), Is.False, "A stranger's look counts for nothing.");
            Assert.That(Board.FinishObjective(culprit, taker, null), Is.False, "Not before the clues.");
            Assert.That(Board.FinishObjective(clues[0], taker, null));
            Assert.That(Board.FinishObjective(clues[1], taker, null));
            Assert.That(Board.FinishObjective(culprit, taker, null), "With the clues, the culprit is found.");
            Assert.That(entry.Ready);

            var (loreBoard, lore) = TakenBoard("QuestAdvTestLore", taker);
            Place(taker);
            foreach (var stone in Targets(loreBoard, lore, 0))
            {
                Assert.That(Board.FinishObjective(stone, taker, null));
            }

            Assert.That(lore.Ready, "Both stones copied finishes it.");
        });
    }

    /// <summary>Kill: the quarry is put in the adventure, and slaying it finishes the quest.</summary>
    [Test]
    public async Task TheQuarryIsPutInTheAdventure()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var (board, entry) = TakenBoard("QuestAdvTestKill", taker);

            var before = GiantRats().ToHashSet();
            Place(taker);
            var rats = GiantRats().Where(u => !before.Contains(u)).ToList();
            Assert.That(rats, Has.Count.EqualTo(2), "Two rats are put in the adventure.");

            foreach (var rat in rats)
            {
                var defeated = new CFCreatureDefeatedEvent(taker, SEntMan.GetComponent<CFCombatantComponent>(rat).Level);
                SEntMan.EventBus.RaiseLocalEvent(rat, ref defeated);
            }

            Assert.That(entry.Ready, "Slaying them finishes it.");
        });
    }

    /// <summary>
    /// Fetch: the relic lies in a crate in the quest's adventure, never in another site's crate, and only for the
    /// taker's company. It is put there once per world, and again in the next world once that one is gone.
    /// </summary>
    [Test]
    public async Task TheRelicLiesInTheAdventureOncePerVoyage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var stranger = Human();
            var (board, entry) = TakenBoard("QuestAdvTestFetch", taker);

            Assert.That(Board.TakeSeeds(), Is.Empty, "A quest in an adventure puts nothing in another site's crate.");

            var elsewhere = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            Assert.That(Board.PlaceQuests("MeadowWarren", elsewhere, _map.Local(0, 0), stranger), Is.Zero,
                "A stranger's voyage there gets nothing of it.");
            Assert.That(Board.PlaceQuests("OvergrownHollow", elsewhere, _map.Local(0, 0), taker), Is.Zero,
                "Nor does a voyage somewhere else.");

            var world = Place(taker);
            Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker), Is.Zero,
                "Not twice while the world stands.");

            var relic = Relics().Single();
            Assert.That(SEntMan.System<Robust.Shared.Containers.SharedContainerSystem>().TryGetContainingContainer(relic, out var crate)
                && SEntMan.GetComponent<MetaDataComponent>(crate.Owner).EntityPrototype?.ID == CFQuestBoardSystem.QuestCache.Id,
                "The relic lies in a crate.");

            SEntMan.DeleteEntity(world);
            SEntMan.DeleteEntity(relic);
            Place(taker);
            relic = Relics().Single();
            Assert.That(Board.TryHandIn(board, taker, relic), "The relic from the second voyage is handed in.");
            Assert.That(entry.Ready);
        });
    }

    private List<EntityUid> GiantRats()
    {
        var list = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == "CFMobGiantRat")
                list.Add(uid);
        }

        return list;
    }

    private List<EntityUid> Relics()
    {
        var list = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<CFQuestOnlyComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == "CFQuestRelicSignet")
                list.Add(uid);
        }

        return list;
    }

    /// <summary>Every adventure quest names an adventure, targets, quarry and items that exist, and says where it is.</summary>
    [Test]
    public async Task EveryAdventureQuestIsWhole()
    {
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ProtoMan;
            var kinds = new HashSet<CFQuestKind>();
            Assert.Multiple(() =>
            {
                foreach (var quest in protos.EnumeratePrototypes<CFQuestPrototype>())
                {
                    if (quest.ID.Contains("Test"))
                        continue;

                    kinds.Add(quest.Kind);
                    if (quest.Adventure is not { } adventure)
                        continue;

                    Assert.That(protos.HasIndex(adventure), $"{quest.ID} names adventure {adventure}, which does not exist.");
                    Assert.That(quest.Level, Is.EqualTo(protos.Index(adventure).Level), $"{quest.ID} is at its adventure's level.");
                    foreach (var objective in quest.Objectives)
                    {
                        Assert.That(protos.HasIndex<EntityPrototype>(objective.Target), $"{quest.ID}'s {objective.Target} does not exist.");
                        Assert.That(objective.Texts.Count, Is.LessThanOrEqualTo(objective.Amount), $"{quest.ID} has more texts than targets.");
                        if (objective.Wants is { } wants)
                            Assert.That(quest.Carry, Does.Contain(wants), $"{quest.ID} wants {wants} but never hands it over.");

                        foreach (var ambush in objective.Ambush)
                        {
                            Assert.That(protos.HasIndex<EntityPrototype>(ambush), $"{quest.ID}'s ambush {ambush} does not exist.");
                        }

                        foreach (var mob in objective.Defense?.Waves.SelectMany(w => w.Mobs) ?? Enumerable.Empty<EntProtoId>())
                        {
                            Assert.That(protos.HasIndex<EntityPrototype>(mob), $"{quest.ID}'s raider {mob} does not exist.");
                        }

                        if (objective.Escort || objective.Defense != null)
                        {
                            Assert.That(protos.Index<EntityPrototype>(objective.Target).TryComp<CFQuestChargeComponent>(out _, SEntMan.ComponentFactory),
                                $"{quest.ID}'s {objective.Target} is in the players' care, and must have CFQuestCharge.");
                        }
                    }

                    foreach (var kill in quest.Kills)
                    {
                        foreach (var id in kill.Entities)
                        {
                            Assert.That(protos.HasIndex<EntityPrototype>(id), $"{quest.ID}'s quarry {id} does not exist.");
                        }
                    }
                }

                foreach (var kind in Enum.GetValues<CFQuestKind>())
                {
                    Assert.That(kinds, Does.Contain(kind), $"The board has {kind} quests.");
                }
            });
        });
    }

    /// <summary>A company's mystery, placed: the taker, the board, the quest and the world.</summary>
    private (EntityUid Taker, Entity<CFQuestBoardComponent> Board, CFQuestEntry Entry, EntityUid World) Mystery()
    {
        var taker = Human();
        var (board, entry) = TakenBoard("QuestAdvTestMystery", taker);
        return (taker, board, entry, Place(taker));
    }

    /// <summary>Stands a reader on a paper's tile: a window opens only for someone in reach.</summary>
    private void StandBy(EntityUid user, EntityUid clue)
    {
        SEntMan.System<SharedTransformSystem>().SetCoordinates(user, SEntMan.GetComponent<TransformComponent>(clue).Coordinates);
    }

    private bool IsOpen(EntityUid clue, EntityUid user)
    {
        return SEntMan.System<SharedUserInterfaceSystem>().IsUiOpen(clue, PaperUiKey.Key, user);
    }

    private string Written(EntityUid clue)
    {
        return SEntMan.GetComponent<PaperComponent>(clue).Content;
    }

    [Test]
    public async Task AClueIsAPaper()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (_, board, entry, _) = Mystery();
            var papers = Targets(board, entry, 0).Concat(Targets(board, entry, 1)).ToList();
            Assert.That(papers, Has.Count.EqualTo(3));
            foreach (var paper in papers)
            {
                Assert.That(SEntMan.TryGetComponent(paper.Owner, out PaperComponent written), Is.True);
                Assert.That(written!.Content, Is.Not.Empty);
            }
        });
    }

    [Test]
    public async Task ReadingAClueCountsItOnceAndOpensIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (taker, board, entry, _) = Mystery();
            var clue = Targets(board, entry, 0)[0];
            StandBy(taker, clue);
            Assert.That(Board.FinishObjective(clue, taker, null));
            Assert.That(entry.Done[0], Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CFQuestPaperClueComponent>(clue).WasRead);
            Assert.That(IsOpen(clue, taker), "The paper opens as it is first read.");

            SEntMan.System<SharedUserInterfaceSystem>().CloseUi(clue.Owner, PaperUiKey.Key, taker);
            Assert.That(Board.TryBeginObjective(clue, taker, null));
            Assert.That(IsOpen(clue, taker), "A read paper opens at once.");
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(taker), Is.False);
            Assert.That(entry.Done[0], Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AnOutsiderOpensOnlyAReadClue()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (taker, board, entry, _) = Mystery();
            var outsider = Human();
            var clue = Targets(board, entry, 0)[0];
            StandBy(taker, clue);
            StandBy(outsider, clue);
            Assert.That(Board.TryBeginObjective(clue, outsider, null), Is.False);
            Assert.That(IsOpen(clue, outsider), Is.False);

            Assert.That(Board.FinishObjective(clue, taker, null));
            Assert.That(Board.TryBeginObjective(clue, outsider, null));
            Assert.That(IsOpen(clue, outsider));
        });
    }

    [Test]
    public async Task ReadCluesStayReadInANewWorld()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid taker = default, world = default;
        Entity<CFQuestBoardComponent> board = default;
        CFQuestEntry entry = null!;
        await Server.WaitAssertion(() =>
        {
            (taker, board, entry, world) = Mystery();
            var second = Targets(board, entry, 0).Single(t => t.Comp.Index == 1);
            Assert.That(Board.FinishObjective(second, taker, null));
            SEntMan.DeleteEntity(world);
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                SEntMan.QueueDeleteEntity(uid);
            }
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Place(taker);
            var clues = Targets(board, entry, 0);
            Assert.That(clues, Has.Count.EqualTo(2));
            Assert.That(clues.Single(t => t.Comp.Index == 1).Comp.Used, Is.True);
            Assert.That(clues.Single(t => t.Comp.Index == 0).Comp.Used, Is.False);
        });
    }

    [Test]
    public async Task NobodyWritesOnAClue()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (taker, board, entry, _) = Mystery();
            var clue = Targets(board, entry, 0)[0];
            var story = Written(clue);
            foreach (var tool in new[] { "Pen", "RubberStampApproved" })
            {
                var item = SEntMan.SpawnAttachedTo(tool, _map.Local(1, 0));
                var used = new InteractUsingEvent(taker, item, clue, _map.Local(0, 0));
                SEntMan.EventBus.RaiseLocalEvent(clue.Owner, used);
            }

            var typed = new PaperInputTextMessage("I was here") { Actor = taker, UiKey = PaperUiKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(clue.Owner, typed);

            var paper = SEntMan.GetComponent<PaperComponent>(clue);
            Assert.That(paper.Content, Is.EqualTo(story));
            Assert.That(paper.StampedBy, Is.Empty);
        });
    }

    private CFQuestRouteSystem Route => SEntMan.System<CFQuestRouteSystem>();

    /// <summary>A five clue mystery placed from <paramref name="entrance"/>: its clues in order, then the stash.</summary>
    private (List<Entity<CFQuestTargetComponent>> Clues, Entity<CFQuestTargetComponent> Stash) Chain(EntityCoordinates entrance)
    {
        var taker = Human();
        var (board, entry) = TakenBoard("QuestAdvTestChain", taker);
        var world = SEntMan.System<SharedMapSystem>().CreateMap(out _);
        Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker, entrance: entrance), Is.EqualTo(1));
        var clues = Targets(board, entry, 0).OrderBy(t => t.Comp.Index).ToList();
        Assert.That(clues, Has.Count.EqualTo(5));
        return (clues, Targets(board, entry, 1).Single());
    }

    private EntityCoordinates At(EntityUid uid)
    {
        return SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
    }

    private int Walk(EntityCoordinates from, EntityUid to)
    {
        var route = Route.Find(from, new List<EntityCoordinates> { At(to) }, 2000, out _);
        Assert.That(route, Is.Not.Null);
        return route!.Count;
    }

    [Test]
    public async Task CluesRunFromTheEntranceToTheStash()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var entrance = _map.Local(-1, 0);
            var (clues, stash) = Chain(entrance);
            var whole = Walk(entrance, stash);
            // On a walk with no room for five papers in a row they lie beside each other, in no order.
            if (whole > clues.Count)
                Assert.That(Walk(entrance, clues[0]), Is.LessThan(Walk(entrance, clues[4])));

            foreach (var clue in clues)
            {
                Assert.That(Walk(entrance, clue), Is.LessThanOrEqualTo(whole + 2));
            }
        });
    }

    [Test]
    public async Task EachClueSaysWhereTheNextLies()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (clues, stash) = Chain(_map.Local(-1, 0));
            for (var n = 0; n < clues.Count; n++)
            {
                var next = n + 1 < clues.Count ? clues[n + 1].Owner : stash.Owner;
                var where = Route.Where(Route.Step(At(clues[n]))!.Value, Route.Step(At(next))!.Value);
                Assert.That(Written(clues[n]), Does.Contain(where));
            }
        });
    }

    [Test]
    public async Task SignsLieNearEveryQuestThing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (clues, stash) = Chain(_map.Local(-1, 0));
            var things = clues.Select(c => c.Owner).Append(stash.Owner).ToList();
            var signs = new List<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID.StartsWith("CFQuestSign") == true)
                    signs.Add(uid);
            }

            Assert.That(signs.Count, Is.InRange(3 * things.Count, 4 * things.Count));
            foreach (var thing in things)
            {
                var near = signs.Count(sign => (At(sign).Position - At(thing).Position).Length() <= 5f);
                Assert.That(near, Is.GreaterThanOrEqualTo(3));
            }

            var taken = things.Select(thing => At(thing).Position).ToHashSet();
            foreach (var sign in signs)
            {
                Assert.That(taken.Add(At(sign).Position), Is.True, "two things on one tile");
                Assert.That(SEntMan.HasComponent<ItemComponent>(sign), Is.False);
                // Without it nobody can shift-click a sign to examine it.
                // The server drops that component, so it is asked of the client's prototype.
                var id = SEntMan.GetComponent<MetaDataComponent>(sign).EntityPrototype!.ID;
                Assert.That(CProtoMan.Index<EntityPrototype>(id).Components.ContainsKey("Clickable"));
                Assert.That(SEntMan.GetComponent<TransformComponent>(sign).Anchored, Is.True);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(sign).EntityDescription, Is.Not.Empty);
            }
        });
    }

    /// <summary>With no walk on kept ground, no clue is laid where the terrain will rise over it.</summary>
    [Test]
    public async Task CluesKeepToAllowedGroundWithNoWalkThere()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var (board, entry) = TakenBoard("QuestAdvTestChain", taker);
            var world = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            // Only just east of the middle, so the stash is near and the walk to it starts on ground not kept.
            bool East(EntityUid grid, Vector2i tile) =>
                tile.X >= _map.Origin.X && Math.Abs(tile.X - _map.Origin.X) + Math.Abs(tile.Y - _map.Origin.Y) <= 4;
            Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker, East,
                entrance: _map.Local(-3, 0)), Is.EqualTo(1));
            foreach (var clue in Targets(board, entry, 0))
            {
                Assert.That(At(clue).Position.X, Is.GreaterThanOrEqualTo(_map.Origin.X));
            }
        });
    }

    [Test]
    public async Task WithNoRouteTheCluesStillLie()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x != 0 || y != 0)
                        SEntMan.SpawnAttachedTo("WallSolid", _map.Local(-2 + x, -2 + y));
                }
            }

            var (clues, _) = Chain(_map.Local(-2, -2));
            foreach (var clue in clues)
            {
                Assert.That(Written(clue), Is.Not.Empty);
            }
        });
    }

    [Test]
    [TestCase(1, 1, 0, "near", null)]
    [TestCase(0, 8, 0, "short", "n")]
    [TestCase(20, 0, 0, "middle", "e")]
    [TestCase(-30, -30, 0, "far", "sw")]
    [TestCase(10, -10, 0, "middle", "se")]
    [TestCase(0, 1, -1, "below", null)]
    [TestCase(-9, 0, -2, "below-dir", "w")]
    [TestCase(1, 0, 1, "above", null)]
    [TestCase(-6, 6, 1, "above-dir", "nw")]
    public void WhereSaysDirectionAndLevel(int x, int y, int levels, string key, string dir)
    {
        var (found, way) = CFQuestRouteSystem.WhereKey(new Vector2i(x, y), levels);
        Assert.That(found, Is.EqualTo($"cf-quest-where-{key}"));
        Assert.That(way, Is.EqualTo(dir));
    }
}
