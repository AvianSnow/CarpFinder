using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// A floating island grid that gets a cliff face round its rim at map init: a straight piece beside each edge tile, and
/// pieces for its outer and inner corners. Each piece stands on the island tile at the edge and draws one tile out,
/// over the open sky, since nothing can stand where there is no floor. It is only for show: nothing collides with it.
/// The pieces are made in <c>CFIslandCliffsSystem</c>, so a map edited in the mapping editor, where map init does not
/// run, shows no cliffs until it is loaded into a round.
/// </summary>
[RegisterComponent]
public sealed partial class CFIslandCliffsComponent : Component
{
    /// <summary>A straight edge. Unrotated, the island is to its north and the face hangs south of it.</summary>
    [DataField]
    public EntProtoId Straight = "CFIslandCliff";

    /// <summary>An outer corner. Unrotated, the island is to its north-west.</summary>
    [DataField]
    public EntProtoId OuterCorner = "CFIslandCliffOuterCorner";

    /// <summary>An inner corner, where the sky cuts into the island. Unrotated, the island is to its south and east.</summary>
    [DataField]
    public EntProtoId InnerCorner = "CFIslandCliffInnerCorner";
}
