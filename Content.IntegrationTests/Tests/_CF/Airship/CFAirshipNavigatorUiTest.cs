using Content.Client.CF.Airship;
using Content.IntegrationTests.Tests.CF.Adventure;
using System.Numerics;
using Content.Client.Message;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>The navigator's rows keep their Set course button whole, however narrow the window.</summary>
[TestFixture]
public sealed class CFAirshipNavigatorUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    private const string LongText =
        "[bold]Meadow Warren[/bold]: Burrows beneath the grass, and something has been dragging livestock into them.";

    [Test]
    public async Task TheButtonKeepsItsSizeAndTheDescriptionWraps()
    {
        await Client.WaitAssertion(() =>
        {
            // The button's width with all the room it could want: a row far wider than any window.
            var (_, wideButton, wideLabel, wide) = Build(4000f);
            var buttonWidth = wideButton.Width;

            foreach (var width in new[] { 420f, 260f, 160f })
            {
                // A new row for each width: a control only measures again on a real frame (ss14rules.md).
                var (row, button, label, _) = Build(width);

                Assert.Multiple(() =>
                {
                    Assert.That(button.Width, Is.EqualTo(buttonWidth).Within(0.5f),
                        $"At {width} wide the button keeps its full width.");
                    Assert.That(button.Position.X + button.Width, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the button is inside the row.");
                    Assert.That(label.Width + button.Width, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the description only takes what is left.");
                    Assert.That(row.Height, Is.GreaterThan(wide),
                        $"At {width} wide the description wraps onto more lines than in a wide row.");
                });
            }

            Assert.That(wideLabel.Width, Is.GreaterThan(buttonWidth), "With room, the description is the wide part.");
        });
    }

    private static (CFAdventureRow Row, Button Button, RichTextLabel Label, float Height) Build(float width)
    {
        var label = new RichTextLabel();
        label.SetMarkup(LongText);
        var button = new Button { Text = "Set course" };
        var row = new CFAdventureRow(label, button);

        row.Measure(new Vector2(width, 4000f));
        row.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, row.DesiredSize.Y)));
        return (row, button, label, row.Height);
    }
}
