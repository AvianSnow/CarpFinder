namespace Content.Shared.CF.Detection;

/// <summary>
/// Server memory of whether a player held Walk last tick. Walk is also the stealth key, so it follows
/// whatever the player has Walk bound to.
/// </summary>
[RegisterComponent]
public sealed partial class CFWalkStateComponent : Component
{
    public bool Walking;
}
