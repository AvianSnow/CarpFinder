using Content.Server.CF.Adventure;
using Robust.Shared.Network;

namespace Content.Server.CF.Airship;

/// <summary>
/// On an airship a player called at an airship yard console: who called it. While it exists that player can call
/// no other. Not saved: it lasts the round.
/// </summary>
[RegisterComponent]
public sealed partial class CFCalledAirshipComponent : Component
{
    [ViewVariables]
    public NetUserId Player;
}
