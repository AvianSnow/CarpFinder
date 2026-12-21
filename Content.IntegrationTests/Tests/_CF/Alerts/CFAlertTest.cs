using Content.Shared.CF.Rest;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Alerts;

/// <summary>
/// Sleep, Wake and Look up are buttons on the alerts panel, beside the temperature and pressure icons, not actions on
/// the hotbar. Each shows only while it has something to do, and clicking it does what the action did.
/// </summary>
[TestFixture]
[TestOf(typeof(CFRestAlertSystem))]
[TestOf(typeof(CFSharedZLevelsSystem))]
public sealed class CFAlertTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFAlertHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
";

    private AlertsSystem Alerts => SEntMan.System<AlertsSystem>();

    /// <summary>Whether this alert, and not another of its category, is the one shown.</summary>
    private bool Showing(EntityUid uid, ProtoId<AlertPrototype> alert)
    {
        Assert.That(Alerts.TryGet(alert, out var proto), $"{alert} is not an alert.");
        return Alerts.TryGetAlertState(uid, proto!.AlertKey, out var state) && state.Type == alert;
    }

    /// <summary>What the panel does when the button is clicked.</summary>
    private bool Click(EntityUid uid, ProtoId<AlertPrototype> alert)
    {
        Assert.That(Alerts.TryGet(alert, out var proto), $"{alert} is not an alert.");
        return Alerts.ActivateAlert(uid, proto!);
    }

    [Test]
    public async Task HeroPointsRerollOnlyCriticalFailuresAndReserveTheLastPoint()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var points = SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            var system = SEntMan.System<CFHeroPointSystem>();
            system.Award(hero);
            system.Award(hero);
            Assert.That(Showing(hero, "CFHeroPoint3"));
            Assert.That(Click(hero, "CFHeroPoint3"), Is.False);
            var reactions = SEntMan.System<CFReactionSystem>();
            var total = 11;
            reactions.AnswerSkillCheck(hero, "Athletics", 11, 0, 20, ref total, CFDegree.Failure);
            Assert.That(points.Points, Is.EqualTo(3), "An ordinary failure by nine spends nothing.");

            total = 10;
            reactions.AnswerSkillCheck(hero, "Athletics", 10, 0, 20, ref total, CFDegree.CriticalFailure);
            Assert.That(points.Points, Is.EqualTo(2));
            Assert.That(Showing(hero, "CFHeroPoint2"));
            total = 1;
            reactions.AnswerSave(hero, CFDefenseType.Will, 1, 0, 5, ref total, CFDegree.CriticalFailure);
            Assert.That(points.Points, Is.EqualTo(1), "A natural one can turn a failure into a critical failure.");
            Assert.That(Showing(hero, "CFHeroPoint1"));

            var die = 1;
            Assert.That(system.TryReroll(hero, ref die, 0, 100), Is.False);
            Assert.That(die, Is.EqualTo(1));
            Assert.That(points.Points, Is.EqualTo(1));
            Assert.That(Click(hero, "CFHeroPoint1"), Is.False);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(SEntMan.System<CFDyingSystem>().KnockOut(hero, combat, false));
            Assert.That(Click(hero, "CFHeroPoint1"));
            Assert.That(points.Points, Is.Zero);
            Assert.That(combat.CurrentHp, Is.EqualTo(1));
            Assert.That(Alerts.IsShowingAlertCategory(hero, CFHeroPointSystem.Category), Is.False);
        });
    }

    [Test]
    public async Task HeroPointsOnlySpendOnceForACriticalStrikeFailure()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFMobGrizzlyBear", map.Local(1, 0));
            var points = SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            var system = SEntMan.System<CFHeroPointSystem>();
            system.Award(hero);
            system.Award(hero);
            var die = 20;
            Assert.That(system.TryReroll(hero, ref die, 0, 100), Is.False, "Natural 20 improves a critical failure to a failure.");
            SEntMan.GetComponent<CFCombatantComponent>(foe).ArmorClass = 100;
            var strikes = SEntMan.System<CFStrikeSystem>();
            // A natural 20 is a normal failure against this AC. Stop at the first critical failure.
            for (var i = 0; i < 10 && points.Points == 3; i++)
                strikes.PerformStrike(hero, foe, strikes.UnarmedStats(hero), hero, melee: true);

            Assert.That(points.Points, Is.EqualTo(2));
            Assert.That(Showing(hero, "CFHeroPoint2"));
        });
    }

    [Test]
    public async Task HeroPointsNeverStackWithAnotherFortuneRoll()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var points = SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            SEntMan.System<CFHeroPointSystem>().Award(hero);
            var reactions = SEntMan.System<CFReactionSystem>();
            var total = 2;
            reactions.AnswerSave(hero, CFDefenseType.Fortitude, 2, 0, 100, ref total, CFDegree.CriticalFailure, fortune: true);
            reactions.AnswerSkillCheck(hero, "Athletics", 2, 0, 100, ref total, CFDegree.CriticalFailure, fortune: true);
            Assert.That(points.Points, Is.EqualTo(2));
            reactions.AnswerSave(hero, CFDefenseType.Fortitude, 2, 0, 100, ref total, CFDegree.CriticalFailure);
            Assert.That(points.Points, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task HeroicRecoveryIsClickableWhileCriticalAndPreservesWounded()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var points = SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            var system = SEntMan.System<CFHeroPointSystem>();
            for (var i = 0; i < 4; i++)
                system.Award(hero);

            Assert.That(points.Points, Is.EqualTo(3));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            combat.Wounded = 1;
            var dying = SEntMan.System<CFDyingSystem>();
            Assert.That(dying.KnockOut(hero, combat, false));
            Assert.That(combat.Dying, Is.EqualTo(2));
            Assert.That(Click(hero, "CFHeroPoint3"));
            Assert.That(points.Points, Is.Zero);
            Assert.That(combat.Dying, Is.Zero);
            Assert.That(combat.CurrentHp, Is.EqualTo(1));
            Assert.That(combat.Wounded, Is.EqualTo(1));
            Assert.That(Alerts.IsShowingAlertCategory(hero, CFHeroPointSystem.Category), Is.False);
        });
    }

    [Test]
    public async Task SleepAndWakeAreButtonsOnTheAlertsPanel()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var bed = SEntMan.SpawnAttachedTo("CFWoodenBed", map.Local(0, 0));
            var buckle = SEntMan.System<SharedBuckleSystem>();

            Assert.That(Showing(hero, CFRestAlertSystem.SleepAlert), Is.False, "Nothing to sleep in yet.");

            Assert.That(buckle.TryBuckle(hero, hero, bed));
            Assert.That(Showing(hero, CFRestAlertSystem.SleepAlert), "In a bed, Sleep is offered.");

            Assert.That(Click(hero, CFRestAlertSystem.SleepAlert), "Clicking Sleep works.");
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), "They are asleep.");
                Assert.That(Showing(hero, CFRestAlertSystem.WakeAlert), "Asleep, Wake is offered.");
                Assert.That(Showing(hero, CFRestAlertSystem.SleepAlert), Is.False, "Sleep is gone while asleep.");
            });
        });

        // Let the bed's normal unbuckle delay expire before trying to get out.
        await Server.WaitRunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryUnbuckle(hero, hero), Is.False, "A sleeper cannot unbuckle.");
            Assert.That(Click(hero, CFRestAlertSystem.WakeAlert), "Clicking Wake works.");
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), Is.False, "They are awake.");
                Assert.That(Showing(hero, CFRestAlertSystem.SleepAlert), "Still in the bed, Sleep is back.");
            });

            Assert.That(buckle.TryUnbuckle(hero, hero), "After waking, the player can get out of bed.");
            Assert.That(Alerts.IsShowingAlertCategory(hero, CFRestAlertSystem.Category), Is.False, "Out of bed, neither shows.");
        });
    }

    [Test]
    public async Task BedSleepWakesAndUnbucklesAfterFifteenSeconds()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var bed = SEntMan.SpawnAttachedTo("CFWoodenBed", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(hero, hero, bed));
            Assert.That(Click(hero, CFRestAlertSystem.SleepAlert));
        });

        await Pair.RunSeconds(14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Showing(hero, CFRestAlertSystem.WakeAlert));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(hero).Buckled);
        });

        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), Is.False);
            Assert.That(SEntMan.GetComponent<BuckleComponent>(hero).Buckled, Is.False);
            Assert.That(Alerts.IsShowingAlertCategory(hero, CFRestAlertSystem.Category), Is.False);
        });
    }

    [Test]
    public async Task WakeButtonRespectsForcedSleep()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFAlertHero", map.Local(0, 0));
            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.TryAddStatusEffectDuration(hero, SleepingSystem.StatusEffectForcedSleeping, null));
            Assert.That(Showing(hero, CFRestAlertSystem.WakeAlert));
            Assert.That(Click(hero, CFRestAlertSystem.WakeAlert), Is.False);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero));
        });
    }

    [Test]
    public async Task LookUpIsAButtonOnTheAlertsPanelWhereThereIsALevelAbove()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var levels = SEntMan.System<CFZLevelsSystem>();
            var low = Level(maps);
            var high = Level(maps);

            var network = levels.CreateMapNetwork();
            var depths = new Dictionary<EntityUid, int>
            {
                [maps.GetMapOrInvalid(low.Map)] = 0,
                [maps.GetMapOrInvalid(high.Map)] = 1,
            };
            Assert.That(levels.TryAddMapsIntoNetwork(network, depths));

            var hero = SEntMan.SpawnAtPosition("CFAlertHero", maps.GridTileToLocal(low.Grid, low.Comp, Vector2i.Zero));
            var viewer = SEntMan.EnsureComponent<CFZLevelViewerComponent>(hero);
            Assert.Multiple(() =>
            {
                Assert.That(viewer.ActionEntity, Is.Null, "A body with an alerts panel gets no action.");
                Assert.That(Showing(hero, CFSharedZLevelsSystem.LookUpAlert), "With a level above, Look up is offered.");
            });

            Assert.That(Click(hero, CFSharedZLevelsSystem.LookUpAlert), "Clicking Look up works.");
            Assert.Multiple(() =>
            {
                Assert.That(viewer.LookUp, "They look up.");
                Assert.That(Showing(hero, CFSharedZLevelsSystem.LookDownAlert), "Looking up, the button looks back down.");
                Assert.That(Showing(hero, CFSharedZLevelsSystem.LookUpAlert), Is.False);
            });

            Assert.That(Click(hero, CFSharedZLevelsSystem.LookDownAlert));
            Assert.Multiple(() =>
            {
                Assert.That(viewer.LookUp, Is.False, "They look back down.");
                Assert.That(Showing(hero, CFSharedZLevelsSystem.LookUpAlert));
            });

            var top = SEntMan.SpawnAtPosition("CFAlertHero", maps.GridTileToLocal(high.Grid, high.Comp, Vector2i.Zero));
            SEntMan.EnsureComponent<CFZLevelViewerComponent>(top);
            Assert.That(Alerts.IsShowingAlertCategory(top, CFSharedZLevelsSystem.LookAlertCategory), Is.False,
                "On the top level there is nothing to look up at.");
        });
    }

    /// <summary>A level with a small square of floor.</summary>
    private (MapId Map, EntityUid Grid, Robust.Shared.Map.Components.MapGridComponent Comp) Level(SharedMapSystem maps)
    {
        maps.CreateMap(out var id);
        var grid = maps.CreateGridEntity(id);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -2; x <= 2; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        return (id, grid.Owner, grid.Comp);
    }
}
