namespace Content.Shared.CF.Planet;

/// <summary>A creature falling through a long drop: the feet its landing adds, read and removed by the fall damage.</summary>
[RegisterComponent]
public sealed partial class CFLongFallComponent : Component
{
    [DataField]
    public int Feet;
}
