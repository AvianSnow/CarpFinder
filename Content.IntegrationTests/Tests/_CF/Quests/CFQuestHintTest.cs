using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Quests;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Quests;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>What Seek says about a company's next quest thing.</summary>
[TestFixture]
[TestOf(typeof(CFQuestHintSystem))]
public sealed class CFQuestHintTest : GameTest
{
    private static readonly Box2i Footprint = new(-3, -3, 3, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestHintTestHuman
  components:
  - type: CFPlayerCharacter
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience

- type: quest
  id: QuestHintTestMystery
  kind: Mystery
  name: cf-quest-thief-in-hold
  description: cf-quest-thief-in-hold-desc
  adventure: MeadowWarren
  level: 1
  reward: 100
  objectives:
  - name: cf-quest-obj-clues
    target: CFQuestClue
    amount: 1
  - name: cf-quest-obj-stash
    target: CFQuestCulpritStash
    afterPrevious: true
";

    private CFDevMap _map = default!;

    private CFQuestBoardSystem Board => SEntMan.System<CFQuestBoardSystem>();

    private CFQuestHintSystem Hints => SEntMan.System<CFQuestHintSystem>();

    private CFQuestRouteSystem Route => SEntMan.System<CFQuestRouteSystem>();

    private EntityUid Human()
    {
        return SEntMan.SpawnAttachedTo("CFQuestHintTestHuman", _map.Local(0, 0));
    }

    /// <summary>A board with the test mystery taken by <paramref name="taker"/>.</summary>
    private (EntityUid Board, CFQuestEntry Entry) Taken(EntityUid taker)
    {
        var uid = SEntMan.SpawnAttachedTo("CFQuestBoard", _map.Local(-2, -2));
        var board = new Entity<CFQuestBoardComponent>(uid, SEntMan.GetComponent<CFQuestBoardComponent>(uid));
        board.Comp.Pool = new() { "QuestHintTestMystery" };
        board.Comp.Posted = 1;
        board.Comp.Quests.Clear();
        Board.Fill(board);
        var entry = board.Comp.Quests[0];
        Assert.That(Board.TryTake(board, taker, entry.Id));
        while (entry.Done.Count < 2)
        {
            entry.Done.Add(0);
        }

        return (uid, entry);
    }

    private EntityUid Thing((EntityUid Board, CFQuestEntry Entry) quest, EntityCoordinates at, int objective = 0)
    {
        var uid = SEntMan.SpawnAttachedTo(objective == 0 ? "CFQuestClue" : "CFQuestCulpritStash", at);
        var target = SEntMan.EnsureComponent<CFQuestTargetComponent>(uid);
        target.Board = quest.Board;
        target.EntryId = quest.Entry.Id;
        target.Objective = objective;
        var hint = SEntMan.EnsureComponent<CFQuestHintComponent>(uid);
        hint.Board = quest.Board;
        hint.EntryId = quest.Entry.Id;
        return uid;
    }

    /// <summary>A place between <paramref name="near"/> and <paramref name="far"/> steps' walk from the middle.</summary>
    private EntityCoordinates Away(int near, int far)
    {
        return Board.Spots(_map.Local(0, 0), 1, new HashSet<Vector2i>(), near, far)[0];
    }

    private CFQuestHint Ask(EntityUid seeker, CFDegree degree)
    {
        return Hints.Answer(seeker, SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(0, 0)), degree);
    }

