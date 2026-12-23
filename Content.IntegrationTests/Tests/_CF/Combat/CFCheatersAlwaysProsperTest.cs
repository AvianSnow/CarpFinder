using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFCheatersAlwaysProsperTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFCheatersAlwaysProsperTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 10
      Dexterity: 60
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFCheatersAlwaysProsperTestHero
  id: CFCheatersAlwaysProsperTestEnemy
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
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFCheatersAlwaysProsperTestHero" : "CFCheatersAlwaysProsperTestEnemy", _map.Local(x, 0));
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

    private bool CanUse(EntityUid user, Entity<ActionComponent> action, EntityUid? target = null)
    {
        var attempt = new ActionAttemptEvent(user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        return !attempt.Cancelled;
    }

    [Test]
    public async Task WieldedMeleeWeaponAllowsOneThieveryAttackWithBothHandsFull()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            var trick = GrantTrick(user);
            Features.ApplyFeat(user, Cheaters);
            var sword = Hold(user, "CFGreatsword");
            var wield = SEntMan.GetComponent<WieldableComponent>(sword);
            if (!wield.Wielded)
            {
                Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.Null);
                Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield((sword, wield), user), Is.True);
            }

            Assert.That(Hands.CountFreeHands(user), Is.Zero);
            Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.EqualTo(sword));
            var pool = Pool(user);
            pool.Stamina = CFActionPoolSystem.MaxStamina(pool);
            var before = pool.Stamina;
            var hp = Combat(foe).CurrentHp;
            Assert.That(CanUse(user, trick, foe), Is.True);
            Actions.PerformAction(user, trick, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Conditions.Clumsy(foe), Is.EqualTo(1));
            Assert.That(Combat(foe).CurrentHp, Is.EqualTo(hp));
            Assert.That(Hands.IsHolding(user, sword), Is.True);
        });
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task OnlyAnOptedInWeaponWithTheFeatCancelsCriticalFailure(bool feat, bool optedIn)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(1);
            GrantTrick(user);
            if (feat)
                Features.ApplyFeat(user, Cheaters);
            var sword = Hold(user, "CFLongsword");
            var condition = Conditions.Ensure(user);
            if (optedIn)
                condition.DropOnManeuverFailure = sword;
            Conditions.DirtyTrick(user, foe, CFDegree.Failure);
            Assert.That(Hands.IsHolding(user, sword), Is.True);
            Assert.That(Conditions.IsProne(user), Is.False);
            Conditions.DirtyTrick(user, foe, CFDegree.CriticalFailure);
            var dropped = feat && optedIn;
            Assert.That(Hands.IsHolding(user, sword), Is.EqualTo(!dropped));
            Assert.That(Conditions.IsProne(user), Is.EqualTo(!dropped));
            Assert.That(Conditions.Clumsy(foe), Is.Zero);
            if (dropped)
                Assert.That(condition.DropOnManeuverFailure, Is.Null);
        });
    }

    [Test]
    public async Task DailyFeatRejectsBowsAndRetiresWithoutRemovingDirtyTrick()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var trick = GrantTrick(user);
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(user);
            Assert.That(CFCharacterFeatureSystem.CanPrepareFeat(Cheaters), Is.True);
            Features.SetDailyFeat(user, xp, Cheaters);
            var bow = Hold(user, "CFShortbow");
            Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.Null);
            Assert.That(Hands.TryDrop(user, bow, checkActionBlocker: false), Is.True);
            var sword = Hold(user, "CFLongsword");
            Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.EqualTo(sword));
            Features.SetDailyFeat(user, xp, null);
            Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.Null);
            Assert.That(Actions.GetActions(user).Any(a => a.Owner == trick.Owner), Is.True);
            Features.SetDailyFeat(user, xp, Cheaters);
            Assert.That(Maneuvers.DirtyTrickWeapon(user), Is.EqualTo(sword));
        });
    }
}
