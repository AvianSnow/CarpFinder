using Content.Server.CF.Adventure;

namespace Content.Server.CF.Airship;

/// <summary>
/// On an airship grid with wings (<see cref="Content.Shared.CF.Airship.CFAirshipWingComponent"/>) adding to its
/// thrust. It is there so the wings' turning force can be put back after stock works the ship's out again.
/// </summary>
[RegisterComponent]
public sealed partial class CFWingedShipComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> Wings = new();
}
