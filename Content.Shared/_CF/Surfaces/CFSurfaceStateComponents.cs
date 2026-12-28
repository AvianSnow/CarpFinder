using Content.Shared.CF.DamageTypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>On a puddle that does something to whoever stands in it, worked out again each time its liquid changes.</summary>
[RegisterComponent]
public sealed partial class CFHarmfulSurfaceComponent : Component
{
    /// <summary>The liquids in it that act, with enough of each to matter.</summary>
    [DataField]
    public List<ProtoId<CFSurfaceLiquidPrototype>> Liquids = new();

    [DataField]
    public TimeSpan NextCheck;
}

/// <summary>On a puddle with electricity running through it.</summary>
[RegisterComponent]
public sealed partial class CFElectrifiedSurfaceComponent : Component
{
    [DataField]
    public TimeSpan Until;

    /// <summary>Who made it so: a kill by it is theirs.</summary>
    [DataField]
    public EntityUid? Cause;

    /// <summary>The sparks drawn on it.</summary>
    [DataField]
    public EntityUid? Visual;

    [DataField]
    public TimeSpan NextCheck;
}

/// <summary>On a puddle with ice in it: when it melts by itself.</summary>
[RegisterComponent]
public sealed partial class CFFrozenSurfaceComponent : Component
{
    [DataField]
    public TimeSpan MeltsAt;

    [DataField]
    public EntityUid? Visual;
}

/// <summary>
/// Flames on one tile, fed by a liquid that burned. They never spread and never burn the floor away, unlike
/// <c>CFFire</c>.
/// </summary>
[RegisterComponent]
public sealed partial class CFSurfaceFireComponent : Component
{
    [DataField]
    public TimeSpan Until;

    [DataField]
    public EntityUid? Cause;

    /// <summary>What is about to go off in it, a moment after it caught, and when. Put out sooner, it does not.</summary>
    [DataField]
    public ProtoId<CFSurfaceLiquidPrototype>? Blast;

    [DataField]
    public TimeSpan BlastAt;

    /// <summary>How much water lay under it as it caught. More than that puts it out.</summary>
    [DataField]
    public float WaterAtStart;

    [DataField]
    public TimeSpan NextCheck;
}

/// <summary>On a creature: when each kind of surface can act on it again, so crossing four tiles of acid burns once.</summary>
[RegisterComponent]
public sealed partial class CFSurfaceContactComponent : Component
{
    [DataField]
    public Dictionary<string, TimeSpan> Next = new();
}
