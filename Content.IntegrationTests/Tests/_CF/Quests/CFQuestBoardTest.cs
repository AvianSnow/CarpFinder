using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Quests;
using Content.Server.CF.Shop;
using Content.Shared.CF.Character;
using Content.Shared.CF.Quests;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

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
  name: cf-quest-iron-bars
  description: cf-quest-iron-bars-desc
  xp: 30
  reward: 500
  items:
  - name: cf-quest-item-iron-bars
    amount: 3
    entities: [ CFIronBar1 ]
  - name: cf-quest-item-logs
    amount: 2
    entities: [ CFWoodLog ]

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
            Assert.That(SEntMan.GetComponent<PaperComponent>(paper).Content, Does.Contain("iron bars"));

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

            Assert.That(Coins.Total(mob), Is.EqualTo(1500), "The quest paid 5 gp.");
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(mob).Xp, Is.EqualTo(30));
            Assert.That(board.Comp.Quests, Does.Not.Contain(entry));
            Assert.That(board.Comp.Quests, Has.Count.EqualTo(1), "A new quest is posted in its place.");
            Assert.That(board.Comp.Quests[0].Taker, Is.Null);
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

                    Assert.That(quest.Items, Is.Not.Empty, quest.ID);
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
}
