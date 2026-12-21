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
    public TimeSpan Until;
    public float Feet;
}

[RegisterComponent]
public sealed partial class CFCommandMountActionComponent : Component;
