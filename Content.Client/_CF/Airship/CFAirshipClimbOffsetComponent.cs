using System.Numerics;

namespace Content.Client.CF.Airship;

/// <summary>One frame's sprite translation during a timed airship climb.</summary>
[RegisterComponent]
public sealed partial class CFAirshipClimbOffsetComponent : Component
{
    public Vector2 BaseOffset;
    public Vector2 WrittenOffset;
    public Vector2 WorldPush;
    public bool Applied;
}
