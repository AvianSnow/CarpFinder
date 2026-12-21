using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFSickenedTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    [TestCase(1, 0)]
    [TestCase(999, 1)]
    public async Task RetchUsesTheOriginalDCAndOnlyRemovesItsOwnPenalties(int dc, int remaining)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(hero).PrintedFortitude = 80;
            SEntMan.System<CFActionPoolSystem>().Ensure(hero);
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddBonus(hero, CFBonusStat.Saves, CFBonusType.Untyped, 2, 30f);
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(hero, CFConditionKind.Sickened, 1, 60f, hero, dc);
            var cond = SEntMan.GetComponent<CFConditionComponent>(hero);
            var actions = SEntMan.System<SharedActionsSystem>();
            var retch = actions.GetActions(hero).Single(a => a.Owner == cond.RetchAction);
            actions.PerformAction(hero, retch, new CFActivityInstantEvent());
            Assert.That(cond.SickenedValue, Is.EqualTo(remaining));
            Assert.That(cond.RetchAction != null, Is.EqualTo(remaining > 0));
            Assert.That(bonuses.Total(hero, CFBonusStat.Saves), Is.EqualTo(2 - remaining));
            Assert.That(bonuses.Total(hero, CFBonusStat.ArmorClass), Is.EqualTo(-remaining));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task ShortSicknessCanExpireWithoutEndingALongerOne()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(hero, CFConditionKind.Sickened, 1, 40f, hero, 12);
            conditions.ApplyCondition(hero, CFConditionKind.Sickened, 3, 1f, hero, 18);
            Assert.That(SEntMan.System<CFBonusSystem>().Total(hero, CFBonusStat.SkillChecks), Is.EqualTo(-3));
        });

        await Server.WaitRunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var cond = SEntMan.GetComponent<CFConditionComponent>(hero);
            Assert.That(cond.SickenedValue, Is.EqualTo(1));
            Assert.That(cond.Sicknesses!.Single().Dc, Is.EqualTo(12));
            Assert.That(SEntMan.System<CFBonusSystem>().Total(hero, CFBonusStat.SkillChecks), Is.EqualTo(-1));
        });
    }
}
