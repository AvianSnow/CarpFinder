using Content.Server.CF.Paper;
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Client.CF.Quests;
using Content.Server.CF.Adventure;
using Content.Server.CF.Quests;
using Content.Server.CF.Shop;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.Quests;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.IoC;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>
/// Taking a quest from the board gives its paper, handing in what it asks for counts toward it, and the last of it
/// pays coins and XP and posts a new quest.
/// </summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestBoardTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestTestHuman
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience

- type: quest
  id: QuestTestBarsAndLogs
  name: cf-quest-lizard-plush
  description: cf-quest-lizard-plush-desc
  level: 1
  tier: Moderate
  reward: 500
  items:
  - name: cf-quest-item-lizard-plush
    amount: 3
    entities: [ CFIronBar1 ]
    seed: false
  - name: cf-quest-item-rubber-duck
    amount: 2
    entities: [ CFWoodLog ]
    seed: false

- type: quest
  id: QuestTestPlush
  name: cf-quest-lizard-plush
  description: cf-quest-lizard-plush-desc
  level: 1
  tier: Minor
  reward: 150
  items:
  - name: cf-quest-item-lizard-plush
    entities: [ PlushieLizard ]

- type: quest
  id: QuestTestRats
  name: cf-quest-wolves
  description: cf-quest-wolves-desc
  level: 1
  tier: Moderate
  reward: 250
  kills:
  - name: cf-quest-kill-wolves
    amount: 2
    entities: [ CFQuestTestRat ]

- type: entity
  parent: CFMobGiantRat
  id: CFQuestTestRat

- type: entity
  parent: CFQuestBoard
  id: CFQuestTestPlushBoard
  components:
  - type: CFQuestBoard
    posted: 1
    pool: [ QuestTestPlush ]

- type: entity
  parent: CFQuestBoard
  id: CFQuestTestKillBoard
  components:
  - type: CFQuestBoard
    posted: 1
    pool: [ QuestTestRats ]

- type: entity
  parent: CFQuestBoard
  id: CFQuestTestBoard
  components:
  - type: CFQuestBoard
    posted: 1
    pool: [ QuestTestBarsAndLogs ]
