using Robust.Shared.Map;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// The middle of the last floor tile a creature stood on, where it is put back when it catches itself at the edge of
/// an opening (<see cref="CFLedgeGraceSystem"/>). Server only.
/// </summary>
[RegisterComponent]
public sealed partial class CFLastFloorComponent : Component
{
    [DataField]
    public EntityCoordinates Floor;
}
