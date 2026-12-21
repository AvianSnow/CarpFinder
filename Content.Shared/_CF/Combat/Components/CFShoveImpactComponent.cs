using System.Numerics;

namespace Content.Shared.CF.Combat;

/// <summary>Tracks the short impulse of one Powerful Shove, including against a wall already touching the target.</summary>
[RegisterComponent]
public sealed partial class CFShoveImpactComponent : Component
{
    public EntityUid Source;
    public Vector2 Direction;
    public Vector2 Start;
    public float Distance;
    public TimeSpan Expires;
}
