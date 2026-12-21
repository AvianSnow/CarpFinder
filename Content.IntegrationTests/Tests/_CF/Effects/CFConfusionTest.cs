using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Effects;

[TestFixture]
public sealed class CFConfusionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task RecastingFromAnotherCasterRemovesTheOldDismissAction()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid? oldAction = null;
        EntityUid? newAction = null;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var system = SEntMan.System<CFConfusionSpellSystem>();
            EntityUid? Cast(int x)
            {
                var caster = SEntMan.SpawnAttachedTo("MobHuman", map.Local(x, 0));
                var source = SEntMan.Spawn("CFConfusion", MapCoordinates.Nullspace);
                system.Begin(new CFEffectArgs { User = caster, Source = source, Rank = 4, Dc = 21 }, target, false);
                var spell = SEntMan.GetComponent<CFConfusionSpellComponent>(target);
                Assert.That(spell.Caster, Is.EqualTo(caster));
                return spell.Dismiss;
            }

            oldAction = Cast(-1);
            newAction = Cast(1);
            Assert.That(newAction, Is.Not.EqualTo(oldAction));
        });

        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(oldAction), Is.False);
            Assert.That(SEntMan.EntityExists(newAction));
            SEntMan.DeleteEntity(target);
        });
        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(newAction), Is.False));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyAnOrdinaryFailureAllowsARepeatSave(bool repeat)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2));
        EntityUid target = default;
        EntityUid? dismiss = null;
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            target = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(target).PrintedWill = 100;
            var args = new CFEffectArgs
            {
                User = caster,
                Source = SEntMan.Spawn("CFConfusion", MapCoordinates.Nullspace),
                Rank = 4,
                Target = target,
                Dc = 21,
            };
            new CFConfuseEffect { RepeatSave = repeat }.Apply(SEntMan, args);
            var active = SEntMan.GetComponent<CFConfusionSpellComponent>(target);
            Assert.That(active.Dc, Is.EqualTo(21));
            Assert.That(SEntMan.System<CFConditionSystem>().IsConfused(target));
            dismiss = active.Dismiss;
            Assert.That(dismiss, Is.Not.Null);
            if (repeat)
                active.NextSave = TimeSpan.Zero;
            else
                Assert.That(active.NextSave, Is.EqualTo(TimeSpan.MaxValue));
        });

        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsConfused(target), Is.EqualTo(!repeat));
            Assert.That(SEntMan.HasComponent<CFConfusionSpellComponent>(target), Is.EqualTo(!repeat));
            if (!repeat)
                conditions.EndCondition(target, CFConditionKind.Confused);
        });

        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFConfusionSpellComponent>(target), Is.False);
            Assert.That(SEntMan.EntityExists(dismiss), Is.False);
        });
    }
}
