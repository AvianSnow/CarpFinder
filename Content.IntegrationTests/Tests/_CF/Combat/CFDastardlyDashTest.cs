using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFActivitySystem))]
public sealed class CFDastardlyDashTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFDastardlyDashTestHero
  components:
  - type: CFCombatant
    level: 4
    speedFeet: 40
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    npcRegenSeconds: 60
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFDastardlyDashTestHero
  id: CFDastardlyDashTestEnemy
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
    private Vector2 _start;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFActionPoolComponent Pool => SEntMan.GetComponent<CFActionPoolComponent>(_user);
    private CFModeChoiceComponent Mode => SEntMan.GetComponent<CFModeChoiceComponent>(_action.Owner);
    private Vector2 Position(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetMapCoordinates(uid).Position;
    private float Travel => Vector2.Distance(_start, Position(_user));
    private int Hp => SEntMan.GetComponent<CFCombatantComponent>(_foe).CurrentHp;
    private bool Dashing => SEntMan.HasComponent<CFDastardlyDashComponent>(_user);

    private void SetupDash(bool trick = false, int distance = 3)
    {
        _user = SEntMan.SpawnAttachedTo("CFDastardlyDashTestHero", _map.Local(0, 0));
        _foe = SEntMan.SpawnAttachedTo("CFDastardlyDashTestEnemy", _map.Local(distance, 0));
        _start = Position(_user);
        var stats = SEntMan.GetComponent<CFAbilityScoreComponent>(_user);
        stats.AbilityModifiers[CFAbility.Strength] = 60;
        stats.AbilityModifiers[CFAbility.Dexterity] = 60;
        SEntMan.System<CFActionPoolSystem>().Ensure(_user);
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        if (trick)
            features.ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFDirtyTrick"));
        features.ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFDastardlyDash"));
        _action = Actions.GetActions(_user).Single(a => SEntMan.HasComponent<CFDastardlyDashActionComponent>(a));
        Mode.Chosen = trick ? (byte) 2 : (byte) 1;
    }

    private void Start(bool valid)
    {
        var attempt = new ActionAttemptEvent(_user, _foe);
        SEntMan.EventBus.RaiseLocalEvent(_action.Owner, ref attempt);
        Assert.That(!attempt.Cancelled, Is.EqualTo(valid), attempt.Reason);
        Actions.PerformAction(_user, _action, new CFActivityTargetEvent { Target = _foe });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OneManeuverDuringPhysicalTravelAndNoStrike(bool trick)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var paid = 0f;
        await Server.WaitAssertion(() =>
        {
            SetupDash(trick);
            Pool.MapAttacks = 1;
            paid = Pool.Stamina - Pool.StaminaPerAction;
            Start(true);
            Assert.That(Dashing, Is.True);
            Assert.That(Travel, Is.Zero);
            Assert.That(Pool.Flourished, Is.True);
            Assert.That(Pool.Stamina, Is.EqualTo(paid));
            Start(false);
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
            // Changing the next choice cannot change a dash already in progress.
            Mode.Chosen = trick ? (byte) 1 : (byte) 2;
        });
        await Pair.RunSeconds(0.06f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Travel, Is.Positive);
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Hp, Is.EqualTo(5000));
        });
        await Pair.RunSeconds(1.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Dashing, Is.False);
            Assert.That(Travel, Is.InRange(3.75f, 4.01f));
            var lane = Vector2.Normalize(Position(_foe) - _start);
            Assert.That(Vector2.Dot(Position(_user) - Position(_foe), lane), Is.Positive);
            Assert.That(Pool.Stamina, Is.EqualTo(paid));
            Assert.That(Pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Conditions.IsProne(_foe), Is.EqualTo(!trick));
            Assert.That(Conditions.Clumsy(_foe), Is.EqualTo(trick ? 1 : 0));
            // Trip itself can deal 1d6 on a critical success.
            Assert.That(Hp, Is.InRange(trick ? 5000 : 4994, 5000));
        });
    }

    [Test]
    public async Task RejectsInvalidChoiceUnaffordableDistanceAndBlockedLaneBeforePayment()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            SetupDash();
            var before = Pool.Stamina;
            Mode.Chosen = 2;
            Start(false);
            Mode.Chosen = 0;
            Start(false);
            Mode.Chosen = 1;
            Pool.Stamina = 0;
            Start(false);
            Pool.Stamina = before;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(_user);
            combat.SpeedFeet = 15;
            Start(false);
            combat.SpeedFeet = 40;
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 0));
            Start(false);
            Assert.That(Pool.Stamina, Is.EqualTo(before));
            Assert.That(Pool.Flourished || Dashing, Is.False);
            Assert.That(Pool.MapAttacks, Is.Zero);
        });
    }

    [TestCase("wall")]
    [TestCase("immobilized")]
    [TestCase("lost action")]
    public async Task InterruptionsBeforeReachPreventTheManeuver(string interruption)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            SetupDash(distance: 5);
            Start(true);
        });
        await Pair.RunSeconds(0.08f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Travel, Is.Positive);
            switch (interruption)
            {
                case "wall":
                    SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(3, 0));
                    break;
                case "immobilized":
                    Conditions.ApplyImmobilized(_user, 5f);
                    break;
                default:
                    Actions.RemoveAction(_action.Owner);
                    break;
            }
        });
        await Pair.RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Dashing, Is.False);
            Assert.That(Travel, Is.LessThan(3.75f));
            Assert.That(Pool.MapAttacks, Is.Zero);
            Assert.That(Pool.Flourished, Is.True);
            Assert.That(Hp, Is.EqualTo(5000));
        });
    }
}
