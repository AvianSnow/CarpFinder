using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.DecisionLog;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// Directives: a tree of tactical phases over the goals. The leaf that holds narrows and boosts the combat goals, and
/// never touches fleeing, healing or fire.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPDirectiveTree))]
public sealed class CFGOAPDirectiveTest : GameTest
{
    private const int TicksPerSecond = 30;
    private static readonly Box2i Footprint = new(-3, -2, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: goapDirectives
  id: CFTestHuntOnly
  root:
    id: HuntOnly
    goals: [ HuntTarget ]

- type: goapDirectives
  id: CFTestNoCombat
  root:
    id: NoCombat
    goals: []

- type: goapDirectives
  id: CFTestIdleFirst
  root:
    id: IdleFirst
    boost:
      Idle: 100

- type: entity
  parent: CFMobGiantRat
  id: CFDirectiveTestRat
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500

- type: entity
  parent: MobHuman
  id: CFDirectiveTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
";

    private CFDevMap _map = default!;

    private CFGOAPComponent Goap(EntityUid uid) => SEntMan.GetComponent<CFGOAPComponent>(uid);

    /// <summary>A rat beside a hero, with the directives given (none for null), after it has had a second to think.</summary>
    private async Task<EntityUid> RatBesideHero(string directives, int hp = 500)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid rat = default;
        await Server.WaitPost(() =>
        {
            rat = SEntMan.SpawnAttachedTo("CFDirectiveTestRat", _map.Local(0, 0));
            SEntMan.SpawnAttachedTo("CFDirectiveTestHero", _map.Local(1, 0));
            if (directives != null)
                Goap(rat).Directives = directives;

            SEntMan.GetComponent<CFCombatantComponent>(rat).CurrentHp = hp;
        });

        await Pair.RunTicksSync(TicksPerSecond);
        return rat;
    }

    [Test]
    public async Task ACreatureWithoutTheNewFieldsChoosesAsBefore()
    {
        var rat = await RatBesideHero(null);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Goap(rat).Goal, Is.EqualTo(new Robust.Shared.Prototypes.ProtoId<CFGOAPGoalPrototype>("KillTarget")));
            Assert.That(Goap(rat).Directive, Is.Null);
        });
    }

    [Test]
    public async Task ADirectiveNarrowsTheGoals()
    {
        var rat = await RatBesideHero("CFTestHuntOnly");
        await Server.WaitAssertion(() =>
        {
            Assert.That(CFGOAPSystem.Knows(Goap(rat), CFGOAPFact.TargetVisible), "It sees the hero.");
            Assert.That(Goap(rat).Goal?.Id, Is.Not.EqualTo("KillTarget"), "Only hunting is allowed.");
            Assert.That(Goap(rat).Directive, Is.EqualTo("HuntOnly"));
        });
    }

    [Test]
    public async Task ABoostRaisesAGoal()
    {
        var rat = await RatBesideHero("CFTestIdleFirst");
        await Server.WaitAssertion(() => Assert.That(Goap(rat).Goal?.Id, Is.EqualTo("Idle")));
    }

    [Test]
    public async Task FleeingIsNeverFiltered()
    {
        var rat = await RatBesideHero("CFTestNoCombat", hp: 1);
        await Server.WaitPost(() => Goap(rat).Profile = "Default");
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() => Assert.That(Goap(rat).Goal?.Id, Is.EqualTo("StayAlive")));
    }

    [Test]
    public async Task TheLogShowsTheDirective()
    {
        var rat = await RatBesideHero("CFTestHuntOnly");
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<CFGOAPDecisionLogSystem>().WatchAll();
            Assert.That(SEntMan.GetComponent<CFGOAPDecisionLogComponent>(rat).Entries.Exists(e => e.EndsWith("directive HuntOnly")));
        });
    }
}

/// <summary>The tree walk itself, as plain logic.</summary>
[TestFixture]
[TestOf(typeof(CFGOAPDirectiveTree))]
public sealed class CFGOAPDirectiveTreeTest
{
    private static CFGOAPDirective Leaf(string id, params CFGOAPCondition[] when)
    {
        return new CFGOAPDirective { Id = id, When = new List<CFGOAPCondition>(when) };
    }

    [Test]
    public void TheTreeTakesTheFirstChildThatHolds()
    {
        var root = Leaf("Root");
        root.Children.Add(Leaf("Hurt", new CFGOAPCondSelfBelow { Fraction = 0.5f }));
        root.Children.Add(Leaf("Seeing", new CFGOAPCondHasFact { Fact = CFGOAPFact.TargetVisible }));
        root.Children.Add(Leaf("Else"));

        var seeing = new CFGOAPBlackboard { Facts = (ulong) CFGOAPFact.TargetVisible, Health = 1f };
        Assert.That(CFGOAPDirectiveTree.Resolve(root, seeing)?.Id, Is.EqualTo("Seeing"));

        var hurt = seeing with { Health = 0.2f };
        Assert.That(CFGOAPDirectiveTree.Resolve(root, hurt)?.Id, Is.EqualTo("Hurt"), "The first that holds wins.");

        var calm = new CFGOAPBlackboard { Health = 1f };
        Assert.That(CFGOAPDirectiveTree.Resolve(root, calm)?.Id, Is.EqualTo("Else"));
    }

    [Test]
    public void ARootThatFailsGivesNothing()
    {
        var root = Leaf("Root", new CFGOAPCondOutnumbered { Ratio = 2f });
        Assert.That(CFGOAPDirectiveTree.Resolve(root, new CFGOAPBlackboard { Outnumbered = 1f }), Is.Null);
        Assert.That(CFGOAPDirectiveTree.Resolve(root, new CFGOAPBlackboard { Outnumbered = 3f })?.Id, Is.EqualTo("Root"));
    }
}
