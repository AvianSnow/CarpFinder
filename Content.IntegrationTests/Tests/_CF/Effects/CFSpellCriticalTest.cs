using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Effects;

[TestFixture]
public sealed class CFSpellCriticalTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    [TestCase(true, 5)]
    [TestCase(false, 10)]
    public async Task AttackImmunityPreservesTheCriticalEffect(bool immune, int expected)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(0, 0));
            var target = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(1, 0));
            SEntMan.EnsureComponent<CFConditionImmunityComponent>(target).CriticalHits = immune;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(target);
            var effects = SEntMan.System<CFEffectSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var source = SEntMan.SpawnAttachedTo(null, map.Local(0, 0));
            var check = SEntMan.EnsureComponent<CFCheckComponent>(source);
            check.Defense = CFDefenseType.ArmorClass;
            check.DcSource = CFDcSource.Fixed;
            check.FixedDc = 100;
            var lists = SEntMan.EnsureComponent<CFDegreeEffectsComponent>(source);
            lists.Effects.Add(new CFDamageEffect { Dice = 0, Flat = 5, DamageType = "Fire" });
            lists.CriticalSuccess.Add(new CFApplyConditionEffect { Condition = CFConditionKind.Clumsy, Value = 1, DurationSeconds = 6 });

            // Only a natural 1 can downgrade this to an ordinary hit.
            for (var i = 0; i < 12; i++)
            {
                var before = combat.CurrentHp;
                effects.ResolveTarget(source, caster, target);
                if (conditions.Clumsy(target) == 0)
                    continue;

                Assert.That(before - combat.CurrentHp, Is.EqualTo(expected));
                return;
            }

            Assert.Fail("The attack never applied the critical effect.");
        });
    }

    [Test]
    public async Task AFailedBasicSaveIsNotAnAttack()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(0, 0));
            SEntMan.EnsureComponent<CFConditionImmunityComponent>(target).CriticalHits = true;
            var args = new CFEffectArgs
            {
                User = target, Source = target, Target = target, Position = map.Local(0, 0),
                Defense = CFDefenseType.Reflex, Degree = CFDegree.CriticalFailure, BasicSave = true,
            };
            Assert.That(SEntMan.System<CFEffectSystem>().DamageMultiplier(args), Is.EqualTo(2f));
        });
    }
}
