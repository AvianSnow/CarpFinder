using System.Numerics;

namespace Content.Client.CF.Adventure;

/// <summary>
/// Turns a climbing airship's world push into the offset a sprite needs. A sprite's offset is turned with the sprite
/// as the engine draws it (<c>SpriteSystem.RenderSprite</c>): by its world rotation, by what is left after snapping
/// to a quarter turn on screen for a sprite that snaps to cardinals, or by minus the eye's rotation for one with no
/// rotation. Crates, benches, chairs and mobs are the last two kinds, so aboard a turned ship, whose camera is turned,
/// a push turned by the world rotation alone moved them the wrong way and they slid across the deck.
/// </summary>
public static class CFAirshipSpritePush
{
    /// <summary>The angle the engine turns this sprite's offset by when it draws it.</summary>
    public static Angle EngineTurn(Angle worldRotation, Angle eyeRotation, bool noRotation, bool snapCardinals)
    {
        if (noRotation)
            return -eyeRotation;

        if (!snapCardinals)
            return worldRotation;

        var onScreen = (worldRotation + eyeRotation).Reduced().FlipPositive();
        return worldRotation - onScreen.RoundToCardinalAngle();
    }

    /// <summary>The sprite offset that moves this sprite by <paramref name="worldPush"/> on the drawn deck.</summary>
    public static Vector2 Local(Vector2 worldPush, Angle worldRotation, Angle eyeRotation, bool noRotation,
        bool snapCardinals)
    {
        return (-EngineTurn(worldRotation, eyeRotation, noRotation, snapCardinals)).RotateVec(worldPush);
    }
}
