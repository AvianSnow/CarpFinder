using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Paper;

/// <summary>A paper somebody wrote on long ago. Its text is set as it appears in the world, and stays as it was.</summary>
[RegisterComponent]
public sealed partial class CFWrittenPaperComponent : Component
{
    [DataField(required: true)]
    public LocId Text;
}
