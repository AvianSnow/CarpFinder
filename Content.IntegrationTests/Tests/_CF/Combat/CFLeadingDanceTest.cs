using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFLeadingDanceSystem))]
public sealed partial class CFLeadingDanceTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLeadingDanceTestHero
  components:
  - type: CFCombatant
    level: 4
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFLeadingDanceTestHero
  id: CFLeadingDanceTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _user;
    private EntityUid _foe;
    private Entity<ActionComponent> _action;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFCombatOptionsComponent Options => SEntMan.GetComponent<CFCombatOptionsComponent>(_user);
    private CFActionPoolComponent Pool => SEntMan.GetComponent<CFActionPoolComponent>(_user);
    private bool Temporary => SEntMan.HasComponent<CFTemporaryPanacheComponent>(_user);
    private CFLeadingDanceOfferComponent Offer => SEntMan.GetComponent<CFLeadingDanceOfferComponent>(_user);

    private void Spawn()
    {
        _user = SEntMan.SpawnAttachedTo("CFLeadingDanceTestHero", _map.Local(0, 0));
        _foe = SEntMan.SpawnAttachedTo("CFLeadingDanceTestEnemy", _map.Local(1, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(_user);
        Options.PanacheStyle = true;
        SEntMan.GetComponent<CFCombatantComponent>(_user).TrainedSkills.Add("Performance");
        SEntMan.GetComponent<CFAbilityScoreComponent>(_user).AbilityModifiers[CFAbility.Charisma] = 60;
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFLeadingDance"));
        _action = Actions.GetActions(_user).Single(a => SEntMan.HasComponent<CFLeadingDanceComponent>(a.Owner));
    }

    private void Resolve(CFDegree degree)
        => SEntMan.System<CFLeadingDanceSystem>().ResolveDance(_user, _foe, _action.Owner, degree);

    private bool CanDance(EntityUid target)
    {
        var attempt = new ActionAttemptEvent(_user, target);
        SEntMan.EventBus.RaiseLocalEvent(_action.Owner, ref attempt);
        return !attempt.Cancelled;
    }

    [Test]
    public async Task OnlyAnAdjacentEnemyAllowsOnePaidPerformanceCheckWithoutMap()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var distant = SEntMan.SpawnAttachedTo("CFLeadingDanceTestEnemy", _map.Local(4, 0));
            var ally = SEntMan.SpawnAttachedTo("CFLeadingDanceTestHero", _map.Local(-1, 0));
            var before = Pool.Stamina;
            Pool.MapAttacks = 2;
            Assert.That(CanDance(_user), Is.False);
            Assert.That(CanDance(ally), Is.False);
            Assert.That(CanDance(distant), Is.False);
            Actions.PerformAction(_user, _action, new CFActivityTargetEvent { Target = distant });
            Assert.That(Pool.Stamina, Is.EqualTo(before));
            Assert.That(Options.Panache, Is.False);
            Conditions.Ensure(_user).Immobilized = true;
            Assert.That(CanDance(_foe), Is.False);
            Conditions.Ensure(_user).Immobilized = false;
            Assert.That(CanDance(_foe), Is.True);
            Actions.PerformAction(_user, _action, new CFActivityTargetEvent { Target = _foe });
            Assert.That(Pool.Stamina, Is.EqualTo(before - Pool.StaminaPerAction));
            Assert.That(Pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Options.Panache, Is.True);
            Assert.That(Temporary, Is.False);
            Assert.That(Offer.Paired, Is.True);
            Assert.That(Offer.Feet, Is.AnyOf(5, 10));
        });
    }

    [Test]
    public async Task NewResultsReplaceThePreviousOfferAndCriticalFailureStaysPut()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var transform = SEntMan.System<SharedTransformSystem>();
            var start = transform.GetMapCoordinates(_user);
            Resolve(CFDegree.Success);
            Assert.That(Offer.Feet, Is.EqualTo(5));
            Resolve(CFDegree.CriticalSuccess);
            Assert.That(Offer.Feet, Is.EqualTo(10));
            Assert.That(Actions.GetActions(_user).Count(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActLeadingDanceDestination"), Is.EqualTo(1));
            Resolve(CFDegree.Failure);
            Assert.That(Offer.Paired, Is.False);
            Assert.That(Offer.Feet, Is.EqualTo(5));
            Assert.That(Temporary, Is.False, "Failure cannot shorten lasting panache.");
            Options.Panache = false;
            Resolve(CFDegree.CriticalFailure);
            Assert.That(Conditions.IsProne(_user), Is.True);
            Assert.That(transform.GetMapCoordinates(_user), Is.EqualTo(start));
            Assert.That(Options.Panache, Is.False);
            Assert.That(SEntMan.HasComponent<CFLeadingDanceOfferComponent>(_user), Is.False);
        });
    }

    [Test]
    public async Task ImmuneFoeBlocksPairedMovementButNotBravado()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            SEntMan.EnsureComponent<CFConditionImmunityComponent>(_foe).Traits.Add("Move");
            Resolve(CFDegree.Success);
            Assert.That(Options.Panache, Is.True);
            Assert.That(Temporary, Is.False);
            Assert.That(SEntMan.HasComponent<CFLeadingDanceOfferComponent>(_user), Is.False);
        });
    }

    [Test]
    public async Task FailurePanacheLastsOneRoundAcrossRefillsAndCanBeRefreshed()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Resolve(CFDegree.Failure);
            Assert.That(Options.Panache && Temporary, Is.True);
            SEntMan.EventBus.RaiseLocalEvent(_user, new CFTurnRefilledEvent());
            Assert.That(Options.Panache, Is.True);
        });
        await Pair.RunSeconds(2f);
        await Server.WaitAssertion(() => Conditions.Bravado(_user, CFDegree.Failure));
        await Pair.RunSeconds(4.3f);
        await Server.WaitAssertion(() => Assert.That(Options.Panache && Temporary, Is.True));
        await Pair.RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Options.Panache, Is.False);
            Assert.That(Temporary, Is.False);
        });
    }

    [TestCase("skill")]
    [TestCase("reaction")]
    [TestCase("finisher")]
    public async Task TemporaryGrantNeverExpiresAReplacement(string replacement)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Conditions.Bravado(_user, CFDegree.Failure);
            Assert.That(Temporary, Is.True);
            if (replacement == "reaction")
            {
                SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFCharmedLife"));
                var total = 14;
                var result = SEntMan.System<CFReactionSystem>().AnswerSave(
                    _user, CFDefenseType.Will, 10, 4, 15, ref total, CFDegree.Failure);
                Assert.That(result, Is.EqualTo(CFDegree.Success));
            }
            else
            {
                if (replacement == "finisher")
                {
                    SEntMan.System<CFActivitySystem>().Finisher(_user, _foe);
                    Assert.That(Options.Panache, Is.False);
                }

                Conditions.GainPanache(_user);
            }

            Assert.That(Options.Panache, Is.True);
            Assert.That(Temporary, Is.False);
        });
    }
}
