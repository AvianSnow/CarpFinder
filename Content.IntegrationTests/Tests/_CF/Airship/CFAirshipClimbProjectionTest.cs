using System.Numerics;
using Content.Client.CF.Airship;
using Content.Client.Viewport;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

[TestFixture]
[TestOf(typeof(CFAirshipClimbProjection))]
public sealed class CFAirshipClimbProjectionTest
{
    [TestCase(1, -1, 0f)]
    [TestCase(1, 2, 0.5f)]
    [TestCase(1, 5, 1f)]
    [TestCase(-1, -1, 1f)]
    [TestCase(-1, 2, 0.5f)]
    [TestCase(-1, 5, 0f)]
    [TestCase(3, 1, 0.75f)]
    [TestCase(-3, 1, 2.25f)]
    public void TimedClimbsStayBetweenDeckHeights(int offset, int seconds, float expected)
    {
        var climb = new CFAirshipClimbComponent
        {
            Offset = offset,
            Duration = TimeSpan.FromSeconds(4),
            EndsAt = TimeSpan.FromSeconds(4),
        };
        var now = TimeSpan.FromSeconds(seconds);
        Assert.That(CFAirshipClimbProjection.DeckHeight(now, climb), Is.EqualTo(expected));
        climb.PilotControlled = true;
        Assert.That(CFAirshipClimbProjection.DeckHeight(now, climb), Is.Zero);
    }

    [TestCase(0f, 1f)]
    [TestCase(0.8f, 1f)]
    [TestCase(1f, 1f)]
    [TestCase(1.5f, 0.5f)]
    [TestCase(2f, 0f)]
    public void SceneryStaysVisibleThroughTheFirstLevelAbove(float depth, float expected)
    {
        Assert.That(CFAirshipClimbProjection.SceneryOpacity(depth), Is.EqualTo(expected));
    }

    [TestCase(0)]
    [TestCase(35)]
    [TestCase(90)]
    [TestCase(-90)]
    public void EveryMapMovesOnlyAlongScreenY(int degrees)
    {
        var source = new Robust.Shared.Graphics.Eye
        {
            Position = new MapCoordinates(new Vector2(10f, -5f), new MapId(1)),
            Offset = new Vector2(0.25f, 0.125f),
            Rotation = Angle.FromDegrees(degrees),
            Zoom = new Vector2(0.75f),
        };
        source.GetViewMatrix(out var original, Vector2.One);
        foreach (var depth in new[] { -5f, -1f, -0.99999f, -0.5f, -0.00001f, 0f, 0.5f, 1f, 1.5f, 2f })
        {
            var pass = new ScalingViewport.ZEye(source, new MapId(2), -5f, depth, 2f);
            pass.GetViewMatrix(out var view, Vector2.One);
            Assert.That(pass.Zoom, Is.EqualTo(source.Zoom));
            // Widely separated points must have the same displacement, including at a level boundary.
            foreach (var point in new[] { Vector2.Zero, new Vector2(25f, 15f) })
            {
                var shift = Vector2.Transform(point, view) - Vector2.Transform(point, original);
                Assert.That(shift.X, Is.Zero.Within(0.00001f));
                Assert.That(shift.Y, Is.EqualTo(depth * CFSharedZLevelsSystem.ZLevelOffset * source.Scale.Y)
                    .Within(0.00001f));
            }
        }
    }
}
