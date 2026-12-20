using System;
using Content.IntegrationTests.Fixtures;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFWaterSystem))]
public sealed class CFSwimmingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;
    private CFTerrainSystem Terrain => SEntMan.System<CFTerrainSystem>();

    private EntityUid Swimmer()
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero);
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
        return hero;
    }

    private void Water(int x, int y) => SEntMan.SpawnAttachedTo("FloorWaterEntity", _map.Local(x, y));

    private CFTerrainWalkerComponent Check(EntityUid hero)
    {
        Terrain.Recheck(hero);
        return SEntMan.GetComponent<CFTerrainWalkerComponent>(hero);
    }

    private void Heritage(EntityUid hero, string id)
    {
        var heritage = Server.ProtoMan.Index<CFHeritagePrototype>(id);
        SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, heritage.Grants, $"heritage:{id}");
    }

    [Test]
    public async Task CalmWaterSlowsOnceAndBridgesRestoreDrySpeed()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            Water(0, 0);
            hero = Swimmer();
            Terrain.Recheck(hero);
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(15f / 25f).Within(0.01f));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsOffGuardTo(hero, hero));
            Heritage(hero, "SeaweedLeshy");
            Assert.That(conditions.IsOffGuardTo(hero, hero), Is.False);
            Assert.That(Check(hero).SwimFeet, Is.EqualTo(20));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(0.8f).Within(0.01f));
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Dry));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(1f).Within(0.01f));
        });
    }

    [TestCase("WetlanderLizardfolk", "CFSwiftSwimmer", 25, false)]
    [TestCase("RiversideTripkee", "CFWaterweaveTripkee", 20, true)]
    [TestCase("TunnelfloodKobold", null, 15, false)]
    [TestCase("WavediverTengu", null, 15, false)]
    public async Task SwimmingGrantsUseTheMatchingHeritage(string heritage, string feat, int feet, bool breathes)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            SEntMan.EnsureComponent<CFExperienceComponent>(hero).Build = new CFCharacterBuildData { Heritage = heritage };
            Heritage(hero, heritage);
            if (feat != null)
            {
                var grants = Server.ProtoMan.Index<CFFeatPrototype>(feat).Grants;
                SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, grants, $"feat:{feat}");
            }

            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(walker.SwimFeet, Is.EqualTo(feet));
            Assert.That(walker.WaterBreathing, Is.EqualTo(breathes));
            Assert.That(walker.Multiplier, Is.EqualTo(feet / 25f).Within(0.01f));
        });
    }

    [Test]
    public async Task OnlySubmersionLimitsAirAndSurfacingResetsTheTimer()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            var timing = Server.ResolveDependency<IGameTiming>();
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Constitution] = 2;
            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming), "Shoreline");
            Water(1, 0);
            Water(-1, 0);
            Water(0, 1);
            Water(0, -1);
            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(walker.AirUntil - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(42)));

            bool CanBreathe()
            {
                var inhale = new InhaleLocationEvent { Respirator = SEntMan.GetComponent<RespiratorComponent>(hero) };
                SEntMan.EventBus.RaiseLocalEvent(hero, ref inhale);
                return inhale.Gas == null;
            }

            Assert.That(CanBreathe());
            walker.AirUntil = timing.CurTime;
            Assert.That(CanBreathe(), Is.False);
            SEntMan.RemoveComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(walker.AirUntil, Is.EqualTo(TimeSpan.Zero));
            Assert.That(CanBreathe());

            Heritage(hero, "Undine");
            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(CanBreathe());
        });
    }
}
