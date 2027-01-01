using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Companions;

/// <summary>Clicking the Call companion button on the alerts panel.</summary>
public sealed partial class CFCallCompanionAlertEvent : BaseAlertEvent;

/// <summary>The call has run its time.</summary>
[Serializable, NetSerializable]
public sealed partial class CFCallCompanionDoAfterEvent : DoAfterEvent
{
    [DataField]
    public CFPetKind Kind;

    public CFCallCompanionDoAfterEvent(CFPetKind kind)
    {
        Kind = kind;
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Server to one player: choose your pet. Carries what it could be and what the lobby had picked, if anything.</summary>
[Serializable, NetSerializable]
public sealed class CFOfferCompanionEvent(CFPetKind kind, List<string> options, string picked, string name) : EntityEventArgs
{
    public readonly CFPetKind Kind = kind;
    public readonly List<string> Options = options;
    public readonly string Picked = picked;
    public readonly string Name = name;
}

/// <summary>The player's choice. It comes from a client: the server checks all of it.</summary>
[Serializable, NetSerializable]
public sealed class CFChooseCompanionEvent(CFPetKind kind, string pet, string name) : EntityEventArgs
{
    public readonly CFPetKind Kind = kind;
    public readonly string Pet = pet;
    public readonly string Name = name;
}
