using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Combat;
using Content.Server.CF.GOAP.Steps;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Terrain;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFRoadsideMonsterSystem))]
public sealed class CFRoadsideMonsterTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);
    private static readonly ProtoId<CFGOAPActionPrototype> Shoot = "Shoot";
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

    [Test]
    public async Task SlingerHidesBeforeItsFirstShotAndAmbushCostsNoExtraAction()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bandit = SEntMan.SpawnAttachedTo("CFBanditSlinger", map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(4, 0));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(bandit);
            brain.Target = hero;
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(bandit);
            pool.Stamina = 3;
            SEntMan.GetComponent<CFCombatantComponent>(bandit).PrintedSkills["Stealth"] = 100;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyConcealed(bandit, 5, false, 6f);
            var step = SEntMan.System<CFGOAPShootStepSystem>();
            step.Begin((bandit, brain), Server.ProtoMan.Index(Shoot));
            Assert.That(SEntMan.System<CFStealthSystem>().IsUnseenBy(bandit, hero), Is.True);
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            SEntMan.System<CFFightSystem>().NoteAttack(bandit, hero);
            Assert.That(conditions.Ensure(hero).DemoralizedUntil.ContainsKey(bandit), Is.True);
            Assert.That(pool.Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task OrcDrawsFromThePackAndThrowsWithoutDiscardingItsBlade()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var orc = SEntMan.SpawnAttachedTo("CFOrcScrapper", map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(4, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            var blade = hands.GetActiveItem(orc);
            var tactics = SEntMan.System<CFGOAPWeaponTacticsSystem>();
            var brain = SEntMan.GetComponent<CFGOAPComponent>(orc);
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start((orc, brain));
            goap.Think((orc, brain));
            Assert.That(CFGOAPSystem.Knows(brain, CFGOAPFact.HasShot), Is.True);
            Assert.That(tactics.CanThrow(orc, hero, out var item), Is.True);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(orc);
            pool.Stamina = 1;
            Assert.That(tactics.TryThrow(orc, hero), Is.False);
            pool.Stamina = 3;
            var step = SEntMan.System<CFGOAPShootStepSystem>();
            var shoot = Server.ProtoMan.Index(Shoot);
            step.Begin((orc, brain), shoot);
            step.Run((orc, brain), shoot);
            Assert.That(SEntMan.GetComponent<ThrownItemComponent>(item).Thrower, Is.EqualTo(orc));
            Assert.That(hands.GetActiveItem(orc), Is.EqualTo(blade));
            Assert.That(pool.Stamina, Is.EqualTo(1f));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, map.Local(1, 0));
            Assert.That(tactics.CanThrow(orc, hero, out _), Is.False);
        });
    }

    [Test]
    public async Task SharpshooterMovesBeforeReloadingAndPaysOnceForEachPart()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var archer = SEntMan.SpawnAttachedTo("CFHobgoblinArcher", map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("CFRoadsideTestHero", map.Local(5, 0));
            var bow = SEntMan.System<SharedHandsSystem>().GetActiveItem(archer)!.Value;
            var supply = SEntMan.GetComponent<CFArrowSupplyComponent>(archer);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(archer);
            pool.Stamina = 3;
            var ammo = new TakeAmmoEvent(1, new(), map.Local(0, 0), archer);
            SEntMan.EventBus.RaiseLocalEvent(bow, ammo);
            Assert.That(ammo.Ammo, Has.Count.EqualTo(1));
            var shot = new GunShotEvent(archer, ammo.Ammo);
            SEntMan.EventBus.RaiseLocalEvent(bow, ref shot);
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            Assert.That(supply.Arrows, Is.EqualTo(19));

            var brain = SEntMan.GetComponent<CFGOAPComponent>(archer);
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start((archer, brain));
            goap.Think((archer, brain));
            Assert.That(CFGOAPSystem.Knows(brain, CFGOAPFact.HasShot), Is.True);
            Assert.That(CFGOAPSystem.Knows(brain, CFGOAPFact.ShouldDraw), Is.False);
            var ranged = SEntMan.EnsureComponent<CFGOAPRangedComponent>(archer);
            ranged.Target = hero;
            var tactics = SEntMan.System<CFGOAPWeaponTacticsSystem>();
            tactics.RunningReload(archer, ranged, bow);
            Assert.That(ranged.ReloadSpot, Is.Not.Null);
            Assert.That(supply.Arrows, Is.EqualTo(19));
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(archer, ranged.ReloadSpot!.Value);
            tactics.RunningReload(archer, ranged, bow);
            var count = new GetAmmoCountEvent();
            SEntMan.EventBus.RaiseLocalEvent(bow, ref count);
            Assert.That(count.Count, Is.EqualTo(1));
            Assert.That(pool.Stamina, Is.EqualTo(1f));
            Assert.That(supply.Arrows, Is.EqualTo(18));
            Assert.That(SEntMan.System<CFArrowSupplySystem>().TryRunningReload(archer, bow), Is.False);
        });
    }
}
