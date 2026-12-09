using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid.Markings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// Character setup on a small screen. A player on a Steam Deck, 1280 by 800, had feats and other pickers
/// cut off by the edge of the screen: every tab and every picker has to stay inside the window.
/// </summary>
[TestFixture]
[TestOf(typeof(HumanoidProfileEditor))]
public sealed class CFSmallScreenTest : GameTest
{
    /// <summary>
    /// A Steam Deck's screen, with the character list showing.
    /// </summary>
    [Test]
    public async Task EverythingFitsASteamDeck()
    {
        await CheckFits(new Vector2(1280, 800), listShown: true);
    }

    /// <summary>
    /// The same screen at 125% UI scale, with the character list hidden as it is once a character is picked.
    /// </summary>
    [Test]
    public async Task EverythingFitsASteamDeckAtALargerScale()
    {
        await CheckFits(new Vector2(1024, 640), listShown: false);
    }

    [Test]
    public async Task TheCharacterListHidesAndComesBack()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var controller = ui.GetUIController<LobbyUIController>();
        var old = cfg.GetCVar(CFCVars.CharacterListShown);

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var gui = Descendants<CharacterSetupGui>(window).Single();
                var editor = Descendants<HumanoidProfileEditor>(window).Single();
                var button = editor.CharacterListButton;

                controller.ShowCharacterList(true);
                Assert.That(gui.CharacterList.Visible, Is.True);
                Assert.That(gui.CharacterListDivider.Visible, Is.True);
                Assert.That(button.Pressed, Is.True, "The button is lit while the list shows.");

                controller.ShowCharacterList(false);
                Assert.That(gui.CharacterList.Visible, Is.False, "Hidden, the builder has the whole width.");
                Assert.That(gui.CharacterListDivider.Visible, Is.False);
                Assert.That(button.Pressed, Is.False);
                Assert.That(cfg.GetCVar(CFCVars.CharacterListShown), Is.False, "And it stays hidden next time.");

                controller.ShowCharacterList(true);
                Assert.That(gui.CharacterList.Visible, Is.True, "The button is the way back to the list.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
                cfg.SetCVar(CFCVars.CharacterListShown, old);
            });
        }
    }

    private async Task CheckFits(Vector2 screen, bool listShown)
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();
        var prototypes = Client.ResolveDependency<IPrototypeManager>();
        var markings = Client.ResolveDependency<MarkingManager>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        DefaultWindow window = null!;
        HumanoidProfileEditor editor = null!;
        TabContainer tabs = null!;
        var outside = new List<string>();

        try
        {
            await Client.WaitPost(() =>
            {
                window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                editor = Descendants<HumanoidProfileEditor>(window).Single();
                tabs = Descendants<TabContainer>(editor).First();

                // As the window is on that screen: filling it.
                window.SetSize = screen;
                LayoutContainer.SetPosition(window, Vector2.Zero);
                controller.ShowCharacterList(listShown, remember: false);
            });

            // The layout is only worked out on a real frame, so each state gets a few.
            async Task Check(string what, Action act)
            {
                await Client.WaitPost(act);
                await Client.WaitRunTicks(3);
                await Client.WaitPost(() =>
                {
                    var box = UIBox2.FromDimensions(window.GlobalPosition, window.Size);
                    FindOutside(window, box, what, outside);
                });
            }

            foreach (var hero in prototypes.EnumeratePrototypes<CFPremadeHeroPrototype>().OrderBy(h => h.ID))
            {
                await Check($"{hero.ID}", () => editor.SetProfile(CFPremadeHeroes.CreateProfile(prototypes, markings, hero), 0));

                for (var i = 0; i < tabs.ChildCount; i++)
                {
                    var tab = i;
                    await Check($"{hero.ID}, tab {tab}", () =>
                    {
                        if (tabs.GetTabVisible(tab))
                            tabs.CurrentTab = tab;
                    });
                }

                await Check($"{hero.ID}, ancestry", () =>
                {
                    tabs.CurrentTab = 0;
                    editor.ShowAncestrySelection();
                });
                await Check($"{hero.ID}, background", editor.ShowBackgroundSelection);
                await Check($"{hero.ID}, class", editor.ShowClassSelection);
                await Check($"{hero.ID}, heritage", editor.ShowHeritageSelection);
                await Check($"{hero.ID}, ancestry feat", () => editor.ShowAncestryFeatSelection(1));
                await Check($"{hero.ID}, class feat", () => editor.ShowClassFeatSelection(1));
                await Check($"{hero.ID}, job", editor.ShowJobSelection);
                await Check($"{hero.ID}, attribute boosts", editor.ShowBoostAssignment);
                await Check($"{hero.ID}, skill training", editor.ShowSkillTraining);
                await Check($"{hero.ID}, class skills", editor.ShowClassSkill);
                await Check($"{hero.ID}, languages", editor.ShowLanguages);
                await Client.WaitPost(editor.ClosePicker);
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }

        Assert.That(outside, Is.Empty,
            $"At {screen.X} by {screen.Y}, these are cut off by the edge of the window:\n{string.Join("\n", outside.Take(30))}");
    }

    /// <summary>
    /// Lists what reaches past the window's right or bottom edge. What is inside a scroll container can be
    /// scrolled to, so only the container itself is checked.
    /// </summary>
    private static void FindOutside(Control control, UIBox2 box, string what, List<string> outside)
    {
        foreach (var child in control.Children)
        {
            if (!child.Visible)
                continue;

            var rect = UIBox2.FromDimensions(child.GlobalPosition, child.Size);
            if (rect.Right > box.Right + 1 || rect.Bottom > box.Bottom + 1)
            {
                outside.Add($"{what}: {child.Name ?? child.GetType().Name} in {control.Name ?? control.GetType().Name}, "
                            + $"{MathF.Max(0, rect.Right - box.Right):0} past the right, {MathF.Max(0, rect.Bottom - box.Bottom):0} past the bottom");
                // Its children are out with it.
                continue;
            }

            if (child is ScrollContainer)
                continue;

            FindOutside(child, box, what, outside);
        }
    }

    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T found)
                yield return found;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }
}
