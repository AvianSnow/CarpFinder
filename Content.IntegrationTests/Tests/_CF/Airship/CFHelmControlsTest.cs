using Content.Client.CF.Airship;
using Content.IntegrationTests.Tests.CF.Adventure;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>The helm's level arrows and speed buttons build, fit the nav screen's side panel and start in Cruise.</summary>
[TestFixture]
[TestOf(typeof(CFHelmControls))]
public sealed class CFHelmControlsTest : GameTest
{
    /// <summary>The width stock's nav screen gives its right-hand panel.</summary>
    private const float PanelWidth = 256f;

    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task TheButtonsFitThePanelAndStartInCruise()
    {
        await Client.WaitAssertion(() =>
        {
            var helm = new CFHelmControls();
            helm.Measure(new Vector2(PanelWidth, 4000f));
            helm.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(PanelWidth, helm.DesiredSize.Y)));

            Assert.Multiple(() =>
            {
                Assert.That(helm.DesiredSize.X, Is.LessThanOrEqualTo(PanelWidth + 0.5f), "It asks for no more than the panel is wide.");

                foreach (var button in new[] { helm.UpButton, helm.DownButton, helm.LandButton, helm.DockingButton, helm.CruiseButton, helm.FullButton })
                {
                    var right = button.GlobalPosition.X - helm.GlobalPosition.X + button.Width;
                    Assert.That(right, Is.LessThanOrEqualTo(PanelWidth + 0.5f), $"{button.Text} is inside the panel.");
                    Assert.That(button.Width, Is.GreaterThan(20f), $"{button.Text} has room.");
                }

                Assert.That(helm.CruiseButton.Pressed, "A ship starts in Cruise.");
                Assert.That(helm.DockingButton.Pressed, Is.False);
                Assert.That(helm.FullButton.Pressed, Is.False);

                // With no helm to send from, nothing can be pressed.
                Assert.That(helm.UpButton.Disabled);
                Assert.That(helm.DockingButton.Disabled);
                Assert.That(helm.LandButton.Disabled);
                Assert.That(helm.LandButton.Text, Is.EqualTo(Robust.Shared.Localization.Loc.GetString("cf-helm-land")), "Off the ground the button lands.");
                Assert.That(helm.LevelLabel.Text, Is.EqualTo(Robust.Shared.Localization.Loc.GetString("cf-helm-no-levels")));
            });
        });
    }
}
