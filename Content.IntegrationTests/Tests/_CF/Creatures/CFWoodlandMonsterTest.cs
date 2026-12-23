using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Movement;
using Content.Shared.CF.Terrain;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFWoodlandMonsterSystem))]
public sealed class CFWoodlandMonsterTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task MoleDigsAndSwitchesToAgileClawsAfterItsBite()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mole = SEntMan.SpawnAttachedTo("CFMobMole", map.Local(0, 0));
            Assert.That(SEntMan.HasComponent<CFBurrowerComponent>(mole));
            var attacks = SEntMan.GetComponent<CFMonsterAttacksComponent>(mole);
            var system = SEntMan.System<CFMonsterAttackSystem>();
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(mole);
            Assert.That(attacks.Attacks[system.Best((mole, attacks))].Name, Is.EqualTo("jaws"));
            pool.MapAttacks = 1;
            Assert.That(attacks.Attacks[system.Best((mole, attacks))].Name, Is.EqualTo("claw"));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mole);
            Assert.That(SEntMan.System<CFDyingSystem>().KnockOut(mole, combat, false), Is.False);
            Assert.That(combat.CurrentHp, Is.EqualTo(1));
            Assert.That(combat.Wounded, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CrabArmorScuttleAndFlippingAreDistinct()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var crab = SEntMan.SpawnAttachedTo("CFMobOreCrab", map.Local(0, 0));
            var attacker = SEntMan.SpawnAttachedTo("CFMobMole", map.Local(1, 0));
            var system = SEntMan.System<CFWoodlandMonsterSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.ModifyDamage(crab, "Slashing", 8), Is.EqualTo(5));
            Assert.That(bonuses.ModifyDamage(crab, "Piercing", 8), Is.EqualTo(5));
            Assert.That(bonuses.ModifyDamage(crab, "Bludgeoning", 8), Is.EqualTo(8));
            Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(crab).SwimFeet, Is.EqualTo(15));
            Assert.That(SEntMan.GetComponent<CFMonsterAttacksComponent>(crab).Attacks[0].FollowUp, Is.EqualTo(CFFollowUp.Grab));
            var strikes = SEntMan.System<CFStrikeSystem>();
            Assert.That(strikes.TryPreviewMelee(attacker, crab, out var standing));
            Assert.That(system.TryScuttle(crab, attacker), "Preview never consumes the reaction.");
            Assert.That(system.TryScuttle(crab, attacker), Is.False);
            SEntMan.System<CFConditionSystem>().KnockProne(crab);
            Assert.That(strikes.TryPreviewMelee(attacker, crab, out var prone));
            Assert.That(prone.ArmorClass, Is.EqualTo(standing.ArmorClass - 2));
            system.Flip(crab);
            Assert.That(strikes.TryPreviewMelee(attacker, crab, out var flipped));
            Assert.That(flipped.ArmorClass, Is.EqualTo(standing.ArmorClass - 4));
        });
    }

    [Test]
    public async Task WerewolfChangesAttacksAndSpeedWithItsShape()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var wolf = SEntMan.SpawnAttachedTo("CFMobWerewolf", map.Local(0, 0));
            var system = SEntMan.System<CFWoodlandMonsterSystem>();
            var attacks = SEntMan.System<CFMonsterAttackSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var dagger = SEntMan.SpawnAttachedTo("CFDagger", map.Local(1, 0));
            var silver = SEntMan.SpawnAttachedTo("CFSilveredDagger", map.Local(2, 0));
            Assert.That(system.SilverWeakness(wolf, dagger), Is.Zero);
            Assert.That(system.SilverWeakness(wolf, silver), Is.EqualTo(5));
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(wolf);
            pool.Stamina = 3f;
            Assert.That(attacks.TryCurrent(wolf, out var jaws));
            Assert.That(jaws.Name, Is.EqualTo("jaws"));
            Assert.That(system.ChangeShape(wolf, CFWerewolfShape.Human));
            Assert.That(attacks.TryCurrent(wolf, out var fist));
            Assert.That(fist.DamageType, Is.EqualTo("Bludgeoning"));
            Assert.That(system.ChangeShape(wolf, CFWerewolfShape.Wolf));
            Assert.That(system.ChangeShape(wolf, CFWerewolfShape.Wolf), Is.False);
            Assert.That(attacks.TryCurrent(wolf, out var bite));
            Assert.That(bite.FollowUp, Is.EqualTo(CFFollowUp.Knockdown));
            Assert.That(bonuses.Total(wolf, CFBonusStat.Speed), Is.EqualTo(15));
            Assert.That(system.ChangeShape(wolf, CFWerewolfShape.Hybrid));
            Assert.That(bonuses.Total(wolf, CFBonusStat.Speed), Is.Zero);
            Assert.That(pool.Stamina, Is.Zero.Within(0.01f));
            Assert.That(system.ChangeShape(wolf, CFWerewolfShape.Human), Is.False);
        });
    }

    [Test]
    public async Task OnlyHumanoidsCanCatchTheBiteCurse()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var wolf = SEntMan.SpawnAttachedTo("CFMobWerewolf", map.Local(0, 0));
            var bandit = SEntMan.SpawnAttachedTo("CFBandit", map.Local(1, 0));
            var mole = SEntMan.SpawnAttachedTo("CFMobMole", map.Local(2, 0));
            var afflictions = SEntMan.System<CFAfflictionSystem>();
            foreach (var target in new[] { bandit, mole })
            {
                SEntMan.GetComponent<CFCombatantComponent>(target).PrintedFortitude = -60;
                var hit = new CFStrikeResolvedEvent(wolf, target, CFDegree.Success, 1, true, "Piercing");
                SEntMan.EventBus.RaiseLocalEvent(wolf, ref hit);
            }
            Assert.That(afflictions.Has(bandit, CFConditionKind.Cursed));
            Assert.That(afflictions.Has(mole, CFConditionKind.Cursed), Is.False);
            Assert.That(afflictions.Cure(bandit, CFConditionKind.Cursed), Is.EqualTo(1));
        });
    }
}
