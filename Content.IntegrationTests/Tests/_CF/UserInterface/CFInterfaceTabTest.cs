using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Options.UI;
using Content.Client.CF.Options.UI.Tabs;
using Content.Client.Options.UI;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>The Interface tab of the options menu lays its sections out one under another, none over another.</summary>
[TestFixture]
[TestOf(typeof(CFInterfaceTab))]
public sealed class CFInterfaceTabTest : GameTest
{
    [Test]
    public async Task TheAirshipAndLobbySectionsComeAfterChatAndOverlapNothing()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var tab = new CFInterfaceTab();
            ui.RootControl.AddChild(tab);
            try
            {
                var size = new Vector2(700, 1600);
                tab.Measure(size);
                tab.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

                var theme = Descendants<CFStyleThemePicker>(tab).Single();
                var chat = Descendants<OptionSlider>(tab).First();
                var airships = Descendants<CheckBox>(tab)
                    .Single(c => c.Text == Loc.GetString("cf-options-airship-shrink"));
                var lobby = Descendants<OptionSlider>(tab).Last();

                Assert.Multiple(() =>
                {
                    Assert.That(airships.GlobalPosition.Y, Is.GreaterThanOrEqualTo(theme.GlobalPosition.Y + theme.Height),
                        "The airship setting is not drawn over the colour theme.");
                    Assert.That(airships.GlobalPosition.Y, Is.GreaterThan(chat.GlobalPosition.Y + chat.Height),
                        "The airship setting comes after the chat settings.");
                    Assert.That(lobby.GlobalPosition.Y, Is.GreaterThan(airships.GlobalPosition.Y + airships.Height),
                        "The lobby setting comes after the airship one.");
                });
            }
            finally
            {
                ui.RootControl.RemoveChild(tab);
            }
        });
    }

    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T match)
                yield return match;

            foreach (var inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }
}
