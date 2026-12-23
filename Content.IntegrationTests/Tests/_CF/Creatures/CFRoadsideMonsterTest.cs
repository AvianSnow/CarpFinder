using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Server.CF.GOAP;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Terrain;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFRoadsideMonsterSystem))]
public sealed class CFRoadsideMonsterTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFRoadsideTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 16
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    [TestCase("CFKoboldScout", "CFCrossbow", "CFShortsword", 0)]
    [TestCase("CFBandit", "CFBanditMachete", "CFDagger", 5)]
    [TestCase("CFBanditSlinger", "CFSling", "CFBanditMachete", 3)]
    public async Task RoadsideLoadoutsMatchTheirStrikes(string id, string weapon, string backup, int damage)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryGetActiveItem(mob, out var held));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype!.ID, Is.EqualTo(weapon));
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(mob, "belt", out var belt));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(belt!.Value).EntityPrototype!.ID, Is.EqualTo(backup));
            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(held.Value, out var stats));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(mob);
            Assert.That(CFMelee.AttackBonus(abilities, combat, stats, CFProficiencyRank.Trained), Is.EqualTo(9));
            Assert.That(CFMelee.DamageBonus(abilities, stats, combat), Is.EqualTo(damage));
            var target = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(5, 0));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(mob);
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start((mob, brain));
            goap.Think((mob, brain));
            Assert.That(brain.Target, Is.EqualTo(target));
            Assert.That(brain.Plan, Is.Not.Empty);
        });
    }

    [Test]
    public async Task ScoutHasOneTrapAndOnlyGainsDefensesAgainstTraps()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var scout = SEntMan.SpawnAttachedTo("CFKoboldScout", map.Local(0, 0));
            var layer = SEntMan.GetComponent<CFTrapLayerComponent>(scout);
            var traps = SEntMan.System<CFTrapLayerSystem>();
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(scout).SneakAttack);
            Assert.That(layer.Trap.Id, Is.EqualTo("CFScoutTripwire"));
            Assert.That(traps.TryFindSpot(scout, Vector2.UnitX, 0.5f, out var tile));
            Assert.That(traps.TryLay((scout, layer), tile));
            Assert.That(layer.Charges, Is.Zero);
            Assert.That(traps.TryLay((scout, layer), tile), Is.False);
            var bonuses = SEntMan.System<CFBonusSystem>();
            foreach (var stat in new[] { CFBonusStat.Saves, CFBonusStat.ArmorClass })
            {
                var baseline = bonuses.Total(scout, stat);
                Assert.That(bonuses.Total(scout, stat, traits: new() { "Trap" }), Is.EqualTo(baseline + 1));
            }
        });
    }

    [TestCase("CFKoboldScout")]
    [TestCase("CFKoboldCavernMage")]
    public async Task ScamperNeedsAnEnemyAndSpendsOneActionToLeaveReach(string creature)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var scout = SEntMan.SpawnAttachedTo(creature, map.Local(1, 0));
            var system = SEntMan.System<CFRoadsideMonsterSystem>();
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(scout);
            pool.Stamina = 3f;
            Assert.That(system.TryScamper(scout), Is.False);
            var hero = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(0, 0));
            var transform = SEntMan.System<SharedTransformSystem>();
            var start = transform.GetWorldPosition(scout);
            Assert.That(system.TryScamper(scout));
            Assert.That(Vector2.Distance(start, transform.GetWorldPosition(scout)), Is.EqualTo(6f).Within(0.01f));
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(hero, scout), Is.False);
            Assert.That(system.TryScamper(scout), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(3f - pool.StaminaPerAction));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyAnUnseenBanditGetsAFreeDemoralize(bool hidden)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bandit = SEntMan.SpawnAttachedTo("CFBandit", map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(1, 0));
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(bandit);
            pool.Stamina = 3f;
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(bandit);
            stealth.Active = hidden;
            stealth.Detection[hero] = CFDetection.Hidden;
            var conditions = SEntMan.System<CFConditionSystem>().Ensure(hero);
            SEntMan.System<CFFightSystem>().NoteAttack(bandit, hero);
            Assert.That(conditions.DemoralizedUntil.ContainsKey(bandit), Is.EqualTo(hidden));
            Assert.That(pool.Stamina, Is.EqualTo(3f));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(bandit).DreadStriker);
            Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(bandit).Ignores, Does.Contain(CFTerrainCause.Plants));
        });
    }
}
