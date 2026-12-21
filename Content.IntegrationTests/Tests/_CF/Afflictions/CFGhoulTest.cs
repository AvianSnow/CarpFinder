using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Languages;
using Content.Shared.Chemistry.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFGhoulTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Curse = "ForbiddenCravings";

    private EntityUid Hero(CFDevMap map)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        var combat = SEntMan.EnsureComponent<CFCombatantComponent>(hero);
        combat.PrintedWill = -100;
        combat.CurrentHp = combat.MaxHp = 500;
        SEntMan.EnsureComponent<CFLanguagesComponent>(hero).Known = new() { "Common" };
        return hero;
    }

    [Test]
    public async Task WhispersNeedAHeldOrHelplessTargetThatHearsAndUnderstands()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var ghoul = SEntMan.SpawnAttachedTo("CFMobGhoulStalker", map.Local(1, 0));
            var target = Hero(map);
            var system = SEntMan.System<CFAfflictionSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(system.Whisper(ghoul, target, true), Is.False);
            conditions.ApplyCondition(target, CFConditionKind.Prone, 1, 6f, ghoul, 0);
            Assert.That(system.Whisper(ghoul, target, true), Is.False);
            conditions.ApplyGrabbed(target, ghoul);
            conditions.ApplyCondition(target, CFConditionKind.Deafened, 1, 6f, ghoul, 0);
            Assert.That(system.Whisper(ghoul, target, true), Is.False);
            conditions.EndCondition(target, CFConditionKind.Deafened);
            var languages = SEntMan.GetComponent<CFLanguagesComponent>(target);
            languages.Known = new() { "Bestial" };
            Assert.That(system.Whisper(ghoul, target, true), Is.False);
            languages.Known = new() { "Common" };

            var actions = SEntMan.System<SharedActionsSystem>();
            var whisper = actions.GetActions(ghoul).Single(a => SEntMan.HasComponent<CFGhoulWhisperActionComponent>(a.Owner));
            actions.PerformAction(ghoul, whisper, new CFActivityTargetEvent { Target = target });
            Assert.That(system.Stage(target, Curse), Is.Zero);
            Assert.That(system.Whisper(ghoul, target, true), Is.False);
        });
    }

    [Test]
    public async Task AMeleeFollowUpCanWhisperAndSpendOneAction()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var ghoul = SEntMan.SpawnAttachedTo("CFMobGhoulStalker", map.Local(1, 0));
            var target = Hero(map);
            SEntMan.System<CFConditionSystem>().ApplyGrabbed(target, ghoul);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(ghoul);
            pool.Stamina = 3;
            var strike = new CFStrikeResolvedEvent(ghoul, target, CFDegree.Success, 1, true);
            SEntMan.EventBus.RaiseLocalEvent(ghoul, ref strike);
            Assert.That(SEntMan.System<CFAfflictionSystem>().Stage(target, Curse), Is.Zero);
            Assert.That(pool.Stamina, Is.EqualTo(2));
        });
    }

    private void Eat(CFDevMap map, EntityUid hero, string id)
    {
        var meal = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
        var ev = new IngestingEvent(meal, new Solution(), false);
        SEntMan.EventBus.RaiseLocalEvent(hero, ref ev);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CravingsCheckTheLastDayAndOnlyTheCurseOwnsItsSymptoms(bool recent)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = Hero(map);
            SEntMan.System<CFAfflictionSystem>().Expose(target, Curse);
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(target).Active.Single();
            active.PendingStage = 2;
            active.NextTick = TimeSpan.Zero;
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.GetComponent<CFConditionComponent>(target);
            Assert.That(conditions.SickenedValue, Is.EqualTo(1));
            Assert.That(conditions.Values[CFConditionKind.Cursed], Is.EqualTo(2));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(target).CurrentHp, Is.InRange(488, 498));
            Eat(map, target, "FoodMeatChickenCooked");
            Assert.That(conditions.SickenedValue, Is.EqualTo(1));
            Eat(map, target, "FoodMeatChicken");
            Assert.That(conditions.SickenedValue, Is.Zero);
            if (!recent)
                SEntMan.GetComponent<CFRecentRawMeatComponent>(target).Until = TimeSpan.Zero;
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(target).Active.Single();
            active.Stage = 4;
            active.NextTick = TimeSpan.Zero;
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(target), Is.EqualTo(recent));
            if (!recent)
            {
                Assert.That(SEntMan.System<CFAfflictionSystem>().Stage(target, Curse), Is.EqualTo(4));
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(target).SickenedValue, Is.EqualTo(1));
            }
        });
    }
}
