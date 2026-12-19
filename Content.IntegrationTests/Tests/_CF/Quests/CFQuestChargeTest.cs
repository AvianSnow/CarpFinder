using Content.Shared.CF.Airship;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.CF.Quests;
using Content.Server.CF.Shop;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Quests;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>
/// Quests that put something in the players' care: a person to bring aboard an airship (Escort), and a ward to hold
/// against waves of monsters (Defense and control). Each counts when done, and when lost the quest stays taken and
/// is put in the adventure again on the next voyage.
/// </summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestChargeTest : GameTest
{
    private static readonly Box2i Footprint = new(-3, -3, 3, 3);
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestChargeTestHuman
  components:
  - type: CFPlayerCharacter
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience

- type: quest
  id: QuestChargeTestEscort
  kind: Escort
  name: cf-quest-escort-apprentice
  description: cf-quest-escort-apprentice-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-escort-apprentice
    target: CFQuestApprentice
    escort: true

- type: quest
  id: QuestChargeTestDefense
  kind: Defense
  name: cf-quest-ward-warren
  description: cf-quest-ward-warren-desc
  adventure: MeadowWarren
  reward: 100
  objectives:
  - name: cf-quest-obj-ward
    target: CFQuestWardStone
    defense:
      seconds: 2
      waves:
      - at: 0
        mobs: [ CFQuestChargeTestRaider ]
      - at: 1
        mobs: [ CFQuestChargeTestRaider ]

# A raider of fixed level for the ward's waves, as real monsters are rebalanced. Waves are fitted to the quest's threat
# for the party: a moderate fight for one character at level 1 is 20 XP, and two of these at level -3 (10 XP each) fit.
- type: entity
  parent: CFMobGiantRat
  id: CFQuestChargeTestRaider
  components:
  - type: CFCombatant
    level: -3
";

    private CFDevMap _map = default!;

    private CFQuestBoardSystem Board => SEntMan.System<CFQuestBoardSystem>();

    private EntityUid Human()
    {
        var mob = SEntMan.SpawnAttachedTo("CFQuestChargeTestHuman", _map.Local(1, 0));
        var wallet = SEntMan.SpawnAttachedTo("CFWallet", _map.Local(1, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(mob, wallet));
        return mob;
    }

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

    private void Place(EntityUid taker)
    {
        var world = SEntMan.System<SharedMapSystem>().CreateMap(out _);
        Assert.That(Board.PlaceQuests("MeadowWarren", world, _map.Local(0, 0), taker), Is.GreaterThan(0));
    }

    private Entity<CFQuestTargetComponent> Target(EntityUid board, CFQuestEntry entry)
    {
        var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            if (target.Board == board && target.EntryId == entry.Id)
                return (uid, target);
        }

        Assert.Fail("The quest's target was not put in the adventure.");
        return default;
    }

    private List<EntityUid> Rats()
    {
        var list = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID is "CFMobGiantRat" or "CFQuestChargeTestRaider")
                list.Add(uid);
        }

        return list;
    }

    /// <summary>
    /// The person follows whoever found them, nobody of theirs can hurt them, and once aboard an airship the quest is
    /// done and they go below decks.
    /// </summary>
    [Test]
    public async Task APersonFollowsAndCountsAboardTheAirship()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid taker = default;
        EntityUid person = default;
        Entity<CFQuestBoardComponent> board = default;
        CFQuestEntry entry = default!;

        await Server.WaitAssertion(() =>
        {
            taker = Human();
            var stranger = Human();
            (board, entry) = TakenBoard("QuestChargeTestEscort", taker);
            Place(taker);

            var target = Target(board, entry);
            person = target.Owner;
            Assert.That(Board.FinishObjective(target, stranger, null), Is.False, "A stranger cannot lead them off.");
            Assert.That(Board.FinishObjective(target, taker, null), "The taker finds them.");
            Assert.That(entry.Done, Is.EqualTo(new[] { 0 }), "Found is not yet brought home.");

            var companion = SEntMan.GetComponent<CFCompanionComponent>(person);
            Assert.That(companion.Summoner, Is.EqualTo(taker), "They follow the one who found them.");
            Assert.That(companion.Peaceful, "They never fight.");
            Assert.That(Board.FinishObjective(target, taker, null), Is.False, "They are found once.");

            var factions = SEntMan.System<CFFactionSystem>();
            Assert.That(factions.CanHarm(taker, person), Is.False, "Their rescuer cannot hurt them.");
            Assert.That(factions.CanHarm(stranger, person), Is.False, "Nor can any other player.");
            var rat = SEntMan.SpawnAttachedTo("CFMobGiantRat", _map.Local(-3, 3));
            Assert.That(factions.CanHarm(rat, person), "A monster can.");

            // Aboard an airship.
            SEntMan.System<SharedMapSystem>().CreateMap(out var shipMap);
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(shipMap, Ship, out var ship));
            EntityUid helm = default;
            var consoles = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship!.Value)
                    helm = uid;
            }

            Assert.That(Board.OnAirship(person), Is.False, "The arena floor is no airship.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(person, SEntMan.GetComponent<TransformComponent>(helm).Coordinates);
            Assert.That(Board.OnAirship(person), "Now they stand on its deck.");
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entry.Ready, "Brought aboard, the quest is done.");
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, taker, entry), "Its contract, signed, is handed in.");
            Assert.That(SEntMan.System<CFCoinSystem>().Total(taker), Is.EqualTo(100), "The rescuer hands in the contract and is paid.");
            Assert.That(SEntMan.Deleted(person), "They go below decks.");
        });
    }

    /// <summary>A person who dies leaves the quest taken, and it is put in the adventure again on the next voyage.</summary>
    [Test]
    public async Task APersonLostWaitsForTheNextVoyage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            var (board, entry) = TakenBoard("QuestChargeTestEscort", taker);
            Place(taker);

            var target = Target(board, entry);
            Assert.That(Board.FinishObjective(target, taker, null));
            SEntMan.System<MobStateSystem>().ChangeMobState(target.Owner, MobState.Dead);

            Assert.That(board.Comp.Quests, Does.Contain(entry), "The quest is not lost with them.");
            Assert.That(entry.Taker, Is.EqualTo(taker), "It stays taken.");
            Assert.That(entry.PlacedOn, Is.Null, "It waits for another voyage.");
            Assert.That(SEntMan.HasComponent<CFCompanionComponent>(target.Owner), Is.False, "The body follows nobody.");
            Assert.That(SEntMan.HasComponent<CFQuestTargetComponent>(target.Owner), Is.False, "The body counts for nothing.");

            Place(taker);
            Assert.That(Target(board, entry).Owner, Is.Not.EqualTo(target.Owner), "The next voyage has them again.");
        });
    }

    /// <summary>
    /// Woken, the ward draws its waves, which go for it before anyone else; players cannot hurt it; and once it has
    /// stood its time the quest is done and the raiders are left to themselves.
    /// </summary>
    [Test]
    public async Task TheWardDrawsItsWavesAndHolds()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid taker = default;
        EntityUid ward = default;
        Entity<CFQuestBoardComponent> board = default;
        CFQuestEntry entry = default!;
        var before = new HashSet<EntityUid>();

        await Server.WaitAssertion(() =>
        {
            taker = Human();
            (board, entry) = TakenBoard("QuestChargeTestDefense", taker);
            Place(taker);

            var target = Target(board, entry);
            ward = target.Owner;
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(taker, ward), Is.False, "Players cannot break the ward.");

            before = Rats().ToHashSet();
            Assert.That(Board.FinishObjective(target, taker, null), "The ward wakes.");
            var raiders = Rats().Where(r => !before.Contains(r)).ToList();
            Assert.That(raiders, Has.Count.EqualTo(1), "The first wave comes at once.");
            Assert.That(SEntMan.GetComponent<CFGOAPSiegeComponent>(raiders[0]).Target, Is.EqualTo(ward),
                "It is sent against the ward.");
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(raiders[0], ward), "Monsters can break it.");
            Assert.That(entry.Done, Is.EqualTo(new[] { 0 }), "Woken is not yet held.");
            Assert.That(Board.FinishObjective(target, taker, null), Is.False, "It is woken once.");
        });

        await Pair.RunTicksSync(40);

        await Server.WaitAssertion(() =>
        {
            var raiders = Rats().Where(r => !before.Contains(r)).ToList();
            Assert.That(raiders, Has.Count.EqualTo(2), "The second wave follows a second later.");
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(raiders[0]).Target, Is.EqualTo(ward),
                "The raider is after the ward.");
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entry.Ready, "Held for its time, the quest is done.");
            Assert.That(CFQuestContracts.SignAndHandIn(SEntMan, board, taker, entry), "Its contract, signed, is handed in.");
            Assert.That(SEntMan.System<CFCoinSystem>().Total(taker), Is.EqualTo(100), "The one who hands it in is paid.");
            foreach (var raider in Rats().Where(r => !before.Contains(r)))
            {
                Assert.That(SEntMan.HasComponent<CFGOAPSiegeComponent>(raider), Is.False,
                    "The raiders are left to choose for themselves.");
            }
        });
    }

    /// <summary>A ward that falls crumbles, and the quest waits for another voyage.</summary>
    [Test]
    public async Task AFallenWardWaitsForTheNextVoyage()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ward = default;
        Entity<CFQuestBoardComponent> board = default;
        CFQuestEntry entry = default!;

        await Server.WaitAssertion(() =>
        {
            var taker = Human();
            (board, entry) = TakenBoard("QuestChargeTestDefense", taker);
            Place(taker);

            var target = Target(board, entry);
            ward = target.Owner;
            var before = Rats().ToHashSet();
            Assert.That(Board.FinishObjective(target, taker, null));
            var raider = Rats().Single(r => !before.Contains(r));

            SEntMan.System<MobStateSystem>().ChangeMobState(ward, MobState.Dead);
            Assert.That(board.Comp.Quests, Does.Contain(entry), "The quest stays taken.");
            Assert.That(entry.PlacedOn, Is.Null, "It waits for another voyage.");
            Assert.That(SEntMan.HasComponent<CFGOAPSiegeComponent>(raider), Is.False, "The raider is let go.");
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(ward), "The ward crumbles.");
        });
    }
}
