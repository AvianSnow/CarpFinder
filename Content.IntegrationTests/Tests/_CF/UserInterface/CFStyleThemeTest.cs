using Content.Shared.CF.Stylesheets;
using System.Linq;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Content.Client.CF.Hud;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// Every UI theme builds, its textures are there, and choosing one restyles the interface.
/// </summary>
[TestFixture]
[TestOf(typeof(CFStyleThemePrototype))]
public sealed class CFStyleThemeTest : GameTest
{
    [Test]
    public async Task EveryThemeBuilds()
    {
        await Client.WaitAssertion(() =>
        {
            var protos = Client.ResolveDependency<IPrototypeManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var manager = (StylesheetManager) Client.ResolveDependency<IStylesheetManager>();

            Assert.That(manager.UnusedSheetlets, Is.Empty, "Every sheetlet is part of a sheet.");

            var themes = protos.EnumeratePrototypes<CFStyleThemePrototype>().ToList();
            Assert.That(themes, Has.Count.GreaterThan(1));
            Assert.That(themes.MinBy(t => t.Order).ID, Is.EqualTo(CFCVars.StyleTheme.DefaultValue),
                "The default theme comes first in the list.");

            foreach (var theme in themes)
            {
                foreach (var box in new[] { theme.Window, theme.Header, theme.Button })
                {
                    if (box == null)
                        continue;

                    Assert.That(resources.ContentFileExists(box.Texture), Is.True,
                        $"{theme.ID} names {box.Texture}, which is not there.");
                }

                if (theme.Hud is { } hud)
                    Assert.That(protos.HasIndex<CFStyleThemePrototype>(hud), Is.True, $"{theme.ID} names an unknown HUD theme.");

                var sheet = new NanotrasenStylesheet(
                    new Content.Client.CF.Stylesheets.CFStyleTheme(theme, theme.Accent ?? Robust.Shared.Maths.Color.White),
                    manager);
                Assert.That(sheet.Stylesheet, Is.Not.Null, $"{theme.ID} builds a sheet.");
            }
        });
    }

    /// <summary>
    /// A picture inside an RSI folder loads from source and is missing from a packaged client, which packs the folder.
    /// </summary>
    [Test]
    public async Task EverySkinHasItsPictures()
    {
        await Client.WaitAssertion(() =>
        {
            var protos = Client.ResolveDependency<IPrototypeManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "Hearthwood", "RoyalBlue", "Journal" })
                {
                    Assert.That(protos.Index<CFStyleThemePrototype>(id).Skin, Is.Not.Null, id);
                }

                foreach (var theme in protos.EnumeratePrototypes<CFStyleThemePrototype>())
                {
                    if (theme.Skin is not { } skin)
                        continue;

                    foreach (var box in new[]
                             {
                                 theme.Window, theme.Header, theme.Button, skin.Frame, skin.Small, skin.ButtonPressed,
                                 skin.Tab, skin.TabActive, skin.Slot, skin.Selected,
                             })
                    {
                        if (box == null)
                            continue;

                        Assert.That(resources.ContentFileExists(box.Texture), $"{theme.ID}: {box.Texture}");
                        Assert.That(box.Texture.ToString(), Does.Not.Contain(".rsi/"), theme.ID);
                    }

                    foreach (var phase in Enum.GetValues<CFSkyPhase>())
                    {
                        foreach (var weather in Enum.GetValues<CFSkyWeather>())
                        {
                            var sky = $"/Textures/_CF/Interface/Pack/Weather/{skin.Sky}_{CFSkyPanel.Picture(phase, weather)}.png";
                            Assert.That(resources.ContentFileExists(new ResPath(sky)), $"{theme.ID}: {sky}");
                        }
                    }
                }
            });
        });
    }

    /// <summary>The engine draws rich text light grey, which a light theme has to darken.</summary>
    [Test]
    [TestCase("Hearthwood", false)]
    [TestCase("Journal", true)]
    public async Task RichTextIsDarkOnALightTheme(string theme, bool dark)
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var old = cfg.GetCVar(CFCVars.StyleTheme);
        try
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.StyleTheme, theme));
            await Client.WaitRunTicks(2);
            await Client.WaitAssertion(() =>
            {
                var plain = new RichTextLabel();
                var paper = new RichTextLabel { StyleClasses = { "PaperWrittenText" } };
                ui.StateRoot.AddChild(plain);
                ui.StateRoot.AddChild(paper);
                plain.ForceRunStyleUpdate();
                paper.ForceRunStyleUpdate();
                Assert.That(plain.ActualModulateSelf.R, dark ? Is.LessThan(0.6f) : Is.EqualTo(1f));
                Assert.That(paper.ActualModulateSelf, Is.EqualTo(Color.White), "A paper keeps its own ink.");
                plain.Orphan();
                paper.Orphan();
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.StyleTheme, old));
            await Client.WaitRunTicks(2);
        }
    }

    [Test]
    public async Task ChoosingAThemeRestylesTheInterface()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var manager = (StylesheetManager) Client.ResolveDependency<IStylesheetManager>();
        var old = cfg.GetCVar(CFCVars.StyleTheme);

        try
        {
            Robust.Client.UserInterface.Stylesheet before = null;
            await Client.WaitPost(() =>
            {
                before = ui.Stylesheet;
                cfg.SetCVar(CFCVars.StyleTheme, "Paper");
            });
            await Client.WaitRunTicks(2);

            await Client.WaitAssertion(() =>
            {
                Assert.That(manager.CurrentTheme?.Proto.ID, Is.EqualTo("Paper"));
                Assert.That(ui.Stylesheet, Is.Not.SameAs(before), "The interface has the new sheet.");
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.StyleTheme, old));
            await Client.WaitRunTicks(2);
        }
    }
}
