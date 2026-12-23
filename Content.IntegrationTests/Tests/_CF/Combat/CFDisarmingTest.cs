using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFDisarmingTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFDisarmingTestHero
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
  parent: CFDisarmingTestHero
  id: CFDisarmingTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFActionPoolComponent Pool(EntityUid user) => SEntMan.GetComponent<CFActionPoolComponent>(user);
    private CFCombatantComponent Combat(EntityUid user) => SEntMan.GetComponent<CFCombatantComponent>(user);

    private EntityUid Actor(int x)
    {
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFDisarmingTestHero" : "CFDisarmingTestEnemy", _map.Local(x, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        return user;
    }

    private EntityUid Hold(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(user).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(user, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private Entity<ActionComponent> Grant(EntityUid user, string feat)
    {
        var data = Server.ProtoMan.Index<CFFeatPrototype>("CF" + feat);
        Assert.That(data.RequiresSkill?.Id, Is.EqualTo("Athletics"));
        Assert.That(data.RequiresRank, Is.EqualTo(CFProficiencyRank.Trained));
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, data);
        return Actions.GetActions(user).Single(a =>
            SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFAct" + feat);
    }

    private bool CanUse(EntityUid user, Entity<ActionComponent> action, EntityUid? target = null)
    {
        var attempt = new ActionAttemptEvent(user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        return !attempt.Cancelled;
    }

    [Test]
    public async Task StanceRequiresAnEmptyOffHandAndOnlyImprovesDisarm()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            Combat(user).TrainedSkills.Add("Athletics");
            Combat(foe).Size = CFSize.Huge;
            Hold(foe, "CFLongsword");
            var stance = Grant(user, "DisarmingStance");
            Assert.That(CanUse(user, stance), Is.False);
            var greatsword = Hold(user, "CFGreatsword");
            Assert.That(CanUse(user, stance), Is.False);
            Assert.That(Hands.TryDrop(user, greatsword, checkActionBlocker: false), Is.True);
            var sword = Hold(user, "CFRapier");
            Assert.That(CanUse(user, stance), Is.True);
            Assert.That(Maneuvers.CanDisarm(user, foe), Is.False);
            var dc = Conditions.DisarmDc(user);
            var reflex = Conditions.DefenseModifier(user, CFDefenseType.Reflex);
            var before = Pool(user).Stamina;
            Actions.PerformAction(user, stance, new CFActivityInstantEvent());
            Assert.That(Pool(user).Stamina, Is.EqualTo(before - Pool(user).StaminaPerAction));
            Assert.That(Maneuvers.CanDisarm(user, foe), Is.True);
            Assert.That(Maneuvers.CanUse(user, CFBasicAction.Maneuver, foe), Is.True);
            Assert.That(SEntMan.System<CFSizeSystem>().CanManeuver(user, foe), Is.False);
            Assert.That(Maneuvers.DisarmBonus(user, foe), Is.EqualTo(1));
            Assert.That(Conditions.DisarmDc(user), Is.EqualTo(dc + 2));
            Assert.That(Conditions.DefenseModifier(user, CFDefenseType.Reflex), Is.EqualTo(reflex));
            Assert.That(Maneuvers.TwistBonus(user), Is.EqualTo(1));
            SEntMan.System<CFBonusSystem>().AddPermanentBonus(user, CFBonusStat.AttackRoll,
                CFBonusType.Circumstance, 2, source: "test");
            Assert.That(Maneuvers.TwistBonus(user), Is.Zero);
            Hold(user, "CFHoodedLantern");
            Assert.That(Hands.IsHolding(user, sword), Is.True);
            Assert.That(SEntMan.System<CFStanceSystem>().Current(user), Is.Null);
            Assert.That(Maneuvers.CanDisarm(user, foe), Is.False);
            Assert.That(Conditions.DisarmDc(user), Is.EqualTo(dc));
        });
    }

    [Test]
    public async Task TrainedDisarmAndPressCannotSpendOnInvalidTargets()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var far = Actor(4);
            Hold(foe, "CFLongsword");
            Hold(far, "CFLongsword");
            Hold(user, "CFLongsword");
            var pool = Pool(user);
            var before = pool.Stamina;
            Assert.That(Maneuvers.TryDisarm(user, foe), Is.False);
            Combat(user).TrainedSkills.Add("Athletics");
            Assert.That(Maneuvers.CanDisarm(user, foe), Is.True);
            Assert.That(Maneuvers.TryDisarm(user, far), Is.False);
            var twist = Grant(user, "DisarmingTwist");
            Assert.That(CanUse(user, twist, foe), Is.False);
            pool.MapAttacks = 1;
            Assert.That(CanUse(user, twist, far), Is.False);
            Assert.That(CanUse(user, twist, foe), Is.True);
            Hold(user, "CFHoodedLantern");
            Assert.That(CanUse(user, twist, foe), Is.False);
            Actions.PerformAction(user, twist, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task TwistUsesOneStrikeWithoutASecondCheckOrCost()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            Combat(user).TrainedSkills.Add("Athletics");
            var item = Hold(foe, "CFLongsword");
            Hold(user, "CFLongsword");
            var twist = Grant(user, "DisarmingTwist");
            var pool = Pool(user);
            pool.MapAttacks = 1;
            var before = pool.Stamina;
            Assert.That(CanUse(user, twist, foe), Is.True);
            Actions.PerformAction(user, twist, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
            Assert.That(Combat(foe).CurrentHp, Is.LessThan(5000));
            Assert.That(!Hands.IsHolding(foe, item) || Conditions.GripPenalty(foe, item) == -2, Is.True);
        });
    }

    [Test]
    public async Task LooseGripPersistsUntilRegripOrReleaseAndPressFailureEndsAtRefill()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, foe = default, item = default;
        await Server.WaitAssertion(() =>
        {
            user = Actor(0);
            foe = Actor(1);
            item = Hold(foe, "CFLongsword");
            Maneuvers.ResolveTwist(user, foe, item, CFDegree.Success);
        });
        await Pair.RunSeconds(6.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.GripPenalty(foe, item), Is.EqualTo(-2));
            Assert.That(Maneuvers.DisarmBonus(user, foe), Is.EqualTo(2));
            var before = Pool(foe).Stamina;
            Assert.That(Maneuvers.TryRegrip(foe, item), Is.True);
            Assert.That(Maneuvers.TryRegrip(foe, item), Is.False);
            Assert.That(Pool(foe).Stamina, Is.EqualTo(before - Pool(foe).StaminaPerAction));
            Assert.That(Maneuvers.DisarmBonus(user, foe), Is.Zero);
            Maneuvers.ResolveTwist(user, foe, item, CFDegree.Success);
            Maneuvers.ResolveTwist(user, foe, item, CFDegree.CriticalSuccess);
            Assert.That(Hands.IsHolding(foe, item), Is.False);
            Assert.That(Conditions.GripPenalty(foe, item), Is.Zero);
            Maneuvers.ResolveTwist(user, foe, null, CFDegree.CriticalFailure);
            Assert.That(Conditions.IsOffGuardTo(foe, user), Is.False);
            Maneuvers.ResolveTwist(user, foe, null, CFDegree.Failure);
            Assert.That(Conditions.IsOffGuardTo(foe, user), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(user, new CFTurnRefilledEvent());
            Assert.That(Conditions.IsOffGuardTo(foe, user), Is.False);
        });
    }
}
