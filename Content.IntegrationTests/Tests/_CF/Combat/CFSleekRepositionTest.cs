using System.Linq;
using System.Numerics;
using Content.Server.CF.Actions;
using Content.Shared.CF.Checks;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFSleekRepositionSystem))]
public sealed class CFSleekRepositionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSleekRepositionTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
      Dexterity: 40
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFSleekRepositionTestHero
  id: CFSleekRepositionTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFActionPoolComponent Pool(EntityUid user) => SEntMan.GetComponent<CFActionPoolComponent>(user);
    private CFCombatantComponent Combat(EntityUid user) => SEntMan.GetComponent<CFCombatantComponent>(user);

    private EntityUid Actor(int x)
    {
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFSleekRepositionTestHero" : "CFSleekRepositionTestEnemy", _map.Local(x, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        return user;
    }

    private EntityUid Hold(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(user).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(user, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private Entity<ActionComponent> Grant(EntityUid user)
    {
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFSleekReposition"));
        return Actions.GetActions(user).Single(a =>
            SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActSleekReposition");
    }

    private bool CanUse(EntityUid user, Entity<ActionComponent> action, EntityUid? target = null)
    {
        var attempt = new ActionAttemptEvent(user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        return !attempt.Cancelled;
    }

    private CFSleekRepositionSystem Sleek => SEntMan.System<CFSleekRepositionSystem>();
    private Vector2 Position(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);

    private EntityUid Polearm(EntityUid user)
    {
        var weapon = Hold(user, "CFGlaive");
        var wield = SEntMan.GetComponent<WieldableComponent>(weapon);
        Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((weapon, wield), user), Is.True);
        return weapon;
    }

    private Entity<ActionComponent> Placement(EntityUid user) =>
        Actions.GetActions(user).Single(a => SEntMan.HasComponent<CFSleekDestinationComponent>(a));

    [Test]
    public async Task PressRequiresEligibleWeaponAndCostsOneAttackEvenOnLargerFoe()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var source = Grant(user);
            var pool = Pool(user);
            pool.MapAttacks = 1;
            Assert.That(CanUse(user, source, foe), Is.False);
            var sword = Hold(user, "CFLongsword");
            Assert.That(CanUse(user, source, foe), Is.False);
            Assert.That(Hands.TryDrop(user, sword, checkActionBlocker: false), Is.True);
            Hold(user, "CFRapier");
            Combat(foe).Size = CFSize.Large;
            pool.MapAttacks = 0;
            var before = pool.Stamina;
            Assert.That(CanUse(user, source, foe), Is.False);
            Actions.PerformAction(user, source, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before));
            pool.MapAttacks = 1;
            Assert.That(CanUse(user, source, foe), Is.True);
            Actions.PerformAction(user, source, new CFActivityTargetEvent { Target = foe });
            Assert.That(Combat(foe).CurrentHp, Is.LessThan(5000));
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<CFSleekOfferComponent>(user), Is.False);
        });
    }

    [TestCase(CFDegree.Success, 1f)]
    [TestCase(CFDegree.CriticalSuccess, 2f)]
    public async Task PolearmOffersOneFreeMoveWithinReach(CFDegree degree, float tiles)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(2);
            var source = Grant(user);
            var weapon = Polearm(user);
            var pool = Pool(user);
            pool.MapAttacks = 1;
            pool.Stamina = CFActionPoolSystem.MaxStamina(pool);
            Assert.That(CanUse(user, source, foe), Is.True);
            var before = pool.Stamina;
            var start = Position(foe);
            Sleek.Resolve(user, foe, weapon, source.Owner, degree);
            var place = Placement(user);
            Actions.PerformAction(user, place, new CFSleekDestinationEvent { Target = _map.Local(4, 0) });
            Assert.That(Position(foe), Is.EqualTo(start), "A destination outside weapon reach is invalid.");
            Actions.PerformAction(user, place, new CFSleekDestinationEvent { Target = _map.Local(0, 1) });
            var end = Position(foe);
            Assert.That(Vector2.Distance(start, end), Is.EqualTo(tiles).Within(0.01f));
            Actions.PerformAction(user, place, new CFSleekDestinationEvent { Target = _map.Local(2, 0) });
            Assert.That(Position(foe), Is.EqualTo(end));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(pool.Stamina, Is.EqualTo(before));
        });
    }

    [Test]
    public async Task FinesseNeedsFreeHandAndCannotMoveThroughWallOrAfterTurn()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var source = Grant(user);
            var weapon = Hold(user, "CFRapier");
            var lantern = Hold(user, "CFHoodedLantern");
            Sleek.Resolve(user, foe, weapon, source.Owner, CFDegree.Success);
            Assert.That(SEntMan.HasComponent<CFSleekOfferComponent>(user), Is.False);
            Assert.That(Hands.TryDrop(user, lantern, checkActionBlocker: false), Is.True);
            var start = Position(foe);
            Sleek.Resolve(user, foe, weapon, source.Owner, CFDegree.CriticalSuccess);
            var place = Placement(user);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(0, 1));
            Actions.PerformAction(user, place, new CFSleekDestinationEvent { Target = _map.Local(0, 1) });
            Assert.That(Position(foe), Is.EqualTo(start));
            Assert.That(SEntMan.GetComponent<CFSleekOfferComponent>(user).Feet, Is.EqualTo(10));
            SEntMan.EventBus.RaiseLocalEvent(user, new CFTurnRefilledEvent());
            Assert.That(SEntMan.HasComponent<CFSleekOfferComponent>(user), Is.False);
            Assert.That(Actions.GetActions(user).Any(a => a.Owner == place.Owner), Is.False);
        });
    }

    [Test]
    public async Task OrdinaryFailureLeavesFoeOffGuardToEveryoneUntilAttackerTurnEnds()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var other = Actor(3);
            var source = Grant(user);
            var weapon = Hold(user, "CFRapier");
            Sleek.Resolve(user, foe, weapon, source.Owner, CFDegree.CriticalFailure);
            Assert.That(Conditions.IsOffGuardTo(foe, other), Is.False);
            Sleek.Resolve(user, foe, weapon, source.Owner, CFDegree.Failure);
            Assert.That(Conditions.IsOffGuardTo(foe, other), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(foe, new CFTurnRefilledEvent());
            Assert.That(Conditions.IsOffGuardTo(foe, other), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(user, new CFTurnRefilledEvent());
            Assert.That(Conditions.IsOffGuardTo(foe, other), Is.False);
        });
    }
}
