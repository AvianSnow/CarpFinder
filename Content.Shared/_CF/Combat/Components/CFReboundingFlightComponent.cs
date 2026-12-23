using Robust.Shared.Map;

namespace Content.Shared.CF.Combat;

/// <summary>Server state for one throw, removed when that same item stops flying.</summary>
[RegisterComponent]
public sealed partial class CFReboundingFlightComponent : Component
{
    public EntityUid Thrower;
    public int MapPenalty;
    public EntityUid? Second;
    public MapCoordinates FirstImpact;
    public bool Resolving;
}
