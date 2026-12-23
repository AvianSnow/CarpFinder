using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFStrikeActionSystem))]
public sealed class CFAssistingShotTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFAssistingShotTestArcher
  components:
  - type: CFCombatant
    level: 2
    maxHp: 5000
    currentHp: 5000
    armorClass: 1
  - type: CFAbilityScore
    abilityModifiers:
      Dexterity: 40
  - type: CFActionPool
    maxActions: 30
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFAssistingShotTestArcher
  id: CFAssistingShotTestTarget
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    [TestCase(true)]
    [TestCase(false)]
    public async Task PressRequiresPriorAttackAndSpendsOneRound(bool hit)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("CFAssistingShotTestArcher", map.Local(0, 0));
            var target = SEntMan.SpawnAttachedTo("CFAssistingShotTestTarget", map.Local(2, 0));
            var other = SEntMan.SpawnAttachedTo("CFAssistingShotTestArcher", map.Local(3, 0));
            if (!hit)
                SEntMan.GetComponent<CFCombatantComponent>(target).ArmorClass = 500;
            var feat = Server.ProtoMan.Index<CFFeatPrototype>("CFAssistingShot");
            Assert.That(CFCharacterFeatureSystem.CanPrepareFeat(feat), Is.True);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            var actions = SEntMan.System<SharedActionsSystem>();
            var shot = actions.GetActions(user).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "CFActAssistingShot");
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(user);
            bool CanShoot()
            {
                var attempt = new ActionAttemptEvent(user, target);
                SEntMan.EventBus.RaiseLocalEvent(shot, ref attempt);
                return !attempt.Cancelled;
            }

            pool.MapAttacks = 1;
            Assert.That(CanShoot(), Is.False);
            var gun = SEntMan.SpawnAttachedTo("CFFlintlockPistol", map.Local(0, 0));
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, gun);
            bool Loaded() => SEntMan.System<ItemSlotsSystem>().TryGetSlot(gun, "projectiles", out var slot) && slot.HasItem;
            pool.MapAttacks = 0;
            Assert.That(CanShoot(), Is.False);
            Assert.That(Loaded(), Is.True);
            pool.MapAttacks = 1;
            Assert.That(CanShoot(), Is.True);
            actions.PerformAction(user, shot, new CFActivityTargetEvent { Target = target });
            Assert.That(Loaded(), Is.False);
            Assert.That(CanShoot(), Is.False);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.NoteAttackRoll(user, target, false), Is.Zero);
            Assert.That(conditions.NoteAttackRoll(other, user, true), Is.Zero);
            var bonus = conditions.NoteAttackRoll(other, target, true);
            Assert.That(bonus, Is.InRange(hit ? 1 : 0, hit ? 2 : 0));
            Assert.That(conditions.NoteAttackRoll(other, target, false), Is.Zero);
        });
    }

    [Test]
    public async Task StrongestCircumstanceAppliesOnceAndExpiresOnShootersTurn()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var shooter = SEntMan.SpawnAttachedTo("CFAssistingShotTestArcher", map.Local(0, 0));
            var target = SEntMan.SpawnAttachedTo("CFAssistingShotTestTarget", map.Local(1, 0));
            var other = SEntMan.SpawnAttachedTo("CFAssistingShotTestArcher", map.Local(2, 0));
            var third = SEntMan.SpawnAttachedTo("CFAssistingShotTestArcher", map.Local(3, 0));
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.AssistingShot(shooter, target, false);
            SEntMan.EventBus.RaiseLocalEvent(other, new CFTurnRefilledEvent());
            Assert.That(conditions.NoteAttackRoll(other, target, false), Is.EqualTo(1));
            conditions.AssistingShot(shooter, target, true);
            conditions.AssistingShot(third, target, false);
            Assert.That(conditions.NoteAttackRoll(other, target, true), Is.EqualTo(2));
            Assert.That(conditions.NoteAttackRoll(other, target, true), Is.Zero);
            conditions.AssistingShot(shooter, target, true);
            SEntMan.EventBus.RaiseLocalEvent(shooter, new CFTurnRefilledEvent());
            Assert.That(conditions.NoteAttackRoll(other, target, false), Is.Zero);
            SEntMan.System<CFBonusSystem>().AddBonus(other, CFBonusStat.AttackRoll, CFBonusType.Circumstance, 1, 30f);
            conditions.AssistingShot(shooter, target, true);
            Assert.That(conditions.NoteAttackRoll(other, target, true), Is.EqualTo(1), "Only the difference is added.");
            conditions.AssistingShot(shooter, target, false);
            Assert.That(conditions.NoteAttackRoll(other, target, true), Is.Zero);
        });
    }
}
