using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFHydraSystem))]
public sealed class CFHydraTest : GameTest
{
    private static readonly Box2i Footprint = new(-2, -2, 8, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFHydraTestFoe
  components:
  - type: CFCombatant
    armorClass: 10
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    [Test]
    public async Task HugeSpaceAndReachScaleIndependentlyOfWeaponReach()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobHydra", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFHydraTestFoe", map.Local(3, 0));
            var sizes = SEntMan.System<CFSizeSystem>();
            var fixtures = SEntMan.System<FixtureSystem>();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
            Assert.That(sizes.Size(uid), Is.EqualTo(CFSize.Huge));
            Assert.That(fixtures.GetFixtureOrNull(uid, "fix1")!.Shape.Radius, Is.EqualTo(1.05f).Within(0.001f));
            Assert.That(sizes.InReach(uid, foe));
            Assert.That(sizes.InReach(foe, uid), Is.False);
            Assert.That(sizes.ReachTo(foe, uid), Is.EqualTo(CFMelee.MeleeRange + 0.7f).Within(0.001f));
            Assert.That(sizes.CanManeuver(foe, uid), Is.False);
            SEntMan.GetComponent<CFCombatOptionsComponent>(foe).TitanWrestler = true;
            Assert.That(sizes.CanManeuver(foe, uid));
            sizes.SetSize(uid, combat, CFSize.Medium);
            Assert.That(fixtures.GetFixtureOrNull(uid, "fix1")!.Shape.Radius, Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(sizes.InReach(uid, foe), Is.False);
        });
    }

    [Test]
    public async Task OnlyRegenerationStopsDeathAndTheDisablingHitCanKill()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobGrizzlyBear", map.Local(0, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
            var healing = SEntMan.EnsureComponent<CFFastHealingComponent>(uid);
            healing.PerPulse = 5;
            healing.DeactivatedBy.Add("Fire");
            var regeneration = SEntMan.System<CFFastHealingSystem>();
            Assert.That(regeneration.Active(uid), Is.False);
            healing.Regeneration = true;
            var effects = SEntMan.System<CFEffectSystem>();
            var mobs = SEntMan.System<MobStateSystem>();
            effects.DealDamage(uid, uid, 100, "Piercing", critical: false);
            effects.DealDamage(uid, uid, 10, "Piercing", critical: true);
            effects.DealDamage(uid, uid, 10, "Piercing", critical: false);
            Assert.That(combat.Dying, Is.EqualTo(3));
            Assert.That(mobs.IsDead(uid), Is.False);
            effects.DealDamage(uid, uid, 10, "Fire", critical: false);
            Assert.That(regeneration.Active(uid), Is.False);
            Assert.That(mobs.IsDead(uid));
        });
    }

    [Test]
    public async Task HeadsAndStumpsTakeSeparateDamage()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobHydra", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFHydraTestFoe", map.Local(2, 0));
            var system = SEntMan.System<CFHydraSystem>();
            var effects = SEntMan.System<CFEffectSystem>();
            var hydra = SEntMan.GetComponent<CFHydraComponent>(uid);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
            system.Aim(foe, uid, false);
            effects.DealDamage(foe, uid, 9, "Slashing", critical: false);
            Assert.That(hydra.HeadDamage, Is.EqualTo(14));
            SEntMan.EventBus.RaiseLocalEvent(foe, new CFTurnRefilledEvent());
            Assert.That(hydra.HeadDamage, Is.Zero);
            for (var i = 0; i < 5; i++)
            {
                system.Aim(foe, uid, false);
                effects.DealDamage(foe, uid, 10, "Slashing", critical: false);
            }
            Assert.That(hydra.Heads, Is.Zero);
            Assert.That(hydra.Stumps, Is.EqualTo(5));
            Assert.That(combat.CurrentHp, Is.EqualTo(90));
            system.Aim(foe, uid, true);
            effects.DealDamage(foe, uid, 1, "Acid", critical: false);
            Assert.That(hydra.Stumps, Is.EqualTo(4));
            effects.DealDamage(foe, uid, 1, "Fire", critical: false, area: true);
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(uid));
        });
    }

    [Test]
    public async Task RegrowthAndReactiveHeads()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobHydra", map.Local(0, 0));
            var hydra = SEntMan.GetComponent<CFHydraComponent>(uid);
            var conditions = SEntMan.System<CFConditionSystem>();
            for (var i = 0; i < 5; i++)
                Assert.That(conditions.TrySpendReaction(uid, CFReactions.Strike));
            Assert.That(conditions.TrySpendReaction(uid, CFReactions.Strike), Is.False);

            var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
            combat.CurrentHp = 20;
            SEntMan.System<CFHydraSystem>().Regenerate(uid, hydra);
            Assert.That(combat.CurrentHp, Is.EqualTo(35));
            hydra.Heads = 2;
            hydra.Stumps = 3;
            Assert.That(CFHydraSystem.Regrow(hydra, CFDegree.Failure), Is.False);
            Assert.That(CFHydraSystem.Regrow(hydra, CFDegree.CriticalSuccess));
            Assert.That(hydra.Heads, Is.EqualTo(6));
            Assert.That(hydra.Stumps, Is.EqualTo(1));
            Assert.That(CFHydraSystem.Regrow(hydra, CFDegree.Success));
            Assert.That(hydra.Heads, Is.EqualTo(8));
            hydra.Stumps = 2;
            CFHydraSystem.Regrow(hydra, CFDegree.CriticalSuccess);
            Assert.That(hydra.Heads, Is.EqualTo(10));
        });
    }

    [TestCase(1, 5)]
    [TestCase(2, 2)]
    public async Task AssaultCountsHeadsOrDistinctTargets(int foes, int attacks)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-2, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobHydra", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFHydraTestFoe", map.Local(2, 0));
            if (foes == 2)
                SEntMan.SpawnAttachedTo("CFHydraTestFoe", map.Local(-2, 0));
            var hydra = SEntMan.GetComponent<CFHydraComponent>(uid);
            var fangs = SEntMan.System<CFStrikeSystem>().UnarmedStats(uid);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(uid);
            Assert.That(SEntMan.System<CFActionPoolSystem>().TrySpendActions(uid, 1));
            Assert.That(SEntMan.System<CFHydraSystem>().TryAssault(uid, hydra, new HashSet<EntityUid> { foe }, fangs));
            Assert.That(pool.MapAttacks, Is.EqualTo(attacks));
            Assert.That(pool.Stamina, Is.EqualTo(1f));
        });
    }
}
