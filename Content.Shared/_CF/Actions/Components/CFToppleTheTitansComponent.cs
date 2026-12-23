using Robust.Shared.Map;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFToppleTheTitansComponent : Component;

/// <summary>The final Athletics roll and location at the instant a larger enemy fell.</summary>
[RegisterComponent]
public sealed partial class CFTopplePendingComponent : Component
{
    public EntityUid Action;
    public EntityUid Target;
    public MapCoordinates Center;
    public int D20;
    public int Total;
    public TimeSpan Expires;
}

/// <summary>Belongs to the creature so swapping action grants cannot bypass the frequency.</summary>
[RegisterComponent]
public sealed partial class CFToppleCooldownComponent : Component
{
    public TimeSpan Until;
}
