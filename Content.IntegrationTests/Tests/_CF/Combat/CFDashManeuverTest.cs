using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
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
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFDashManeuverTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFDashManeuverTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 60
      Dexterity: 60
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFDashManeuverTestHero
  id: CFDashManeuverTestEnemy
  components:
  - type: CFAbilityScore
    abilityModifiers:
      Dexterity: 0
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
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFDashManeuverTestHero" : "CFDashManeuverTestEnemy", _map.Local(x, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        return user;
    }

    private EntityUid Hold(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(user).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(user, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();
    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFFeatPrototype Cheaters => Server.ProtoMan.Index<CFFeatPrototype>("CFCheatersAlwaysProsper");

    private Entity<ActionComponent> GrantTrick(EntityUid user)
    {
        Combat(user).TrainedSkills.Add("Thievery");
        Features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFDirtyTrick"));
        return Actions.GetActions(user).Single(a =>
            SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActDirtyTrick");
    }

    private CFCombatOptionsComponent Options(EntityUid user) => SEntMan.GetComponent<CFCombatOptionsComponent>(user);

    private void Wield(EntityUid user, string id)
    {
        var weapon = Hold(user, id);
        var wield = SEntMan.GetComponent<WieldableComponent>(weapon);
        if (!wield.Wielded)
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield((weapon, wield), user), Is.True);
    }

    [Test]
    public async Task DashTripUsesWeaponReachAndMapWithoutGrantingTopple()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(2);
            Combat(user).TrainedSkills.Add("Athletics");
            Combat(foe).Size = CFSize.Large;
            Features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFToppleTheTitans"));
            Options(user).PanacheStyle = true;
            Options(user).PanacheManeuvers = true;
            var pool = Pool(user);
            pool.MapAttacks = 1;
            pool.Stamina = 0;
            Assert.That(Maneuvers.CanPrepareDashManeuver(user, foe, false, out var reach), Is.True);
            Assert.That(reach, Is.EqualTo(5));
            Assert.That(Maneuvers.TryDashManeuver(user, foe, false), Is.False);
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Wield(user, "CFHorsechopper");
            Assert.That(Maneuvers.CanPrepareDashManeuver(user, foe, false, out reach), Is.True);
            Assert.That(reach, Is.EqualTo(10));
            Assert.That(Maneuvers.TryDashManeuver(user, foe, false), Is.True);
            Assert.That(Conditions.IsProne(foe), Is.True);
            Assert.That(Options(user).Panache, Is.True);
            Assert.That(SEntMan.HasComponent<CFTopplePendingComponent>(user), Is.False);
            Assert.That(Maneuvers.CanDashManeuver(user, foe, false), Is.False);
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(pool.Stamina, Is.Zero);
        });
    }

    [Test]
    public async Task DirtyTrickRequiresTheAttachedActionAndRechecksTheHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var pool = Pool(user);
            var before = pool.Stamina;
            Assert.That(Maneuvers.TryDashManeuver(user, foe, true), Is.False);
            var trick = GrantTrick(user);
            Assert.That(Maneuvers.CanDashManeuver(user, foe, true), Is.True);
            Wield(user, "CFGreatsword");
            Assert.That(Hands.CountFreeHands(user), Is.Zero);
            Assert.That(Maneuvers.TryDashManeuver(user, foe, true), Is.False);
            Features.ApplyFeat(user, Cheaters);
            Assert.That(Maneuvers.CanDashManeuver(user, foe, true), Is.True);
            Actions.RemoveAction(trick.Owner);
            Assert.That(Maneuvers.TryDashManeuver(user, foe, true), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(Conditions.Clumsy(foe), Is.Zero);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DirtyTrickResolvesOnePrepaidAttackAndRewardsOnlyRascal(bool rascal)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            GrantTrick(user);
            if (rascal)
            {
                Features.ApplyFeat(user, Cheaters);
                Wield(user, "CFGreatsword");
            }

            Options(user).PanacheStyle = true;
            Options(user).RascalPanache = rascal;
            Options(user).PanacheManeuvers = !rascal;
            Options(foe).ReactiveStrike = true;
            var pool = Pool(user);
            pool.MapAttacks = 1;
            var before = pool.Stamina;
            Assert.That(Maneuvers.TryDashManeuver(user, foe, true), Is.True);
            Assert.That(CFReactions.CanSpend(Options(foe), CFReactions.Strike), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(Conditions.Clumsy(foe), Is.EqualTo(1));
            Assert.That(Options(user).Panache, Is.EqualTo(rascal));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task FailedCheckStillConsumesTheDashAttempt(bool dirtyTrick)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            if (dirtyTrick)
                GrantTrick(user);

            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(user);
            abilities.AbilityModifiers[dirtyTrick ? CFAbility.Dexterity : CFAbility.Strength] = -60;
            var before = Pool(user).Stamina;
            Assert.That(Maneuvers.TryDashManeuver(user, foe, dirtyTrick), Is.True);
            Assert.That(Pool(user).MapAttacks, Is.EqualTo(1));
            Assert.That(Pool(user).Stamina, Is.EqualTo(before));
            Assert.That(Conditions.IsProne(foe), Is.False);
            Assert.That(Conditions.Clumsy(foe), Is.Zero);
        });
    }

    [Test]
    public async Task DashRechecksLineOfEffectAndTargetSizeBeforeRolling()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(2);
            Wield(user, "CFHorsechopper");
            Combat(foe).Size = CFSize.Huge;
            Assert.That(Maneuvers.CanPrepareDashManeuver(user, foe, false, out _), Is.False);
            Combat(foe).Size = CFSize.Medium;
            Assert.That(Maneuvers.CanDashManeuver(user, foe, false), Is.True);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 0));
            Assert.That(Maneuvers.TryDashManeuver(user, foe, false), Is.False);
            Assert.That(Pool(user).MapAttacks, Is.Zero);
        });
    }
}
