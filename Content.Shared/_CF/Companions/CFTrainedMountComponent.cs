using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Companions;

/// <summary>A trained riding animal placed by a mapper. It has no bonded owner.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFTrainedMountComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CFPetPrototype> Animal;

    [AutoNetworkedField]
    public bool Waiting;

    public EntityUid? Action;
    public EntityUid? Leap;
    public EntityUid? Strike;
    public TimeSpan Until;
    public float Feet;
    public bool Resting;
}

[RegisterComponent]
public sealed partial class CFCommandMountActionComponent : Component;

[RegisterComponent]
public sealed partial class CFCommandLeapActionComponent : Component;

[RegisterComponent]
public sealed partial class CFCommandStrikeActionComponent : Component;
