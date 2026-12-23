using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.ZLevels.Flight;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
public sealed class CFUndeadAbilityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("CFMobZombieShambler", 8)]
    [TestCase("CFMobPlagueZombie", 12)]
    public async Task ZombieBiteOnlyStrikesTheHeldTarget(string prototype, int die)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-2, -2, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var zombie = SEntMan.SpawnAttachedTo(prototype, map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            var bystander = SEntMan.SpawnAttachedTo("MobHuman", map.Local(-1, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(hero);
            SEntMan.EnsureComponent<CFCombatantComponent>(bystander);
            var attacks = SEntMan.System<CFMonsterAttackSystem>();
            var strikes = SEntMan.System<CFStrikeSystem>();
            var component = SEntMan.GetComponent<CFMonsterAttacksComponent>(zombie);
            Assert.That(attacks.Best((zombie, component), hero), Is.Zero);
            SEntMan.System<CFConditionSystem>().ApplyGrabbed(hero, zombie);
            attacks.PickFor(zombie, hero);
            var stats = strikes.UnarmedStats(zombie);
            Assert.That(stats.NeedsGrabbed, Is.True);
            Assert.That(stats.DamageDie, Is.EqualTo(die));
            Assert.That(strikes.PerformStrike(zombie, bystander, stats, zombie, melee: true), Is.False);
            Assert.That(attacks.Best((zombie, component), bystander), Is.Zero);
        });
    }

    [Test]
    public async Task OnlyOneMealFromAFreshCorpseAndLeapCoversMovement()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-4, -4, 4, 4));
        await Server.WaitAssertion(() =>
        {
            var ghoul = SEntMan.SpawnAttachedTo("CFMobGhoulStalker", map.Local(0, 0));
            var victim = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(victim);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(ghoul);
            combat.CurrentHp = 1;
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(ghoul);
            pool.Stamina = 3;
            SEntMan.System<CFDyingSystem>().Kill(victim);
            var actions = SEntMan.System<SharedActionsSystem>();
            var eat = actions.GetActions(ghoul).Single(a => SEntMan.HasComponent<CFConsumeFleshActionComponent>(a.Owner));
            actions.PerformAction(ghoul, eat, new CFActivityTargetEvent { Target = victim });
            var healed = combat.CurrentHp;
            Assert.That(healed, Is.InRange(2, 7));
            SEntMan.EventBus.RaiseLocalEvent(ghoul, new CFTurnRefilledEvent());
            Assert.That(combat.CurrentHp, Is.EqualTo(healed));
            var leap = actions.GetActions(ghoul).Single(a => SEntMan.HasComponent<CFSwiftLeapActionComponent>(a.Owner));
            actions.PerformAction(ghoul, leap, new CFActivityInstantEvent());
            Assert.That(SEntMan.HasComponent<CFLeapingComponent>(ghoul), Is.True);
            Assert.That(pool.StepCoveredUntil, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task ShadowSpawnIsBoundUntilItsVictimDies()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-2, -2, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var shadow = SEntMan.SpawnAttachedTo("CFMobShadow", map.Local(0, 0));
            var victim = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(victim);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(shadow);
            pool.Stamina = 3;
            Assert.That(SEntMan.System<CFCreatureFlightSystem>().CanFly(shadow), Is.True);
            Assert.That(SEntMan.System<CFStealthSystem>().CanSlink(shadow), Is.True);
            var conditions = SEntMan.System<CFConditionSystem>();
            for (var i = 1; i <= 3; i++)
            {
                var strike = new CFStrikeResolvedEvent(shadow, victim, CFDegree.Success, 1, true);
                SEntMan.EventBus.RaiseLocalEvent(shadow, ref strike);
                conditions.SetMarker(victim, CFConditionKind.Enfeebled, 4);
                Assert.That(conditions.Value(victim, CFConditionKind.Enfeebled), Is.EqualTo(4));
                conditions.SetMarker(victim, CFConditionKind.Enfeebled, 0);
                Assert.That(conditions.Has(victim, CFConditionKind.Enfeebled));
                Assert.That(conditions.Value(victim, CFConditionKind.Enfeebled), Is.EqualTo(i));
                Assert.That(pool.Stamina, Is.EqualTo(3 - i));
            }

            var spawn = SEntMan.GetComponent<CFStolenShadowComponent>(victim).Spawn!.Value;
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(spawn).Summoner, Is.EqualTo(shadow));
            Assert.That(conditions.Clumsy(spawn), Is.EqualTo(2));
            var hit = new CFStrikeResolvedEvent(spawn, victim, CFDegree.Success, 1, true);
            SEntMan.EventBus.RaiseLocalEvent(spawn, ref hit);
            Assert.That(conditions.Value(victim, CFConditionKind.Enfeebled), Is.EqualTo(3));
            conditions.SetMarker(victim, CFConditionKind.Enfeebled, 3);
            SEntMan.System<CFDyingSystem>().Kill(victim);
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(victim).ShadowEnfeebled, Is.Zero);
            Assert.That(conditions.Value(victim, CFConditionKind.Enfeebled), Is.EqualTo(3));
            Assert.That(SEntMan.GetComponent<CFShadowComponent>(spawn).Spawn, Is.False);
            Assert.That(conditions.Clumsy(spawn), Is.Zero);
        });
    }
}
