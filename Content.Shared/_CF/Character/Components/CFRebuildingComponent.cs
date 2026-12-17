namespace Content.Shared.CF.Character;

/// <summary>
/// On a character while its build is run again on the same body, as the Phylactery does to send it back to level 1.
/// A grant that hands out an item does nothing while it is there: the character still has the one it got the first
/// time, and a second would be free gear.
/// </summary>
[RegisterComponent]
public sealed partial class CFRebuildingComponent : Component;
