using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFCleanseTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: cfAffliction
  id: CFCleanseTestCurse
  dc: 17
  traits: [Curse]
  stages:
  - seconds: 60
  - seconds: 60
  - seconds: 60
";

    [TestCase("PutridPlague", CFConditionKind.Diseased, 3)]
    [TestCase("GiantTarantulaVenom", CFConditionKind.Poisoned, 3)]
    [TestCase("CFCleanseTestCurse", CFConditionKind.Cursed, 4)]
    public async Task ReductionIsOncePerCaseButCounteractCanBeRetried(string id, CFConditionKind kind, int rank)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var system = SEntMan.System<CFAfflictionSystem>();
            var cond = SEntMan.System<CFConditionSystem>();
            var cases = SEntMan.EnsureComponent<CFAfflictionsComponent>(uid).Active;
            var tick = TimeSpan.FromMinutes(8);
            cases.Add(new CFActiveAffliction { Id = id, Stage = 3, NextTick = tick });
            system.Cleanse(uid, uid, kind, rank - 1, 100);
            Assert.That(system.Stage(uid, id), Is.EqualTo(2));
            Assert.That(cond.Value(uid, kind), Is.EqualTo(2));
            Assert.That(cases[0].NextTick, Is.EqualTo(tick));
            system.Cleanse(uid, uid, kind, 2, 100);
            Assert.That(system.Stage(uid, id), Is.EqualTo(2));
            system.Cleanse(uid, uid, kind, rank, 100);
            Assert.That(system.Stage(uid, id), Is.Null);
            Assert.That(cond.Has(uid, kind), Is.False);
            cases.Add(new CFActiveAffliction { Id = id, Stage = 2 });
            system.Cleanse(uid, uid, kind, 2, 100);
            Assert.That(system.Stage(uid, id), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AHeightenedSpellTargetsOnePoisonAndLeavesTheOthersAlone()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var system = SEntMan.System<CFAfflictionSystem>();
            var cases = SEntMan.EnsureComponent<CFAfflictionsComponent>(uid).Active;
            cases.Add(new CFActiveAffliction { Id = "ViperVenom", Stage = 1 });
            cases.Add(new CFActiveAffliction { Id = "GiantTarantulaVenom", Stage = 1 });
            cases.Add(new CFActiveAffliction { Id = "PutridPlague", Stage = 3 });
            var effect = new CFCleanseAfflictionEffect();
            var args = new CFEffectArgs { User = uid, Target = uid, Source = uid, Mode = 1, Rank = 3, Dc = -100 };
            effect.Apply(SEntMan, args);
            Assert.That(cases, Has.Count.EqualTo(3));
            args.Dc = 110;
            effect.Apply(SEntMan, args);
            Assert.That(system.Stage(uid, "GiantTarantulaVenom"), Is.Null);
            Assert.That(system.Stage(uid, "ViperVenom"), Is.EqualTo(1));
            Assert.That(system.Stage(uid, "PutridPlague"), Is.EqualTo(3));
            Assert.That(SEntMan.System<CFConditionSystem>().Value(uid, CFConditionKind.Poisoned), Is.EqualTo(1));
        });
    }
}
