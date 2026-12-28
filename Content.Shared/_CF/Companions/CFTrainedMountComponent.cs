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

    /// <summary>What each trainer has taught it to do without a check (Train Animal). Server only.</summary>
    public Dictionary<EntityUid, HashSet<CFAnimalOrder>> Lessons = new();
}

/// <summary>What an animal can be told, or taught, to do.</summary>
public enum CFAnimalOrder : byte
{
    Stay,
    LieDown,
    Stand,
    Seek,
    Stride,
    Leap,
    Strike,
}

[RegisterComponent]
public sealed partial class CFCommandMountActionComponent : Component;

[RegisterComponent]
public sealed partial class CFCommandLeapActionComponent : Component;

[RegisterComponent]
public sealed partial class CFCommandStrikeActionComponent : Component;
