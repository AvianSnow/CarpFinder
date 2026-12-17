using Content.Client.CF.Airship;
using Content.IntegrationTests.Tests.CF.Adventure;
using System.Numerics;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// The offset a climbing airship writes on a sprite aboard must move it by its world push on screen, whatever way the
/// engine turns that kind of sprite: with the ship, snapped to a quarter turn on screen, or against the camera. A
/// wrong turn makes loose things aboard slide across the deck as the ship scales.
/// </summary>
[TestFixture]
[TestOf(typeof(CFAirshipSpritePush))]
public sealed class CFAirshipSpritePushTest
{
    private static readonly Vector2 Push = new(1f, 0f);

    private static void AssertNear(Vector2 expected, Vector2 actual)
    {
        Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-4f), $"X of {actual}");
        Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(1e-4f), $"Y of {actual}");
    }

    [Test]
    public void AFixtureTurnedWithTheShipIsPushedInItsOwnFrame()
    {
        // A ship turned a quarter, its camera turned to match: the engine turns the sprite by its world rotation.
        var local = CFAirshipSpritePush.Local(Push, Angle.FromDegrees(90), Angle.FromDegrees(-90), false, false);
        AssertNear(new Angle(Angle.FromDegrees(-90)).RotateVec(Push), local);
    }

    [Test]
    public void ASpriteWithNoRotationIsPushedAgainstTheCamera()
    {
        // The engine draws it turned by minus the eye's rotation, so the offset is turned by the eye's rotation first.
        var local = CFAirshipSpritePush.Local(Push, Angle.FromDegrees(90), Angle.FromDegrees(-90), true, false);
        AssertNear(Angle.FromDegrees(-90).RotateVec(Push), local);
        Assert.That(local, Is.Not.EqualTo(Push), "Pushing it in world space would point it the wrong way under a turned camera");
    }

    [Test]
    public void ASpriteSnappedToCardinalsIsPushedByWhatIsLeftOfItsTurn()
    {
        // On screen it is at 0 degrees (90 world, -90 eye), so it snaps by nothing... and at 90 world, 0 eye, by a quarter.
        var onScreenUpright = CFAirshipSpritePush.Local(Push, Angle.FromDegrees(90), Angle.FromDegrees(-90), false, true);
        AssertNear(Angle.FromDegrees(-90).RotateVec(Push), onScreenUpright);

        var snapped = CFAirshipSpritePush.Local(Push, Angle.FromDegrees(90), Angle.Zero, false, true);
        AssertNear(Push, snapped);
    }

    [Test]
    public void EveryKindLandsOnItsWorldPush()
    {
        // Put back through the engine's own turn, each kind is moved by exactly its world push.
        foreach (var world in new[] { 0.0, 30.0, 90.0, 200.0 })
        foreach (var eye in new[] { 0.0, -90.0, 45.0 })
        foreach (var noRotation in new[] { false, true })
        foreach (var snap in new[] { false, true })
        {
            var worldRot = Angle.FromDegrees(world);
            var eyeRot = Angle.FromDegrees(eye);
            var local = CFAirshipSpritePush.Local(Push, worldRot, eyeRot, noRotation, snap);
            var drawn = CFAirshipSpritePush.EngineTurn(worldRot, eyeRot, noRotation, snap).RotateVec(local);
            AssertNear(Push, drawn);
        }
    }
}
