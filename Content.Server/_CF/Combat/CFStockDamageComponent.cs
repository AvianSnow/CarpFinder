using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.CF.Combat;

/// <summary>Stock damage and healing a creature has taken this round, waiting to become CF damage and healing.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFStockDamageComponent : Component
{
    /// <summary>Stock damage by the CF damage type it becomes. In stock damage, not hit points.</summary>
    [DataField]
    public Dictionary<string, float> Pending = new();

    /// <summary>Stock healing, in stock damage.</summary>
    [DataField]
    public float Healing;

    /// <summary>Something arrived since the last round, so what is too little to count yet is kept.</summary>
    [DataField]
    public bool Fresh;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
