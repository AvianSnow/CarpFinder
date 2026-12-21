namespace Content.Shared.CF.Companions;

/// <summary>Pet body armor. Kind names one of the barding profiles in CFPetMath.</summary>
[RegisterComponent]
public sealed partial class CFBardingComponent : Component
{
    [DataField]
    public string Kind = "light";

    [DataField]
    public bool FitsRat;
}