";

    private CFDevMap _map = default!;

    private CFQuestBoardSystem Board => SEntMan.System<CFQuestBoardSystem>();
    private CFCoinSystem Coins => SEntMan.System<CFCoinSystem>();

    /// <summary>A human holding a wallet with 10 gp in it.</summary>
    private EntityUid Human()
    {
        var mob = SEntMan.SpawnAttachedTo("CFQuestTestHuman", _map.Local(1, 0));
        var wallet = SEntMan.SpawnAttachedTo("CFWallet", _map.Local(1, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(mob, wallet));
        Coins.PayInto(wallet, mob, 1000);
        return mob;
    }

    [Test]
    public async Task TakeHandInAndGetPaid()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFQuestTestBoard", _map.Local(0, 0));
            var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
            Assert.That(board.Comp.Quests, Has.Count.EqualTo(1), "The board posts a quest as it is placed.");
            var entry = board.Comp.Quests[0];

            var mob = Human();
            var other = Human();
            var bars = SEntMan.SpawnAttachedTo("CFIronBar5", _map.Local(1, 0));

            Assert.That(Board.TryHandIn(board, mob, bars), Is.False, "Nothing counts before the quest is taken.");
            Assert.That(SEntMan.GetComponent<StackComponent>(bars).Count, Is.EqualTo(5));

            Assert.That(Board.TryTake(board, mob, entry.Id));
            Assert.That(Board.TryTake(board, other, entry.Id), Is.False, "One quest, one taker.");

            var paper = SEntMan.System<SharedHandsSystem>().EnumerateHeld(mob)
                .FirstOrDefault(SEntMan.HasComponent<PaperComponent>);
            Assert.That(paper, Is.Not.EqualTo(EntityUid.Invalid), "The taker is handed the quest's paper.");
            Assert.That(SEntMan.GetComponent<PaperComponent>(paper).Content, Does.Contain("lizard plush"));

            Assert.That(Board.TryHandIn(board, mob, bars));
            Assert.That(SEntMan.GetComponent<StackComponent>(bars).Count, Is.EqualTo(2),
                "Only the three bars the quest needs are taken from the stack.");
            Assert.That(entry.Delivered, Is.EqualTo(new[] { 3, 0 }));
            Assert.That(board.Comp.Quests, Does.Contain(entry), "The logs are still missing.");

            var sack = SEntMan.SpawnAttachedTo("CFSackFarming", _map.Local(1, 0));
            var storage = SEntMan.System<SharedStorageSystem>();
            for (var i = 0; i < 2; i++)
            {
                var log = SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(1, 0));
                Assert.That(storage.Insert(sack, log, out _, playSound: false));
            }

            Assert.That(Board.TryHandIn(board, mob, bars), Is.False, "The bars are all in.");
            Assert.That(Board.TryHandIn(board, mob, sack), "A sack hands in what is in it.");
            Assert.That(SEntMan.GetComponent<StorageComponent>(sack).Container.ContainedEntities, Is.Empty);

            Assert.That(entry.Ready, "Every task is done.");
            Assert.That(Coins.Total(mob), Is.EqualTo(1000), "Nothing is paid until the contract is handed in.");
            var unsigned = CFQuestContracts.Contract(SEntMan, board, entry, SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(Board.TryHandIn(board, mob, unsigned), Is.False, "An unsigned contract is refused.");
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, mob, entry), "A signed one is taken.");

            Assert.That(Coins.Total(mob), Is.EqualTo(1500), "The quest paid 5 gp.");
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(mob).Xp, Is.EqualTo(CFExperienceAwards.QuestXp(CFQuestTier.Moderate, 0)),
                "A moderate quest of the character's own level, done alone, is the moderate award.");
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry));
            Assert.That(board.Comp.Quests, Has.Count.EqualTo(1), "A new quest is posted in its place.");
            Assert.That(board.Comp.Quests[0].Taker, Is.Null);
        });
    }

    [Test]
    public async Task ThePaperTicksEachLineAndTheQuestAsTheyAreDone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFQuestTestBoard", _map.Local(0, 0));
            var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
            var entry = board.Comp.Quests[0];
            var mob = Human();
            Assert.That(Board.TryTake(board, mob, entry.Id));

            var paper = SEntMan.System<SharedHandsSystem>().EnumerateHeld(mob)
                .First(SEntMan.HasComponent<PaperComponent>);
            string Text() => SEntMan.GetComponent<PaperComponent>(paper).Content;

            Assert.That(Text(), Does.Not.Contain("[tick=done]"), "Nothing is done yet.");
            Assert.That(Text(), Does.Contain("[tick]"), "Each line has an empty box.");
            Assert.That(Text(), Does.Contain("0/3"), "And how far along it is.");

            var bars = SEntMan.SpawnAttachedTo("CFIronBar5", _map.Local(1, 0));
            Assert.That(Board.TryHandIn(board, mob, bars));
            Assert.That(Text(), Does.Contain("[tick=done]"), "The bars are in: that line is ticked.");
            Assert.That(Text(), Does.Contain("3/3"));
            Assert.That(Text(), Does.Contain("[tick]"), "The logs are still missing.");

            var logs = SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(1, 0));
            var more = SEntMan.SpawnAttachedTo("CFWoodLog", _map.Local(1, 0));
            Assert.That(Board.TryHandIn(board, mob, logs));
            Assert.That(Board.TryHandIn(board, mob, more));
            Assert.That(Text(), Does.Contain("[tick=done] [bold]All done"), "Every task is done: the contract says to sign it.");
            Assert.That(Text(), Does.Contain("[signature]"));

            SEntMan.System<CFPaperCheckSystem>().Sign((paper, SEntMan.GetComponent<PaperComponent>(paper)), mob, 0);
            Assert.That(Board.TryHandIn(board, mob, paper), "The signed contract is handed in.");
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry), "The quest is done and paid.");
            Assert.That(Text(), Does.Not.Contain("[tick]"), "Every box on the paper is ticked.");
            Assert.That(Text(), Does.Contain("Quest completed"));
        });
    }

    [Test]
    public async Task EveryQuestPaysMoreThanItsGoods()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var merchant = SEntMan.System<CFMerchantSystem>();
            var board = SEntMan.System<CFQuestBoardSystem>();
            Assert.Multiple(() =>
            {
                foreach (var quest in Server.ProtoMan.EnumeratePrototypes<CFQuestPrototype>())
                {
                    if (quest.ID.Contains("Test"))
                        continue;

                    Assert.That(quest.Items.Count + quest.Kills.Count + quest.Objectives.Count, Is.Positive, $"{quest.ID} asks for nothing.");
                    Assert.That(quest.Level, Is.InRange(-1, 25), quest.ID);
                    foreach (var kill in quest.Kills)
                    {
                        Assert.That(kill.Amount, Is.Positive, quest.ID);
                        Assert.That(kill.Entities, Is.Not.Empty, quest.ID);
                        foreach (var id in kill.Entities)
                        {
                            Assert.That(Server.ProtoMan.HasIndex<EntityPrototype>(id.Id), $"{quest.ID} wants {id} slain, which does not exist.");
                        }
                    }

                    var worth = 0;
                    foreach (var item in quest.Items)
                    {
                        Assert.That(item.Amount, Is.Positive, quest.ID);
                        Assert.That(item.Entities, Is.Not.Empty, $"{quest.ID} needs something to match.");
                        if (item.Entities.Count == 0)
                            continue;

                        var sample = SEntMan.SpawnAttachedTo(item.Entities[0], _map.Local(1, 0));
                        Assert.That(board.Matches(item, sample), $"{quest.ID}: {item.Entities[0]} counts for it.");
                        var count = SEntMan.GetComponentOrNull<StackComponent>(sample)?.Count ?? 1;
                        worth += merchant.Worth(sample) / count * item.Amount;
                        SEntMan.DeleteEntity(sample);
                    }

                    Assert.That(quest.Reward, Is.GreaterThan(worth),
                        $"{quest.ID} pays {quest.Reward} cp for goods worth {worth} cp.");
                }
            });
        });
    }

    /// <summary>
    /// The exploit this closes: buying goods and handing them straight in. No quest may ask for anything the merchant
    /// lists (every CF item, by <c>CFShopView.ScanItems</c>), a CF character's loadouts give, or a bench crafts, nor for a child of one.
    /// </summary>
    [Test]
    public async Task NoQuestItemCanBeBoughtGivenOrCrafted()
    {
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ProtoMan;
            var factory = SEntMan.ComponentFactory;
            var wanted = new Dictionary<string, string>();
            foreach (var quest in protos.EnumeratePrototypes<CFQuestPrototype>())
            {
                if (quest.ID.Contains("Test"))
                    continue;

                foreach (var item in quest.Items)
                {
                    foreach (var id in item.Entities)
                    {
                        Assert.That(protos.HasIndex<EntityPrototype>(id.Id), $"{quest.ID} asks for {id}, which does not exist.");
                        wanted[id.Id] = quest.ID;
                    }
                }
            }

            // Whether the prototype is a wanted item, or a child of one, which the board would also take.
            string Wanted(string id)
            {
                if (!protos.TryIndex<EntityPrototype>(id, out var proto))
                    return null;

                foreach (var parent in protos.EnumerateParents<EntityPrototype>(proto, includeSelf: true))
                {
                    if (wanted.TryGetValue(parent.ID, out var quest))
                        return quest;
                }

                return null;
            }

            Assert.Multiple(() =>
            {
                foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
                {
                    // A relic or parcel only a quest makes is not listed by the shop, and has no price.
                    if (proto.Abstract || !proto.ID.StartsWith("CF", StringComparison.Ordinal)
                        || !proto.TryComp<Content.Shared.Item.ItemComponent>(out _, factory)
                        || proto.TryComp<CFQuestOnlyComponent>(out _, factory))
                    {
                        continue;
                    }

                    Assert.That(Wanted(proto.ID), Is.Null, $"The merchant sells {proto.ID}, which a quest wants.");
                }

                void CheckGear(Content.Shared.Roles.IEquipmentLoadout gear, string source)
                {
                    var ids = new List<string>();
                    ids.AddRange(gear.Equipment.Values.Select(e => e.Id));
                    ids.AddRange(gear.Inhand.Select(e => e.Id));
                    ids.AddRange(gear.Storage.Values.SelectMany(l => l).Select(e => e.Id));
                    foreach (var id in ids)
                    {
                        Assert.That(Wanted(id), Is.Null, $"{source} gives {id}, which a quest wants.");
                    }
                }

                // Every CF job buys from this one role loadout (CFLoadouts.RoleFor). Stock's trinkets have plushies, but
                // no CF character can reach them.
                var role = protos.Index<Content.Shared.Preferences.Loadouts.RoleLoadoutPrototype>(Content.Shared.CF.Shop.CFLoadouts.Role);
                var loadouts = role.Groups
                    .SelectMany(g => protos.Index(g).Loadouts)
                    .Select(l => protos.Index(l));
                foreach (var loadout in loadouts)
                {
                    CheckGear(loadout, $"Loadout {loadout.ID}");
                    if (loadout.StartingGear is { } gear && protos.TryIndex(gear, out var starting))
                        CheckGear(starting, $"Loadout {loadout.ID}");
                }

                foreach (var recipe in protos.EnumeratePrototypes<Content.Shared.CF.Crafting.CFCraftingRecipePrototype>())
                {
                    Assert.That(Wanted(recipe.Result.Id), Is.Null, $"Recipe {recipe.ID} crafts {recipe.Result}, which a quest wants.");
                }
            });
        });
    }

    /// <summary>
    /// Taking a fetch quest puts its toy in the next generated crate, once. Giving it up and taking it again
    /// seeds it again.
    /// </summary>
    [Test]
    public async Task ATakenQuestsItemLiesInTheNextCrate()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            // Quests other tests left taken on a reused server are seeded and out of the way first.
            Board.TakeSeeds();

            var uid = SEntMan.SpawnAttachedTo("CFQuestTestPlushBoard", _map.Local(0, 0));
            var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
            var entry = board.Comp.Quests[0];
            Assert.That(Board.TakeSeeds(), Is.Empty, "Nothing is seeded for a quest nobody took.");

            var mob = Human();
            Assert.That(Board.TryTake(board, mob, entry.Id));

            var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Cave"));
            var crate = SEntMan.SpawnAttachedTo(site.LootCrate, _map.Local(2, 0));
            SEntMan.System<CFAdventureSiteSystem>().FillCrate(crate, 0, 1, site);

            var containers = SEntMan.System<SharedContainerSystem>();
            var inCrate = containers.GetAllContainers(crate)
                .SelectMany(c => c.ContainedEntities)
                .Where(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "PlushieLizard")
                .ToList();
            Assert.That(inCrate, Has.Count.EqualTo(1), "The crate holds the plush the quest wants.");
            Assert.That(Board.Matches(Server.ProtoMan.Index(entry.Quest).Items[0], inCrate[0]));

            Assert.That(Board.TakeSeeds(), Is.Empty, "A quest is seeded once.");

            Board.TryHandIn(board, mob, inCrate[0]);
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, mob, entry));
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry), "The found plush finishes the quest.");
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(mob).Xp, Is.EqualTo(CFExperienceAwards.QuestXp(CFQuestTier.Minor, 0)),
                "A minor quest of the character's level is the minor award.");
        });
    }

    /// <summary>
    /// Kills by the taker and the taker's party count toward a kill quest, once each; a stranger's do not. The last
    /// kill pays the killer and shares the quest's XP with the party.
    /// </summary>
    [Test]
    public async Task KillsByTheCompanyCountAndTheLastPays()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFQuestTestKillBoard", _map.Local(0, 0));
            var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
            var entry = board.Comp.Quests[0];

            var taker = Human();
            var ally = Human();
            var stranger = Human();
            var party = SEntMan.System<CFPartySystem>();
            party.Join(taker, "QuestTestKillers");
            party.Join(ally, "QuestTestKillers");

            Assert.That(Board.TryTake(board, taker, entry.Id));

            void Kill(EntityUid killer)
            {
                var rat = SEntMan.SpawnAttachedTo("CFQuestTestRat", _map.Local(2, 0));
                var level = SEntMan.GetComponent<CFCombatantComponent>(rat).Level;
                var defeated = new CFCreatureDefeatedEvent(killer, level);
                SEntMan.EventBus.RaiseLocalEvent(rat, ref defeated);
            }

            Kill(stranger);
            Assert.That(entry.Slain, Is.EqualTo(new[] { 0 }), "A stranger's kill is not the company's.");

            Kill(ally);
            Assert.That(entry.Slain, Is.EqualTo(new[] { 1 }), "An ally's kill counts.");

            var coins = Coins.Total(ally);
            var xpBefore = SEntMan.GetComponent<CFExperienceComponent>(taker).Xp;
            Kill(ally);
            Assert.That(entry.Ready, "The second kill finishes it.");
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, ally, entry), "Anyone of the company signs and hands it in.");
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry));
            Assert.That(Coins.Total(ally), Is.EqualTo(coins + 250), "The one who hands it in is paid.");

            var ratProto = Server.ProtoMan.Index(new EntProtoId("CFQuestTestRat"));
            ratProto.TryComp<CFCombatantComponent>(out var ratCombat, SEntMan.ComponentFactory);
            var creature = CFExperienceAwards.CreatureXp(ratCombat!.Level - 1);
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(taker).Xp - xpBefore, Is.EqualTo(creature + CFExperienceAwards.QuestXp(CFQuestTier.Moderate, 0)),
                "The taker shares the rat's XP and the quest's 30.");
            Assert.That(board.Comp.Quests, Has.Count.EqualTo(1), "A new quest is posted in its place.");
        });
    }

    /// <summary>
    /// The window filters by level, as the airship navigator does, with a choice for quests around the viewer's own
    /// level, and shows each quest's XP for the viewer's level.
    /// </summary>
    [Test]
    public async Task TheWindowFiltersByLevelAndShowsXpForTheViewer()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFQuestBoardWindow { ViewerLevel = 2 };
            CFQuestRow Row(int id, string quest) => new(id, new ProtoId<CFQuestPrototype>(quest), null, null, new int[1], new int[1], new int[0]);
            var state = new CFQuestBoardState(new List<CFQuestRow>
            {
                Row(1, "SlayTheHornedDragon"), // level 4, major
                Row(2, "LostLizardPlush"), // level 1, minor
                Row(3, "BeekeepersCharm"), // level 2, minor
                Row(4, "SnakeCharmersSnake"), // level 3, moderate
                Row(5, "TheGuildCarp"), // level 4, moderate
            });
            window.UpdateState(state);

            Assert.That(window.Shown().Select(r => r.Id), Is.EqualTo(new[] { 2, 3, 4, 1, 5 }),
                "All levels, low to high, then by name.");

            window.SelectLevel(CFQuestBoardWindow.AroundMine);
            Assert.That(window.Shown().Select(r => r.Id), Is.EquivalentTo(new[] { 2, 3, 4 }),
                "Around level 2 is levels 1 to 3.");

            window.SelectLevel(4);
            Assert.That(window.Shown().Select(r => r.Id), Is.EquivalentTo(new[] { 1, 5 }));

            window.SelectLevel(CFQuestBoardWindow.AllLevels);
            window.SelectSort(1);
            Assert.That(window.Shown().First().Id, Is.AnyOf(1, 5), "High to low starts at level 4.");

            var protos = IoCManager.Resolve<IPrototypeManager>();
            Assert.Multiple(() =>
            {
                Assert.That(window.XpFor(protos.Index(new ProtoId<CFQuestPrototype>("SlayTheHornedDragon"))), Is.EqualTo(CFExperienceAwards.QuestXp(CFQuestTier.Major, 2)),
                    "A major quest 2 levels above is twice the major award.");
                Assert.That(window.XpFor(protos.Index(new ProtoId<CFQuestPrototype>("BeekeepersCharm"))), Is.EqualTo(CFExperienceAwards.QuestXp(CFQuestTier.Minor, 0)),
                    "A minor quest of the viewer's level is the minor award.");
                Assert.That(window.XpFor(protos.Index(new ProtoId<CFQuestPrototype>("LostLizardPlush"))), Is.EqualTo(CFExperienceAwards.QuestXp(CFQuestTier.Minor, -1)),
                    "A minor quest a level below is three quarters of the minor award, rounded.");
            });
        });
    }
}
