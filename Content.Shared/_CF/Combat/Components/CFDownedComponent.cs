using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.Combat;

/// <summary>
/// On a player character for as long as it is critical. <see cref="CFDyingSystem"/> uses it so that nobody lies there
/// for good.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFDownedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Since;

    /// <summary>Knocked out by nonlethal damage: it wakes by itself instead of rolling recovery checks.</summary>
    [DataField]
    public bool Nonlethal;
}
