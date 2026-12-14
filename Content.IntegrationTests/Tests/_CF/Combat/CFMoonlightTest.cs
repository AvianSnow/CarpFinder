using System;
using Content.Shared.CF.Lighting;
using Content.Shared.Light.Components;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Moonlight lifts the night's light without making the night count as day.</summary>
[TestFixture]
[TestOf(typeof(CFLightSystem))]
public sealed class CFMoonlightTest
{
    [Test]
    public void MoonlightIsStillNight()
    {
        var cycle = new LightCycleComponent
        {
            Duration = TimeSpan.FromMinutes(30),
            MinLightLevel = CFLightSystem.Moonlight,
        };
        var noon = (float) cycle.Duration.TotalSeconds / 2;

        Assert.Multiple(() =>
        {
            Assert.That(cycle.MinLightLevel, Is.GreaterThan(0f), "Night is never black.");
            Assert.That(CFLightSystem.IsDaylight(cycle, 0f), Is.False, "Midnight under the moon is still night.");
            Assert.That(CFLightSystem.IsDaylight(cycle, noon), Is.True, "Noon is day.");
            Assert.That(cycle.ClipLight / 2, Is.GreaterThan(cycle.MinLightLevel), "Moonlight is well under daylight.");
        });
    }
}
