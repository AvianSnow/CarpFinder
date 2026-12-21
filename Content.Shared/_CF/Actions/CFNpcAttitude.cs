using Content.Shared.CF.Checks;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Actions;

/// <summary>A creature's current attitude toward a particular speaker, from Player Core, Diplomacy.</summary>
public enum CFNpcAttitude : byte
{
    Hostile,
    Unfriendly,
    Indifferent,
    Friendly,
    Helpful,
}

public static class CFNpcAttitudes
{
    public static CFNpcAttitude Impress(CFNpcAttitude before, CFDegree degree)
    {
        var steps = degree switch
        {
            CFDegree.CriticalSuccess => 2,
            CFDegree.Success => 1,
            CFDegree.CriticalFailure => -1,
            _ => 0,
        };

        return (CFNpcAttitude) Math.Clamp((int) before + steps, 0, (int) CFNpcAttitude.Helpful);
    }
}

[Serializable, NetSerializable]
public sealed partial class CFImpressDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFEmpathyDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFLieDoAfterEvent : DoAfterEvent
{
    [DataField] public bool ClaimInnocence;

    public override DoAfterEvent Clone() => new CFLieDoAfterEvent { ClaimInnocence = ClaimInnocence };
}

[Serializable, NetSerializable]
public sealed partial class CFGatherDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFDisguiseDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFConversationDoAfterEvent : DoAfterEvent
{
    [DataField] public bool Coerce;
    [DataField] public int PerformanceMinutes;
    [DataField] public List<NetEntity> Listeners = new();

    public override DoAfterEvent Clone() => new CFConversationDoAfterEvent
    {
        Coerce = Coerce,
        PerformanceMinutes = PerformanceMinutes,
        Listeners = new List<NetEntity>(Listeners),
    };
}
