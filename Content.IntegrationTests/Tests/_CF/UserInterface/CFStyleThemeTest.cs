using System.Linq;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Content.Shared.CF.UserInterface;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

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
