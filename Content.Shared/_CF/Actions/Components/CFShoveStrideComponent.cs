using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared.CF.Actions;

/// <summary>One optional Stride along the line of a successful Shove, server only.</summary>
[RegisterComponent]
public sealed partial class CFShoveStrideComponent : Component
{
    public EntityUid Target;
    public MapCoordinates Origin;
    public Vector2 TargetStart;
    public Vector2 Direction;
    public float Limit;
    public TimeSpan Expires;
    public TimeSpan ResolveAt;
    public bool Resolved;
    public bool Following;
}
