using System.Linq;
using Content.Client.CF.Hud;
using Content.Client.CF.UserInterface;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Content.Shared.HUD;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>The HUD theme setting decides how the HUD looks, and the colour theme how windows do.</summary>
[TestFixture]
[TestOf(typeof(CFHudPalette))]
public sealed class CFHudThemeTest : GameTest
{
    [Test]
    public async Task EveryHudThemeDrawsItsOwnSlots()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var protos = Client.ResolveDependency<IPrototypeManager>();
        var old = cfg.GetCVar(CVars.InterfaceTheme);
        try
        {
            var themes = protos.EnumeratePrototypes<HudThemePrototype>().ToList();
            Assert.That(themes.Select(theme => theme.ID), Does.Contain(CFHudPalette.CarpFinderTheme));
            foreach (var theme in themes)
            {
                await Client.WaitPost(() => cfg.SetCVar(CVars.InterfaceTheme, theme.ID));
                await Client.WaitRunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    var own = theme.ID == CFHudPalette.CarpFinderTheme;
                    Assert.That(ui.CurrentTheme.ID, Is.EqualTo(theme.ID));
                    Assert.That(CFHudPalette.Skin != null, Is.EqualTo(own), $"{theme.ID}: our pictures");
                    Assert.That(CFHudPalette.Theme!.Proto.ID, Is.EqualTo(own ? "Hearthwood" : "NanoTrasen"), theme.ID);
                    Assert.That(CFHudPalette.WindowTheme!.Proto.ID, Is.EqualTo("Hearthwood"), $"{theme.ID}: windows keep the colour theme");
                    Assert.That(CFHudPalette.OwnSheet == null, Is.EqualTo(own), $"{theme.ID}: the HUD's own sheet");
                    foreach (var picture in new[] { "Slots/belt", "SlotBackground", "slot_highlight", "item_status_left" })
                        Assert.That(ui.CurrentTheme.ResolveTextureOrNull(picture), Is.Not.Null, $"{theme.ID}: {picture}");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CVars.InterfaceTheme, old));
            await Client.WaitRunTicks(3);
        }
    }

    [Test]
    [TestCase("RoyalBlue", "RoyalBlue")]
    [TestCase("Journal", "Journal")]
    [TestCase("Void", "Hearthwood")]
    public async Task APictureColourThemeKeepsItsOwnHudFrames(string colours, string hud)
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var oldHud = cfg.GetCVar(CVars.InterfaceTheme);
        var oldColours = cfg.GetCVar(CFCVars.StyleTheme);
        try
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(CVars.InterfaceTheme, CFHudPalette.CarpFinderTheme);
                cfg.SetCVar(CFCVars.StyleTheme, colours);
            });
            await Client.WaitRunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CFHudPalette.Theme!.Proto.ID, Is.EqualTo(hud));
                Assert.That(CFHudPalette.WindowTheme!.Proto.ID, Is.EqualTo(colours));
                Assert.That(CFHudPalette.WindowCard().BorderColor.WithAlpha(1f),
                    Is.EqualTo(CFHudPalette.WindowTheme.Proto.Border.WithAlpha(1f)), "A card in a window has the window's colours.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(CVars.InterfaceTheme, oldHud);
                cfg.SetCVar(CFCVars.StyleTheme, oldColours);
            });
            await Client.WaitRunTicks(3);
        }
    }

    [Test]
    public async Task AHudThemeThatIsGoneIsCarpFinder()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var old = cfg.GetCVar(CVars.InterfaceTheme);
        try
        {
            await Client.WaitPost(() => cfg.SetCVar(CVars.InterfaceTheme, "NoSuchTheme"));
            await Client.WaitRunTicks(3);
            await Client.WaitAssertion(() => Assert.That(CFHudPalette.Skin, Is.Not.Null));
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CVars.InterfaceTheme, old));
            await Client.WaitRunTicks(3);
        }
    }

    /// <summary>What players get: our layout and theme, and once for those whose old settings were only the defaults.</summary>
    [Test]
    [TestCase(0, "Default", "SS14DefaultTheme", "CarpFinder", "CFCarpFinderTheme")]
    [TestCase(0, "Default", "", "CarpFinder", "CFCarpFinderTheme")]
    [TestCase(0, "Rack", "SS14AshenTheme", "Rack", "SS14AshenTheme")]
    [TestCase(1, "Default", "SS14DefaultTheme", "Default", "SS14DefaultTheme")]
    public async Task TheOldDefaultMovesToCarpFinderOnce(int revision, string layout, string theme, string newLayout, string newTheme)
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var (oldRevision, oldLayout, oldTheme) =
            (cfg.GetCVar(CFCVars.HudRevision), cfg.GetCVar(CCVars.UILayout), cfg.GetCVar(CVars.InterfaceTheme));
        try
        {
            await Client.WaitAssertion(() =>
            {
                cfg.SetCVar(CFCVars.HudRevision, revision);
                cfg.SetCVar(CCVars.UILayout, layout);
                cfg.SetCVar(CVars.InterfaceTheme, theme);
                CFHudDefaults.Apply(cfg);
                Assert.That(cfg.GetCVar(CCVars.UILayout), Is.EqualTo(newLayout));
                Assert.That(cfg.GetCVar(CVars.InterfaceTheme), Is.EqualTo(newTheme));
                Assert.That(cfg.GetCVar(CFCVars.HudRevision), Is.EqualTo(1));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(CFCVars.HudRevision, oldRevision);
                cfg.SetCVar(CCVars.UILayout, oldLayout);
                cfg.SetCVar(CVars.InterfaceTheme, oldTheme);
            });
            await Client.WaitRunTicks(3);
        }
    }

    [Test]
    public async Task ANewPlayerStartsWithCarpFinder()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CCVars.UILayout.DefaultValue, Is.EqualTo(nameof(ScreenType.CarpFinder)));
            Assert.That(cfg.GetCVar(CCVars.UILayout), Is.EqualTo(nameof(ScreenType.CarpFinder)));
            Assert.That(cfg.GetCVar(CVars.InterfaceTheme), Is.EqualTo(CFHudPalette.CarpFinderTheme));
        });
    }
}
