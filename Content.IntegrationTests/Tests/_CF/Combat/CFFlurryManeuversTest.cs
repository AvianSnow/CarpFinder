using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFFlurryManeuversTest : GameTest
{
    private static readonly Box2i Footprint = new(-2, -1, 4, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFlurryTestMonk
  components:
  - type: CFCombatant
    level: 4
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    npcRegenSeconds: 1.2
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFFlurryTestMonk
  id: CFFlurryTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _user;
    private EntityUid _foe;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFActionPoolComponent Pool => SEntMan.GetComponent<CFActionPoolComponent>(_user);
    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;
    private bool Pending => SEntMan.HasComponent<CFFlurryPendingComponent>(_user);
    private Entity<ActionComponent> ActionFor(string id) => Actions.GetActions(_user).Single(a =>
        SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id);
    private Entity<ActionComponent> Opening => ActionFor("CFActFlurryManeuvers");
    private Entity<ActionComponent> Second => Actions.GetActions(_user).Single(a =>
        SEntMan.TryGetComponent(a.Owner, out CFFlurryManeuversComponent? move) && move.Followup);

    private void Spawn()
    {
        _user = SEntMan.SpawnAttachedTo("CFFlurryTestMonk", _map.Local(0, 0));
        _foe = SEntMan.SpawnAttachedTo("CFFlurryTestEnemy", _map.Local(1, 0));
        var stats = SEntMan.GetComponent<CFAbilityScoreComponent>(_user);
        stats.AbilityModifiers[CFAbility.Strength] = 60;
        stats.AbilityModifiers[CFAbility.Dexterity] = 60;
        SEntMan.GetComponent<CFCombatantComponent>(_user).ProficiencyRanks["Athletics"] = CFProficiencyRank.Expert;
        SEntMan.System<CFActionPoolSystem>().Ensure(_user);
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        features.ApplyClassFeatures(_user, Server.ProtoMan.Index<CFClassPrototype>("Monk"), 4);
        features.ApplyFeat(_user, Server.ProtoMan.Index<CFFeatPrototype>("CFFlurryofManeuvers"));
    }

    private void Use(Entity<ActionComponent> action, byte mode, EntityUid target, bool legal = true)
    {
        SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = mode;
        var attempt = new ActionAttemptEvent(_user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        Assert.That(!attempt.Cancelled, Is.EqualTo(legal), $"Mode {mode}: {attempt.Reason}");
        // Direct execution deliberately bypasses attempt validation to exercise the server guard too.
        Actions.PerformAction(_user, action, new CFActivityTargetEvent { Target = target });
    }

    [Test]
    public async Task StrikeThenTripCanChangeTargetsButCannotRepeatOrUseAnotherStrike()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var other = SEntMan.SpawnAttachedTo("CFFlurryTestEnemy", _map.Local(-1, 0));
            var before = Pool.Stamina;
            Use(Opening, 1, _foe);
            Assert.That(Hp(_foe), Is.LessThan(5000));
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Pool.Flourished, Is.True);
            var followup = Second;
            Assert.That(followup.Owner, Is.EqualTo(ActionFor("CFActFlurryFollowupManeuverOnly").Owner));
            Use(Opening, 5, other, false);
            Use(followup, 1, other, false);
            Use(followup, 255, other, false);
            Assert.That(Pending, Is.True);
            Assert.That(Hp(other), Is.EqualTo(5000));
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
            Use(followup, 5, other);
            Assert.That(Conditions.IsProne(other), Is.True);
            Assert.That(Pending, Is.False);
            Assert.That(Actions.GetActions(_user).Any(a => a.Owner == followup.Owner), Is.False);
            Use(followup, 5, _foe, false);
            Assert.That(Conditions.IsProne(_foe), Is.False);
            Assert.That(Pool.Stamina, Is.EqualTo(before - Pool.StaminaPerAction));
            Assert.That(Pool.MapAttacks, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GrappleThenShoveUsesRealPullAndOnlyOneAction()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Pool.Stamina = Pool.StaminaPerAction;
            Use(Opening, 2, _foe);
            var pulling = SEntMan.System<PullingSystem>();
            Assert.That(pulling.GetPuller(_foe), Is.EqualTo(_user));
            Assert.That(Conditions.IsGrabbing(_user, _foe), Is.True);
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Pool.Stamina, Is.Zero);
            Use(Second, 4, _foe);
            Assert.That(Conditions.IsGrabbing(_user, _foe), Is.False);
            Assert.That(pulling.GetPuller(_foe), Is.Null);
            Assert.That(SEntMan.HasComponent<CFShoveStrideComponent>(_user), Is.True);
            Assert.That(Pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Pool.Stamina, Is.Zero);
            Assert.That(Hp(_foe), Is.EqualTo(5000));
        });
    }

    [Test]
    public async Task RefillAllowsAimingButDoesNotEraseTheSecondAttackPenalty()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Use(Opening, 5, _foe);
            Assert.That(Pool.MapAttacks, Is.EqualTo(1));
        });
        await Pair.RunSeconds(1.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pool.MapAttacks, Is.Zero);
            Assert.That(Pool.Flourished, Is.False);
            var before = Hp(_foe);
            Use(Second, 1, _foe);
            Assert.That(Hp(_foe), Is.LessThan(before));
            Assert.That(Pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Pool.Stamina, Is.EqualTo(CFActionPoolSystem.MaxStamina(Pool)));
            Assert.That(Pending, Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task NewFlourishOrSixSecondsClosesUnusedFollowup(bool anotherFlourish)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid followup = default;
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Use(Opening, 1, _foe);
            followup = Second.Owner;
        });
        await Pair.RunSeconds(anotherFlourish ? 1.6f : 6.2f);
        await Server.WaitAssertion(() =>
        {
            if (anotherFlourish)
            {
                Assert.That(Pending, Is.True);
                Actions.PerformAction(_user, ActionFor("CFActFlurry"), new CFActivityTargetEvent { Target = _foe });
                Assert.That(Pool.MapAttacks, Is.EqualTo(2));
            }
            Assert.That(Pending, Is.False);
            Assert.That(Actions.GetActions(_user).Any(a => a.Owner == followup), Is.False);
        });
    }

    [Test]
    public async Task RejectsMissingFlurryInvalidModesDistanceAndWallsBeforeSpending()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var far = SEntMan.SpawnAttachedTo("CFFlurryTestEnemy", _map.Local(3, 0));
            var before = Pool.Stamina;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(_user);
            options.Flurry = false;
            Use(Opening, 1, _foe, false);
            options.Flurry = true;
            Use(Opening, 0, _foe, false);
            Use(Opening, 6, _foe, false);
            Use(Opening, 1, far, false);
            SEntMan.GetComponent<CFCombatantComponent>(_user).NaturalReachFeet = 15;
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(2, 0));
            Use(Opening, 5, far, false);
            Assert.That(Pending || Pool.Flourished, Is.False);
            Assert.That(Pool.Stamina, Is.EqualTo(before));
            Assert.That(Pool.MapAttacks, Is.Zero);
        });
    }
}
