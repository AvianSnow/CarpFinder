using System.Collections.Generic;
using Content.Client.CF.UserInterface;
using Content.IntegrationTests.Fixtures;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>On Automatic a small screen gets a UI scale of 75%. A scale the player picked stays.</summary>
[TestFixture]
[TestOf(typeof(CFSmallScreenScale))]
public sealed class CFSmallScreenScaleTest : GameTest
{
    [TestCase(1280, 800, 1f, 0f, 0.75f)]
    [TestCase(1366, 768, 1f, 0f, 0.75f)]
    [TestCase(1920, 1080, 1f, 0f, 1f)]
    [TestCase(1920, 1009, 1f, 0f, 1f)]
    [TestCase(1600, 900, 1f, 0f, 1f)]
    [TestCase(1280, 800, 1f, 1f, 1f)]
    [TestCase(2560, 1600, 2f, 0f, 0.75f)]
    [TestCase(800, 480, 1f, 0f, 0.5f)]
    public void ScaleFollowsTheWindow(int width, int height, float content, float chosen, float expected)
    {
        var window = new Vector2i(width, height);
        var (low, upper) = CFSmallScreenScale.Cutoffs(window, content, chosen);
        Assert.That(CFSmallScreenScale.ScaleFor(window, low, upper), Is.EqualTo(expected).Within(0.001f));
    }

    [Test]
    public async Task TheEngineTakesIt()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var scales = new List<float>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IClyde>().MainWindow.RenderTarget.Size.Y, Is.LessThan(CFSmallScreenScale.SmallHeight));
            var controller = ui.GetUIController<CFSmallScreenScale>();
            foreach (var chosen in new[] { 0f, 1f, 0.75f, 2f, 0f })
            {
                cfg.SetCVar(CVars.DisplayUIScale, chosen);
                controller.FrameUpdate(default);
                scales.Add(ui.RootControl.UIScale);
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(scales[0], Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(scales[1], Is.GreaterThan(0.85f), "Picked by the player: only what stock takes off a window this low.");
            Assert.That(scales[3], Is.GreaterThan(1.7f));
            Assert.That(scales[4], Is.EqualTo(0.75f).Within(0.001f), "Back to Automatic.");
        });
    }
}
