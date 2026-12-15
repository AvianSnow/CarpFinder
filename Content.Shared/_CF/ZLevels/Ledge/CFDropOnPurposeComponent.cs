namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// It means to go down the opening it is over, as a companion following its master down a hole does. It gets no ledge
/// grace and does not Grab an Edge: it falls at once. Server only: the creature's AI adds it while it drops.
/// </summary>
[RegisterComponent]
public sealed partial class CFDropOnPurposeComponent : Component;
