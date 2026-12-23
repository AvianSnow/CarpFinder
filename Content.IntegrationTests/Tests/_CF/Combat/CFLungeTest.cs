using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFLungeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLungeTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
      Dexterity: 0
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFLungeTestHero
  id: CFLungeTestEnemy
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
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFLungeTestHero" : "CFLungeTestEnemy", _map.Local(x, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        return user;
    }

    private EntityUid Hold(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(user).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(user, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private Entity<ActionComponent> Grant(EntityUid user, byte mode)
    {
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFLunge"));
        var action = Actions.GetActions(user).Single(a =>
            SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActLunge");
        SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = mode;
        return action;
    }

    private bool CanUse(EntityUid user, Entity<ActionComponent> action, EntityUid? target = null)
    {
        var attempt = new ActionAttemptEvent(user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        return !attempt.Cancelled;
    }


    [TestCase("CFLongsword", 1, 2)]
    [TestCase("CFGreatclub", 2, 2)]
    [TestCase("CFOrcKnuckleDagger", 3, 2)]
    [TestCase("CFHorsechopper", 4, 3)]
    public async Task OneWeaponAttackWithExtendedReach(string weapon, int mode, int distance)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(distance);
            var action = Grant(user, (byte) mode);
            var item = Hold(user, weapon);
            if (SEntMan.GetComponent<CFWeaponComponent>(item).Hands == CFWeaponHands.Two)
            {
                var wield = SEntMan.GetComponent<WieldableComponent>(item);
                Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((item, wield), user), Is.True);
            }

            var targetWeapon = Hold(foe, "CFLongsword");
            var pool = Pool(user);
            pool.Stamina = CFActionPoolSystem.MaxStamina(pool);
            if (mode == 3)
                Assert.That(CanUse(user, action, foe), Is.False);
            Combat(user).TrainedSkills.Add("Athletics");
            var reach = SEntMan.System<CFWeaponSystem>().ReachFeet(item);
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(user, foe, reach), Is.False);
            Assert.That(CanUse(user, action, foe), Is.True);
            var before = pool.Stamina;
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(SEntMan.System<CFWeaponSystem>().ReachFeet(item), Is.EqualTo(reach));
            switch (mode)
            {
                case 1:
                    Assert.That(Combat(foe).CurrentHp, Is.LessThan(5000));
                    break;
                case 2:
                    Assert.That(SEntMan.HasComponent<CFShoveStrideComponent>(user), Is.True);
                    Assert.That(Combat(foe).CurrentHp, Is.EqualTo(5000));
                    break;
                case 3:
                    Assert.That(!Hands.IsHolding(foe, targetWeapon) || Conditions.GripPenalty(foe, targetWeapon) == -2, Is.True);
                    Assert.That(Combat(foe).CurrentHp, Is.EqualTo(5000));
                    break;
                case 4:
                    Assert.That(Conditions.IsProne(foe), Is.True);
                    Assert.That(CanUse(user, action, foe), Is.False);
                    break;
            }
        });
    }

    [Test]
    public async Task WrongWeaponBadModeOutOfRangeAndObstructionDoNotSpend()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Actor(0);
            var foe = Actor(2);
            var far = Actor(4);
            var action = Grant(user, 1);
            Assert.That(CanUse(user, action, foe), Is.False);
            Hold(user, "CFLongsword");
            Hold(foe, "CFLongsword");
            Combat(user).TrainedSkills.Add("Athletics");
            var pool = Pool(user);
            var before = pool.Stamina;
            var mode = SEntMan.GetComponent<CFModeChoiceComponent>(action);
            foreach (var value in new byte[] { 0, 2, 3, 4, 255 })
            {
                mode.Chosen = value;
                Assert.That(CanUse(user, action, foe), Is.False);
                Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = foe });
            }

            mode.Chosen = 1;
            Assert.That(CanUse(user, action, far), Is.False);
            Assert.That(CanUse(user, action, foe), Is.True);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 0));
            Assert.That(CanUse(user, action, foe), Is.False);
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(Combat(foe).CurrentHp, Is.EqualTo(5000));
        });
    }
}