    private async Task Run(Action test)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() => test());
    }

    [Test]
    public async Task ASuccessLeavesAShortTrail()
    {
        await Run(() =>
        {
            var seeker = Human();
            var thing = Thing(Taken(seeker), Away(10, 12));
            var hint = Ask(seeker, CFDegree.Success);
            Assert.That(hint, Is.Not.Null);
            Assert.That(hint.Target, Is.EqualTo(thing));
            Assert.That(hint.Trail, Has.Count.EqualTo(6));
            var goal = new List<EntityCoordinates> { SEntMan.GetComponent<TransformComponent>(thing).Coordinates };
            var last = int.MaxValue;
            foreach (var step in hint.Trail)
            {
                var left = Route.Find(Route.ToCoordinates(step), goal, 100, out _)!.Count;
                Assert.That(left, Is.LessThan(last));
                last = left;
            }
        });
    }

    [Test]
    public async Task ACriticalSuccessLeavesALongerOne()
    {
        await Run(() =>
        {
            var seeker = Human();
            Thing(Taken(seeker), Away(20, 24));
            Assert.That(Ask(seeker, CFDegree.CriticalSuccess).Trail, Has.Count.EqualTo(15));
        });
    }

    [Test]
    public async Task AFailureSaysADirection()
    {
        await Run(() =>
        {
            var seeker = Human();
            var thing = Thing(Taken(seeker), Away(10, 12));
            var hint = Ask(seeker, CFDegree.Failure);
            Assert.That(hint.Trail, Is.Empty);
            var where = Route.Where(Route.Step(_map.Local(0, 0))!.Value,
                Route.Step(SEntMan.GetComponent<TransformComponent>(thing).Coordinates)!.Value);
            Assert.That(hint.Line, Does.Contain(where));
        });
    }

    [Test]
    public async Task ACloseThingGlints()
    {
        await Run(() =>
        {
            var seeker = Human();
            Thing(Taken(seeker), _map.Local(2, 0));
            var hint = Ask(seeker, CFDegree.Success);
            Assert.That(hint.Glint, Is.True);
            Assert.That(hint.Trail, Is.Empty);
        });
    }

    [Test]
    public async Task AStashNotOpenIsNoTarget()
    {
        await Run(() =>
        {
            var seeker = Human();
            var quest = Taken(seeker);
            var stash = Thing(quest, _map.Local(1, 0), 1);
            var clue = Thing(quest, Away(10, 12));
            Assert.That(Ask(seeker, CFDegree.Success).Target, Is.EqualTo(clue));
            quest.Entry.Done[0] = 1;
            SEntMan.GetComponent<CFQuestTargetComponent>(clue).Used = true;
            Assert.That(Ask(seeker, CFDegree.Success).Target, Is.EqualTo(stash));
        });
    }

    [Test]
    public async Task EachCompanyFollowsItsOwnQuest()
    {
        await Run(() =>
        {
            var first = Human();
            var second = Human();
            var stranger = Human();
            var mine = Thing(Taken(first), Away(8, 9));
            var theirs = Thing(Taken(second), Away(12, 13));
            Assert.That(Ask(first, CFDegree.Success).Target, Is.EqualTo(mine));
            Assert.That(Ask(second, CFDegree.Success).Target, Is.EqualTo(theirs));
            Assert.That(Ask(stranger, CFDegree.Success), Is.Null);
        });
    }

    [Test]
    public async Task ACompanionsSeekSaysNothing()
    {
        await Run(() =>
        {
            var seeker = Human();
            var handler = Human();
            Thing(Taken(seeker), Away(10, 12));
            var stealth = SEntMan.System<CFStealthSystem>();
            var spot = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(0, 0));
            Assert.That(stealth.TrySeek(seeker, spot, handler), Is.True);
            Assert.That(SEntMan.HasComponent<CFQuestHintedComponent>(seeker), Is.False);
            Assert.That(stealth.TrySeek(seeker, spot), Is.True);
            Assert.That(SEntMan.HasComponent<CFQuestHintedComponent>(seeker), Is.True);
        });
    }

    [Test]
    public async Task NoRouteStillSaysADirection()
    {
        await Run(() =>
        {
            var seeker = Human();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x != 0 || y != 0)
                        SEntMan.SpawnAttachedTo("WallSolid", _map.Local(2 + x, y));
                }
            }

            Thing(Taken(seeker), _map.Local(2, 0));
            var hint = Ask(seeker, CFDegree.Success);
            Assert.That(hint.Trail, Is.Empty);
            Assert.That(hint.Glint, Is.False);
            Assert.That(hint.Line, Is.Not.Null);
        });
    }

    [Test]
    public async Task TheSameResultHoldsForTenSeconds()
    {
        await Run(() =>
        {
            var seeker = Human();
            Thing(Taken(seeker), Away(10, 12));
            var spot = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(0, 0));
            var seek = new CFSeekEvent(seeker, spot);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref seek);
            var first = SEntMan.GetComponent<CFQuestHintedComponent>(seeker);
            var (degree, until) = (first.Degree, first.Until);
            for (var i = 0; i < 20; i++)
            {
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref seek);
                Assert.That((first.Degree, first.Until), Is.EqualTo((degree, until)));
            }
        });
    }
}

/// <summary>The footprints and glint a client draws.</summary>
[TestFixture]
public sealed class CFQuestHintDrawTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private int Drawn(string prototype)
    {
        var count = 0;
        var query = CEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                count++;
        }

        return count;
    }

    [Test]
    public async Task TheClientDrawsTheTrail()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-3, -3, 3, 3));
        await Pair.RunTicksSync(30);
        await Server.WaitPost(() =>
        {
            var points = new List<NetCoordinates>();
            for (var x = 0; x < 4; x++)
            {
                points.Add(SEntMan.GetNetCoordinates(map.Local(x, 0)));
            }

            var session = Server.PlayerMan.GetSessionById(Pair.Player!.UserId);
            SEntMan.EntityNetManager.SendSystemNetworkMessage(new CFQuestFootprintsEvent(points), session.Channel);
            SEntMan.EntityNetManager.SendSystemNetworkMessage(new CFQuestGlintEvent(points[3]), session.Channel);
        });
        await Pair.RunTicksSync(30);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn("CFQuestFootprintLeft"), Is.EqualTo(4));
            Assert.That(Drawn("CFQuestFootprintRight"), Is.EqualTo(4));
            Assert.That(Drawn("CFQuestGlint"), Is.EqualTo(1));

            // The art points north, and this trail runs east.
            var query = CEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID.StartsWith("CFQuestFootprint") == true)
                    Assert.That(xform.LocalRotation.Theta, Is.EqualTo(-Math.PI / 2).Within(0.01));
            }
        });

        await Pair.RunTicksSync(61 * 30);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn("CFQuestFootprintLeft"), Is.Zero);
            Assert.That(Drawn("CFQuestFootprintRight"), Is.Zero);
            Assert.That(Drawn("CFQuestGlint"), Is.Zero);
        });
    }
}
