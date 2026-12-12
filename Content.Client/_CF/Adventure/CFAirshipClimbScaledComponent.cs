using System.Numerics;

namespace Content.Client.CF.Adventure;

/// <summary>
/// On an entity drawn aboard a climbing airship: the sprite's own scale and offset, and what
/// <see cref="CFAirshipClimbVisualsSystem"/> wrote over them this frame, so they can be put back exactly before the
/// next. It stays for the whole climb. Client-only.
/// </summary>
[RegisterComponent]
public sealed partial class CFAirshipClimbScaledComponent : Component
{
    /// <summary>The sprite's scale and offset as they would be with no climb.</summary>
    public Vector2 BaseScale = Vector2.One;
    public Vector2 BaseOffset;

    /// <summary>What the apply pass wrote. A sprite that no longer holds them was set by something else meanwhile.</summary>
    public Vector2 WrittenScale;
    public Vector2 WrittenOffset;

    /// <summary>The push in world space, for the camera of the player who owns this body.</summary>
    public Vector2 WorldPush;

    /// <summary>The scale the ship and this body are drawn at this frame, for the camera of the player who owns it.</summary>
    public float Factor = 1f;

    /// <summary>Whether the apply pass wrote the sprite this frame. One it did not reach is taken off.</summary>
    public bool Applied;
}
