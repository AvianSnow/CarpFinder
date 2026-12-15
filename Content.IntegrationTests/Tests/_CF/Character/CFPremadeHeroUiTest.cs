using System.Numerics;
using Content.Client.CF.Lobby.UI.PremadeHeroes;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A premade hero's Play button sits under its text and inside the window, however narrow the window.</summary>
[TestFixture]
[TestOf(typeof(CFPremadeHeroRow))]
public sealed class CFPremadeHeroUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task TheButtonIsUnderTheTextAndInsideTheRow()
    {
        await Client.WaitAssertion(() =>
        {
            var (_, wideButton, _, wide) = Build(4000f);
            var buttonWidth = wideButton.Width;

            foreach (var width in new[] { 600f, 420f, 260f })
            {
                // A new row for each width: a control only measures again on a real frame (ss14rules.md).
                var (row, button, label, height) = Build(width);

                Assert.Multiple(() =>
                {
                    Assert.That(button.Position.Y, Is.GreaterThanOrEqualTo(label.Position.Y + label.Height - 0.5f),
                        $"At {width} wide the button is below the text.");
                    Assert.That(button.Position.X + button.Width, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the button is inside the row.");
                    Assert.That(button.Width, Is.EqualTo(buttonWidth).Within(0.5f),
                        $"At {width} wide the button keeps its full width.");
                    Assert.That(label.Width, Is.LessThanOrEqualTo(width + 0.5f),
                        $"At {width} wide the text is no wider than the row.");
                    Assert.That(height, Is.GreaterThan(wide),
                        $"At {width} wide the text wraps onto more lines than in a wide row.");
                    Assert.That(row.Height, Is.GreaterThanOrEqualTo(button.Position.Y + button.Height - 0.5f),
                        $"At {width} wide the row is tall enough for the button.");
                });
            }
        });
    }

    private static (CFPremadeHeroRow Row, Button Button, RichTextLabel Label, float Height) Build(float width)
    {
        var label = new RichTextLabel();
        label.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("cf-premade-aldous-summary")));
        var button = new Button { Text = Loc.GetString("cf-premade-add", ("name", "Sylvaine")), MinWidth = 130 };
        var row = new CFPremadeHeroRow(label, button);

        row.Measure(new Vector2(width, 4000f));
        row.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, row.DesiredSize.Y)));
        return (row, button, label, row.Height);
    }
}
