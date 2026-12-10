using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Temperature;
using Content.Server.Temperature.Systems;
using Content.Shared.Placeable;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Temperature;

/// <summary>
/// A fire heats what is set on it and not who stands in it, and a body that got too hot cools within seconds
/// once away from the heat.
/// </summary>
[TestFixture]
[TestOf(typeof(CFBodyCoolingSystem))]
[TestOf(typeof(CFFireHeaterSystem))]
public sealed class CFBodyCoolingTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    /// <summary>Stock's heat damage line for a person.</summary>
    private const float HeatDamageLine = 325f;

    public override PoolSettings PoolSettings => new() { Connected = false };

    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private float TemperatureOf(EntityUid uid) => SEntMan.GetComponent<TemperatureComponent>(uid).Temperature;

    [Test]
    public async Task StandingInABurningFireDoesNotCookAPerson()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var fire = EntityUid.Invalid;
        var hero = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            fire = SEntMan.SpawnAttachedTo("CFBonfire", map.Local(0, 0));
            var fuel = SEntMan.SpawnAttachedTo("CFWoodenPlanks1", map.Local(1, 0));
            Assert.That(SEntMan.System<CFFireplaceSystem>().TryFeed((fire, SEntMan.GetComponent<CFFireplaceComponent>(fire)), fuel, null));

            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(hero);
        });

        await Pair.RunTicksSync(Timing.TickRate * 10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFFireplaceSystem>().IsBurning(fire), "The bonfire should be alight.");
            Assert.That(SEntMan.GetComponent<ItemPlacerComponent>(fire).PlacedEntities, Does.Not.Contain(hero),
                "A person is not something set on the fire.");
            Assert.That(TemperatureOf(hero), Is.LessThan(HeatDamageLine), "Ten seconds in the fire should not overheat them.");
        });
    }

    [Test]
    public async Task AnOverheatedBodyCoolsWithinSeconds()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var hero = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var temperature = SEntMan.GetComponent<TemperatureComponent>(hero);
            var heat = (450f - temperature.Temperature) * temperature.HeatCapacity;
            SEntMan.System<TemperatureSystem>().ChangeHeat((hero, temperature), heat, ignoreHeatResistance: true);
            Assert.That(temperature.Temperature, Is.EqualTo(450f).Within(1f));
        });

        await Pair.RunTicksSync(Timing.TickRate * 15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(TemperatureOf(hero), Is.LessThan(HeatDamageLine), "Fifteen seconds away from the heat should cool them.");
        });

        await Pair.RunTicksSync(Timing.TickRate * 30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(TemperatureOf(hero), Is.LessThan(315f), "They should be nearly back to normal.");
        });
    }
}
