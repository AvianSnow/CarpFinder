using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Actions;

/// <summary>A gap one tile deep, crossed only from an adjacent tile to the one directly opposite.</summary>
[RegisterComponent]
public sealed partial class CFSqueezePassageComponent : Component
{
    [DataField] public int Dc = 15;
}

[Serializable, NetSerializable]
public sealed partial class CFSqueezeDoAfterEvent : DoAfterEvent
{
    [DataField] public bool SecondHalf;

    public override DoAfterEvent Clone() => new CFSqueezeDoAfterEvent { SecondHalf = SecondHalf };
}
