namespace Content.Shared.CF.Planet;

/// <summary>
/// On a level of open sky high over the ground: a creature that falls into it from above has <see cref="Feet"/> more
/// added to its fall when it lands (<see cref="CFLongFallComponent"/>). The levels themselves are only a few apart.
/// </summary>
[RegisterComponent]
public sealed partial class CFLongDropComponent : Component
{
    [DataField]
    public int Feet = 200;
}
