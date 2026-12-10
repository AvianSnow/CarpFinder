using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Lobby.UI.Body;
using Content.Client.CF.Stylesheets;
using Content.Client.CF.UserInterface.Controls;
using Content.Client.CF.UserInterface.PopOut;
using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;
using Content.Shared.Preferences;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// The lobby in Starlight's layout: nothing grey behind the chat, cards that follow the lobby opacity setting,
/// and character setup in a window over it.
/// </summary>
[TestFixture]
[TestOf(typeof(LobbyGui))]
public sealed class CFLobbyTest : GameTest
{
    [Test]
    public async Task NothingIsDrawnBehindTheLobbyChat()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var lobby = new LobbyGui();
            ui.RootControl.AddChild(lobby);
            try
            {
                lobby.Measure(new Vector2(1920, 1080));
                lobby.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1920, 1080)));

                var chat = Descendants<ChatBox>(lobby).Single();
                for (var parent = chat.Parent; parent != null && parent != lobby; parent = parent.Parent)
                {
                    Assert.That(parent, Is.Not.InstanceOf<PanelContainer>(),
                        "Only the chat's own panel is drawn, so its opacity setting shows the lobby art.");
                }

                Assert.That(chat.Width, Is.GreaterThan(250f), "The chat column has room.");
            }
            finally
            {
                lobby.Orphan();
            }
        });
    }

    [Test]
    public async Task TheCardsFollowTheLobbyOpacity()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var old = cfg.GetCVar(CFCVars.LobbyOpacity);

        try
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.LobbyOpacity, 0.5f));
            await Client.WaitRunTicks(2);

            await Client.WaitAssertion(() =>
            {
                var lobby = new LobbyGui();
                ui.RootControl.AddChild(lobby);
                try
                {
                    lobby.Measure(new Vector2(1920, 1080));
                    var cards = Descendants<PanelContainer>(lobby)
                        .Where(p => p.HasStyleClass(CFStyleClass.LobbyCard))
                        .ToList();
                    Assert.That(cards, Is.Not.Empty);

                    foreach (var card in cards)
                    {
                        Assert.That(card.TryGetStyleProperty<StyleBox>(PanelContainer.StylePropertyPanel, out var box), Is.True);
                        Assert.That(box, Is.InstanceOf<StyleBoxFlat>());
                        Assert.That(((StyleBoxFlat) box).BackgroundColor.A, Is.EqualTo(0.5f).Within(0.01f));
                    }
                }
                finally
                {
                    lobby.Orphan();
                }
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.LobbyOpacity, old));
            await Client.WaitRunTicks(2);
        }
    }

    [Test]
    public async Task CustomizeOpensAWindow()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();

        await Client.WaitPost(() => ui.GetUIController<LobbyUIController>().OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        await Client.WaitAssertion(() =>
        {
            var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                .SingleOrDefault(w => Descendants<CharacterSetupGui>(w).Any());
            Assert.That(window, Is.Not.Null, "Character setup opens as a window.");
            Assert.That(window!.IsOpen, Is.True);

            var gui = Descendants<CharacterSetupGui>(window).Single();
            Assert.That(gui.HeaderBar.Visible, Is.False, "The window's own title and close button stand in for it.");

            window.Close();
            if (window.IsOpen)
            {
                // The character on the test server counts as changed, so closing asks to save first.
                var savePanel = ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault();
                Assert.That(savePanel, Is.Not.Null, "A window with unsaved changes asks before it closes.");
                savePanel!.Close();
                ui.GetUIController<LobbyUIController>().CloseCharacterSetupWindow();
            }

            Assert.That(window.IsOpen, Is.False);
            Assert.That(gui.Parent, Is.Not.SameAs(window.Contents), "The gui is taken back, not disposed with it.");
            Assert.That(gui.HeaderBar.Visible, Is.True);
        });
    }

    [Test]
    public async Task TheWindowPopsOutToTheDesktopAndComesBack()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        CharacterSetupGui gui = null!;
        CFPopOutWindow window = null!;
        await Client.WaitAssertion(() =>
        {
            window = ui.WindowRoot.Children.OfType<CFPopOutWindow>()
                .Single(w => Descendants<CharacterSetupGui>(w).Any());
            gui = Descendants<CharacterSetupGui>(window).Single();

            window.PopOut();

            Assert.That(window.IsOpen, Is.False, "The in-game window is gone.");
            Assert.That(window.IsPoppedOut, Is.True);
            Assert.That(gui.Disposed, Is.False, "The same editor moved over, with its state.");
            Assert.That(gui.Root, Is.Not.Null.And.Not.SameAs(ui.RootControl), "It is in a desktop window of its own.");
            Assert.That(gui.HeaderBar.Visible, Is.True, "A desktop window has no title bar of ours, so the header is back.");

            // Customize again must not open a second editor.
            controller.OpenCharacterSetupWindow();
            Assert.That(ui.WindowRoot.Children.OfType<CFPopOutWindow>().Any(w => w.IsOpen), Is.False);
            Assert.That(gui.Root, Is.Not.SameAs(ui.RootControl));
        });

        await Client.WaitPost(() => controller.CloseCharacterSetupWindow());
        await Client.WaitRunTicks(2);

        await Client.WaitAssertion(() =>
        {
            Assert.That(window.IsPoppedOut, Is.False, "Closing shuts the desktop window too.");
            Assert.That(gui.Disposed, Is.False, "The editor is taken back, not lost with the desktop window.");
            // With a lobby screen up it waits there; this client has none, so it waits with no parent.
            Assert.That(gui.Root, Is.Null.Or.SameAs(ui.RootControl), "It left the desktop window.");

            // And it opens in game again.
            controller.OpenCharacterSetupWindow();
            var again = ui.WindowRoot.Children.OfType<CFPopOutWindow>()
                .Single(w => Descendants<CharacterSetupGui>(w).Any());
            Assert.That(Descendants<CharacterSetupGui>(again).Single(), Is.SameAs(gui));
            controller.CloseCharacterSetupWindow();
        });
    }

    [Test]
    public async Task TheEditorHasAnAppearanceTabAndBodySprites()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var editor = Descendants<HumanoidProfileEditor>(window).Single();

                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("CF-Kobold"), 0);

                // Name, age, sex, pronouns and size: two segmented rows, and four boxes for name, age, height and weight.
                var appearance = editor.AppearanceContent;
                Assert.That(Descendants<CFSegmentedButtons>(appearance).Count(), Is.EqualTo(2), "Sex and pronouns.");
                Assert.That(Descendants<LineEdit>(appearance).Count(), Is.EqualTo(4), "Name, age, height and weight.");
                Assert.That(Descendants<OptionButton>(appearance), Is.Empty, "Voice and spawn priority went elsewhere.");
                Assert.That(Descendants<Slider>(appearance).Count(), Is.EqualTo(2), "Height and weight.");

                Assert.That(editor.BodySpriteOptions.Select(s => s.Id),
                    Is.EquivalentTo(new[] { "CF-Kobold", "CF-Kobold-Animal", "CF-Kobold-Reptilian" }));

                var nephilim = HumanoidCharacterProfile.DefaultWithSpecies("CF-Kobold")
                    .WithCFBuild(new CFCharacterBuildData { Heritage = "Nephilim" });
                editor.SetProfile(nephilim, 0);
                Assert.That(editor.BodySpriteOptions.Select(s => s.Id), Does.Contain("CF-Kobold-Infernal"),
                    "A heritage opens up its own body sprites.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }
    }

    [Test]
    public async Task AcceptingShowsTheOtherTabsAtOnce()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var editor = Descendants<HumanoidProfileEditor>(window).Single();
                var tabs = Descendants<TabContainer>(editor).First();

                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), 0);
                var hidden = Enumerable.Range(0, tabs.ChildCount).Count(i => !tabs.GetTabVisible(i));
                Assert.That(hidden, Is.GreaterThan(0), "An unfinished character sees only Appearance and Body.");
                editor.Measure(new Vector2(1200, 720));
                editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1200, 720)));

                var prototypes = Client.ResolveDependency<IPrototypeManager>();
                var hero = CFPremadeHeroes.CreateProfile(prototypes, Client.ResolveDependency<MarkingManager>(),
                    prototypes.Index(new ProtoId<CFPremadeHeroPrototype>("Valeros")));
                editor.SetProfile(hero, 0);

                Assert.That(tabs.GetTabVisible(2), Is.True, "A finished character gets the shop and the rest.");
                // Its tab buttons are only laid out on a measure: without one they kept the old row,
                // and the new tabs could not be clicked until another tab was.
                Assert.That(tabs.IsMeasureValid, Is.False, "Showing the tabs lays the tab row out again.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }
    }

    [Test]
    public async Task TheBodyButtonGivesTheBodyTabTheWholeWidth()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var editor = Descendants<HumanoidProfileEditor>(window).Single();
                var tabs = Descendants<TabContainer>(editor).First();
                var body = Descendants<CFBodyTab>(editor).Single();
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), 0);
                Assert.That(editor.LookFooter.Visible, Is.False, "No Accept on the Body tab opened by hand.");

                editor.ShowBodyTab();
                Assert.That(editor.BodyFocused, Is.True);
                Assert.That(tabs.CurrentTab, Is.EqualTo(body.GetPositionInParent()));
                var summary = Descendants<PanelContainer>(editor).Single(p => p.Name == "CharacterBuilderSummaryPanel");
                Assert.That(summary.Visible, Is.False, "The ABCJ panel makes way.");
                Assert.That(editor.LookFooter.Visible, Is.True, "Accept is under the tab.");

                // Back and forth between Appearance and Body keeps the wide view, Accept and all.
                for (var i = 0; i < 3; i++)
                {
                    tabs.CurrentTab = 0;
                    editor.Measure(new Vector2(1200, 720));
                    editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1200, 720)));
                    Assert.That(summary.Visible, Is.False, "Appearance keeps the wide view.");
                    Assert.That(editor.LookFooter.Visible, Is.True, "Accept is under Appearance too.");

                    tabs.CurrentTab = body.GetPositionInParent();
                    editor.Measure(new Vector2(1200, 720));
                    editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1200, 720)));
                    Assert.That(summary.Visible, Is.False);
                    Assert.That(editor.LookFooter.Visible, Is.True);
                }

                editor.LeaveBodyFocus();
                Assert.That(summary.Visible, Is.True, "Accept brings the ABCJ panel back.");
                Assert.That(tabs.CurrentTab, Is.Zero, "And the tab that was open before.");
                Assert.That(editor.LookFooter.Visible, Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }
    }

    [Test]
    public async Task TheExpandButtonGivesTheTabsTheWholeWindow()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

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
                var header = Descendants<BoxContainer>(editor).Single(b => b.Name == "CharacterBuilderHeader");
                var summary = Descendants<PanelContainer>(editor).Single(p => p.Name == "CharacterBuilderSummaryPanel");
                var tabs = Descendants<TabContainer>(editor).First();
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), 0);
                controller.ShowCharacterList(true, remember: false);
                Assert.That(header.Visible && summary.Visible && gui.CharacterList.Visible, Is.True);

                editor.SetTabsExpanded(true);
                Assert.That(editor.TabsExpanded, Is.True);
                Assert.That(header.Visible, Is.False, "The header makes way.");
                Assert.That(summary.Visible, Is.False, "The ABCJ panel makes way.");
                Assert.That(gui.CharacterList.Visible, Is.False, "The character list makes way.");
                var save = Descendants<Button>(editor).Single(b => b.Name == "SaveButton");
                Assert.That(save.VisibleInTree, Is.True, "Save stays in reach, beside the tabs.");

                // The tabs take the room: wider than the window less the ABCJ panel.
                editor.Measure(new Vector2(1200, 720));
                editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1200, 720)));
                Assert.That(tabs.Width, Is.GreaterThan(1200 - summary.MinWidth));

                // Leaving the Body button's wide view keeps the tabs expanded.
                editor.ShowBodyTab();
                editor.LeaveBodyFocus();
                Assert.That(summary.Visible, Is.False, "The ABCJ panel stays hidden while the tabs fill the window.");

                editor.SetTabsExpanded(false);
                Assert.That(header.Visible, Is.True);
                Assert.That(summary.Visible, Is.True);
                Assert.That(save.VisibleInTree, Is.True, "Save is back in the header.");
                Assert.That(Ancestors(save).Contains(header), Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }
    }

    [Test]
    public async Task TheAppearanceTabShowsTheBodyLarge()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var editor = Descendants<HumanoidProfileEditor>(window).Single();
                var tabs = Descendants<TabContainer>(editor).First();
                var body = Descendants<CFBodyTab>(editor).Single();
                var appearance = Descendants<PanelContainer>(editor).Single(p => p.Name == "AppearancePreview");
                var header = Descendants<PanelContainer>(editor).Single(p => p.Name == "SpriteViewer");
                var sprite = Descendants<ProfilePreviewSpriteView>(editor).Single();
                var clothes = Descendants<Button>(editor).Single(b => b.Name == "ShowClothes");
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), 0);

                tabs.CurrentTab = 0;
                Assert.That(Ancestors(sprite).Contains(appearance), Is.True, "The body is on the Appearance tab.");
                Assert.That(Ancestors(clothes).Contains(appearance), Is.True, "With Show clothes and the arrows.");
                Assert.That(sprite.Scale.X, Is.EqualTo(7), "As large as the Body tab draws it.");
                Assert.That(header.Visible, Is.False, "The header does not show it twice.");

                tabs.CurrentTab = body.GetPositionInParent();
                Assert.That(Ancestors(sprite).Contains(header), Is.True, "Other tabs have it back in the header.");
                Assert.That(sprite.Scale.X, Is.EqualTo(3));

                tabs.CurrentTab = 0;
                Assert.That(Ancestors(sprite).Contains(appearance), Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }
    }

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
            yield return parent;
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
