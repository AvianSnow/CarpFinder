using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFReactionSystem))]
public sealed class CFFighterReactionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFighterReactionTestHero
  components:
  - type: CFCombatant
    level: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFFighterReactionTestHero
  id: CFFighterReactionTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private EntityUid Fighter(CFDevMap map)
    {
        var hero = SEntMan.SpawnAttachedTo("CFFighterReactionTestHero", map.Local(0, 0));
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        features.ApplyClassFeatures(hero, Server.ProtoMan.Index<CFClassPrototype>("Fighter"), 1);
        features.ApplyFeat(hero, Server.ProtoMan.Index<CFFeatPrototype>("CFQuickShieldBlock"));
        features.ApplyFeat(hero, Server.ProtoMan.Index<CFFeatPrototype>("CFTacticalReflexes"));
        return hero;
    }

    [Test]
    public async Task ShieldBlockCanComeFromAClassFeatureOrAFeat()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var quick = prototypes.Index<CFFeatPrototype>("CFQuickShieldBlock");
            foreach (var id in new[] { "Fighter", "Champion" })
            {
                var build = new CFCharacterBuildData { Class = id };
                Assert.That(CFLevelUp.FeatOptions(prototypes, build, "Human", CFLevelSlot.ClassFeat, 8)
                    .Any(feat => feat.ID == quick.ID), id);
            }

            var other = new CFCharacterBuildData { Class = "Wizard" };
            Assert.That(CFSkills.MeetsPrerequisites(prototypes, other, "Human", quick, 8), Is.False);
            other.GeneralFeatLevel3 = "CFShieldBlock";
            Assert.That(CFSkills.MeetsPrerequisites(prototypes, other, "Human", quick, 8));
            Assert.That(quick.FitsClass("Wizard", 8), Is.False);
        });
    }

    [Test]
    public async Task EachExtraReactionIsRestrictedAndRefillsOnce()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Fighter(map);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            var conditions = SEntMan.System<CFConditionSystem>();
            bool Spend(int bit) => conditions.TrySpendReaction(hero, bit);
            Assert.That(options.QuickShieldBlock && options.TacticalReflexes);
            Assert.That(Spend(CFReactions.Block));
            Assert.That(Spend(CFReactions.Strike));
            Assert.That(options.ReactionSpent, Is.Zero);
            Assert.That(Spend(CFReactions.Edge));
            Assert.That(Spend(CFReactions.Block), Is.False);
            Assert.That(Spend(CFReactions.Strike), Is.False);

            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            Assert.That(Spend(CFReactions.Edge));
            Assert.That(CFReactions.CanSpend(options, CFReactions.Granted), Is.False);
            Assert.That(CFReactions.CanSpend(options, CFReactions.Raise), Is.False);
            Assert.That(Spend(CFReactions.Block));
            Assert.That(Spend(CFReactions.Block), Is.False);
            Assert.That(Spend(CFReactions.Strike));
            Assert.That(Spend(CFReactions.Strike), Is.False);

            options.ReactionTime = true;
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            Assert.That(Spend(CFReactions.Block));
            Assert.That(options.GuardianReactions, Is.EqualTo(1));
            Assert.That(Spend(CFReactions.Block));
            Assert.That(options.GuardianReactions, Is.Zero);
            Assert.That(Spend(CFReactions.Block));
            Assert.That(Spend(CFReactions.Block), Is.False);
            Assert.That(Spend(CFReactions.Strike));
        });
    }

    [Test]
    public async Task ConfusionForfeitsEveryReactionUntilTheNextClearTurn()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Fighter(map);
            var foe = SEntMan.SpawnAttachedTo("CFFighterReactionTestFoe", map.Local(1, 0));
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(hero, CFConditionKind.Confused, 1, 60f, foe, 0);
            Assert.That(conditions.TrySpendReaction(hero, CFReactions.Block), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            Assert.That(conditions.TrySpendReaction(hero, CFReactions.Strike), Is.False);
            conditions.EndCondition(hero, CFConditionKind.Confused);
            Assert.That(conditions.TrySpendReaction(hero, CFReactions.Block), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            Assert.That(conditions.TrySpendReaction(hero, CFReactions.Block));
            Assert.That(conditions.TrySpendReaction(hero, CFReactions.Strike));
        });
    }

    [Test]
    public async Task ActualBlockAndLeavingReachStillWorkAfterTheOrdinaryReaction()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default, foe = default;
        await Server.WaitAssertion(() =>
        {
            hero = Fighter(map);
            foe = SEntMan.SpawnAttachedTo("CFFighterReactionTestFoe", map.Local(1, 0));
            var item = SEntMan.SpawnAttachedTo("CFSteelShield", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item));
            var shield = SEntMan.GetComponent<CFShieldComponent>(item);
            shield.Hardness = 100;
            SEntMan.System<CFShieldSystem>().SetRaised((item, shield), true);
            Assert.That(SEntMan.System<CFConditionSystem>().TrySpendReaction(hero, CFReactions.Edge));
            var strikes = SEntMan.System<CFStrikeSystem>();
            strikes.PerformStrike(foe, hero, strikes.UnarmedStats(foe), foe, melee: true, countMap: false, fixedMap: 0);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.EqualTo(5000));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(hero).RestrictedReactionsSpent, Is.EqualTo(CFReactions.Block));

            var physics = SEntMan.System<SharedPhysicsSystem>();
            physics.WakeBody(foe);
            physics.SetLinearVelocity(foe, new Vector2(5f, 0f));
            SEntMan.System<CFReactionSystem>().NoteLeftReach(hero, foe);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Edge));
            Assert.That(options.RestrictedReactionsSpent, Is.EqualTo(CFReactions.Block | CFReactions.Strike));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp, Is.LessThan(5000));
        });
    }
}
