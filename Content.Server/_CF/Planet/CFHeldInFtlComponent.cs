namespace Content.Server.CF.Planet;

/// <summary>
/// On an airship kept in hyperspace until the world it flies to has been built.
/// </summary>
[RegisterComponent]
public sealed partial class CFHeldInFtlComponent : Component
{
    /// <summary>When the hold began.</summary>
    [DataField]
    public TimeSpan Since;

    /// <summary>Set once the cap was reached, so the warning is given once and the hold is not taken up again.</summary>
    [DataField]
    public bool GaveUp;
}
