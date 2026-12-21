using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFConstructImmunityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    [Test]
    public async Task OnlyLethalStrikesDamageTheConstruct()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(user).PrintedAttack = 100;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(user);
            SEntMan.EnsureComponent<CFActionPoolComponent>(user);
            var construct = SEntMan.SpawnAttachedTo("CFCompanionConstruct", map.Local(1, 0));
            var body = SEntMan.GetComponent<CFCombatantComponent>(construct);
            var strikes = SEntMan.System<CFStrikeSystem>();
            var hp = body.CurrentHp;
            var fist = strikes.UnarmedStats(user);
            Assert.That(fist.Traits.Nonlethal);
            Assert.That(strikes.PerformStrike(user, construct, fist, user, melee: true));
            Assert.That(body.CurrentHp, Is.EqualTo(hp));

            SEntMan.EnsureComponent<CFCombatOptionsComponent>(user).PowerfulFist = true;
            var lethal = strikes.UnarmedStats(user);
            Assert.That(lethal.Traits.Nonlethal, Is.False);
            Assert.That(strikes.PerformStrike(user, construct, lethal, user, melee: true));
            Assert.That(body.CurrentHp, Is.LessThan(hp));
        });
    }

    [Test]
    public async Task SpellsAndDirectHealingRespectTheSameDefenses()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(0, 0));
            var construct = SEntMan.SpawnAttachedTo("CFCompanionConstruct", map.Local(1, 0));
            var body = SEntMan.GetComponent<CFCombatantComponent>(construct);
            body.CurrentHp = 10;
            var effects = SEntMan.System<CFEffectSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            effects.Heal(caster, construct, 3);
            SEntMan.System<CFDyingSystem>().RestoreHitPoints(construct, 4, caster);
            Assert.That(body.CurrentHp, Is.EqualTo(10));
            Assert.That(conditions.ApplyCondition(construct, CFConditionKind.Paralyzed, 1, 6, caster, 12), Is.False);
            Assert.That(conditions.ApplyCondition(construct, CFConditionKind.Sickened, 1, 6, caster, 12), Is.False);

            var damage = new CFDamageEffect { Flat = 4, DamageType = "Fire" };
            var args = new CFEffectArgs
            {
                User = caster, Source = caster, Target = construct, Position = map.Local(1, 0),
                Traits = new() { "Nonlethal" }, Degree = CFDegree.Success,
            };
            damage.Apply(SEntMan, args);
            Assert.That(body.CurrentHp, Is.EqualTo(10));
            args.Traits.Clear();
            damage.Apply(SEntMan, args);
            Assert.That(body.CurrentHp, Is.EqualTo(6));
        });
    }
}
