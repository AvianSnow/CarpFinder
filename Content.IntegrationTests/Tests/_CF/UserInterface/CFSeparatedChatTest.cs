using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// The separated chat is as wide as the setting, keeps every top bar button however narrow, and fades with the
/// chat opacity setting.
/// </summary>
[TestFixture]
[TestOf(typeof(SeparatedChatGameScreen))]
public sealed class CFSeparatedChatTest : GameTest
{
    [Test]
    public async Task TheChatFollowsItsSettings()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var old = cfg.GetCVar(CFCVars.ChatSeparatedMinWidth);

        try
        {
            await Client.WaitAssertion(() =>
            {
                foreach (var width in new[] { 300, 610, 900 })
                {
                    // A new screen for each width: a control only measures again on a real frame (ss14rules.md).
                    cfg.SetCVar(CFCVars.ChatSeparatedMinWidth, width);
                    var screen = new SeparatedChatGameScreen();
                    ui.RootControl.AddChild(screen);
                    try
                    {
                        var panel = screen.FindControl<PanelContainer>("SeparatedChatPanel");
                        screen.Measure(new Vector2(1920, 1080));
                        screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1920, 1080)));

                        Assert.That(panel.Width, Is.EqualTo(width).Within(1f), $"The chat is {width} wide.");

                        var buttons = Descendants<MenuButton>(screen.TopBar).ToList();
                        Assert.That(buttons, Is.Not.Empty);
                        foreach (var button in buttons)
                        {
                            var right = button.GlobalPosition.X - panel.GlobalPosition.X + button.Width;
                            Assert.That(right, Is.LessThanOrEqualTo(width + 0.5f),
                                $"At {width} wide every top bar button is inside the chat.");
                        }

                        if (width == 300)
                            Assert.That(screen.TopBar.Height, Is.GreaterThan(64f * 1.5f), "A narrow chat wraps the top bar.");
                        if (width == 610)
                            Assert.That(screen.TopBar.Height, Is.LessThan(64f * 1.5f), "At the default the top bar is one row.");

                        screen.SetChatOpacity(0.25f);
                        Assert.That(panel.ModulateSelfOverride?.A, Is.EqualTo(0.25f).Within(0.01f),
                            "The panel round the chat fades.");

                        var chatPanel = Descendants<ChatBox>(screen).First().ChatWindowPanel;
                        Assert.That(chatPanel.HasStyleClass(ChatInputBox.StyleClassChatPanel), Is.True,
                            "The theme draws the chat's own background, so there is something to fade.");
                    }
                    finally
                    {
                        screen.Orphan();
                    }
                }
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CFCVars.ChatSeparatedMinWidth, old));
        }
    }

    /// <summary>
    /// On the default screen the game is behind the chat, so the theme must draw the chat a background of its own
    /// for the opacity setting to fade: stock had none until its old opacity code made one.
    /// </summary>
    [Test]
    public async Task TheDefaultChatHasABackgroundToFade()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var screen = new DefaultGameScreen();
            ui.RootControl.AddChild(screen);
            try
            {
                screen.Measure(new Vector2(1920, 1080));
                screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(1920, 1080)));

                var chat = Descendants<ChatBox>(screen).First().ChatWindowPanel;
                Assert.That(chat.TryGetStyleProperty<StyleBox>(PanelContainer.StylePropertyPanel, out var box), Is.True,
                    "The theme gives the chat a panel.");
                Assert.That(box, Is.InstanceOf<StyleBoxFlat>());
                Assert.That(((StyleBoxFlat) box).BackgroundColor.A, Is.GreaterThan(0.5f), "It is drawn, not empty.");
            }
            finally
            {
                screen.Orphan();
            }
        });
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
