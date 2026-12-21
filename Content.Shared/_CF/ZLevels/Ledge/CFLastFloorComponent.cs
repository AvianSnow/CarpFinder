using Robust.Shared.Map;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// What the server keeps about a creature and the openings it meets (<see cref="CFLedgeGraceSystem"/>): where it last
/// stood, how long it is steady after catching itself, and whether it has chosen to drop. Runtime state only: none of
/// it is saved with a map, and none is sent to clients.
/// </summary>
[RegisterComponent]
public sealed partial class CFLastFloorComponent : Component
{
    /// <summary>The middle of the last floor tile it stood on, which is where it is put back when it catches itself.</summary>
    [ViewVariables]
    public EntityCoordinates Floor;

    /// <summary>Until then it is held at the edge of a hole with no new roll: it has just caught itself.</summary>
    [ViewVariables]
    public TimeSpan SteadyUntil;

    /// <summary>Until then the next hole it steps into is one it means to go down: no save. Spent by that drop.</summary>
    [ViewVariables]
    public TimeSpan DropUntil;
}
