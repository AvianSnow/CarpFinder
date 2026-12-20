using Robust.Shared.Prototypes;

namespace Content.Server.CF.Fishing;

[RegisterComponent]
public sealed partial class CFFishingRodComponent : Component
{
    [DataField]
    public float Range = 4f;

    [DataField]
    public float WaitMin = 6f;

    [DataField]
    public float WaitMax = 14f;

    [DataField]
    public float BiteWindow = 5f;

    [DataField]
    public List<EntProtoId> Bait = new() { "CFFoodBreadSlice", "CFFoodCheeseSlice" };

    [DataField]
    public List<EntProtoId> Fish = new() { "CFLakeBass", "CFLakeCatfish" };

    [DataField]
    public bool Baited;

    public EntityUid? Fisher;
    public EntityUid? Float;
    public TimeSpan NextCheck;
    public TimeSpan BiteAt;
    public TimeSpan? EscapeAt;
}

[RegisterComponent]
public sealed partial class CFCaughtFishComponent : Component
{
    [DataField]
    public int MinLength = 15;

    [DataField]
    public int MaxLength = 55;

    [DataField]
    public int Length;
}
