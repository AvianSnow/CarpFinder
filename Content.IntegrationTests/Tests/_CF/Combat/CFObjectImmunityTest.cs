using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFObjectImmunityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    [TestCase("CFSpikeTrap")]
    [TestCase("CFFloraTreeGreen")]
    public async Task ObjectsAndHazardsTakePhysicalButNotBiologicalDamage(string id)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.SpawnAttachedTo(id, map.Local(1, 0));
            var caster = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(0, 0));
            var bridge = SEntMan.System<CFCombatBridgeSystem>();
            Assert.That(bridge.IsObjectTarget(target));
            Assert.That(bridge.TryEnsureCombatTarget(target, out var body, out var hardness, out var isObject));
            Assert.That(isObject);
            var effects = SEntMan.System<CFEffectSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var before = body.CurrentHp;
            foreach (var type in new[] { "Poison", "Mental", "Bleed", "Spirit", "Void", "Vitality" })
            {
                effects.DealDamage(caster, target, hardness + 1, type, critical: false);
                Assert.That(body.CurrentHp, Is.EqualTo(before), type);
            }

            foreach (var kind in new[] { CFConditionKind.Asleep, CFConditionKind.Fatigued, CFConditionKind.Sickened,
                         CFConditionKind.Paralyzed, CFConditionKind.Drained, CFConditionKind.Doomed })
                Assert.That(conditions.ApplyCondition(target, kind, 1, 6, caster, 10), Is.False, kind.ToString());

            effects.DealDamage(caster, target, hardness + 1, "Slashing", critical: false);
            Assert.That(body.CurrentHp, Is.EqualTo(before - 1));
            effects.Heal(caster, target, 4);
            Assert.That(body.CurrentHp, Is.EqualTo(before - 1));
        });
    }

    [Test]
    public async Task AStandardFistCannotBreakATrap()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(hero).PrintedAttack = 100;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
            SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            var trap = SEntMan.SpawnAttachedTo("CFSpikeTrap", map.Local(1, 0));
            var body = SEntMan.GetComponent<CFCombatantComponent>(trap);
            var hp = body.CurrentHp;
            var strikes = SEntMan.System<CFStrikeSystem>();
            var fist = strikes.UnarmedStats(hero);
            Assert.That(fist.Traits.Nonlethal);
            Assert.That(strikes.PerformStrike(hero, trap, fist, hero, melee: true));
            Assert.That(body.CurrentHp, Is.EqualTo(hp));
        });
    }
}
