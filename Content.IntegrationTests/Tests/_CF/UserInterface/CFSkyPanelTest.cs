using Content.Client.CF.Hud;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>Which picture of the sky the HUD shows.</summary>
[TestFixture]
[TestOf(typeof(CFSkyPanel))]
public sealed class CFSkyPanelTest
{
    [Test]
    [TestCase(0, CFSkyPhase.LateNight)]
    [TestCase(6, CFSkyPhase.Dawn)]
    [TestCase(12, CFSkyPhase.Noon)]
    [TestCase(16, CFSkyPhase.Afternoon)]
    [TestCase(20, CFSkyPhase.Dusk)]
    [TestCase(23, CFSkyPhase.Night)]
    public void TheHourPicksThePhase(double hour, CFSkyPhase phase)
    {
        Assert.That(CFSkyPanel.Phase(hour), Is.EqualTo(phase));
    }

    [Test]
    [TestCase(CFSkyPhase.LateNight, CFSkyWeather.Clear, "late_night")]
    [TestCase(CFSkyPhase.Noon, CFSkyWeather.Clear, "noon")]
    [TestCase(CFSkyPhase.Dawn, CFSkyWeather.Rain, "rain_dusk")]
    [TestCase(CFSkyPhase.Noon, CFSkyWeather.Storm, "storm_day")]
    [TestCase(CFSkyPhase.LateNight, CFSkyWeather.Cloudy, "cloudy_night")]
    public void BadWeatherHasThreePictures(CFSkyPhase phase, CFSkyWeather weather, string picture)
    {
        Assert.That(CFSkyPanel.Picture(phase, weather), Is.EqualTo(picture));
    }
}
