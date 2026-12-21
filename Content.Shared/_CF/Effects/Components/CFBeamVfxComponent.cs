using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Effects;

/// <summary>
/// On a spell or other source aimed at a creature: a line is drawn from the user to the creature it is aimed at,
/// and then on from each creature to the next one it reaches (<see cref="CFTargetingComponent.ExtraTargets"/>).
/// Only for show.
/// </summary>
[RegisterComponent]
public sealed partial class CFBeamVisualComponent : Component
{
    /// <summary>The line. It needs a <see cref="CFBeamVfxComponent"/>.</summary>
    [DataField(required: true)]
    public EntProtoId Beam;

    /// <summary>How long after one line the next one starts.</summary>
    [DataField]
    public float ChainDelay = 0.15f;
}

/// <summary>
/// A line between two points that plays through <see cref="States"/> once while it fades out. The entity stands
/// at the middle of the line, turned along it, and the client
/// tiles its sprite over <see cref="Length"/>. A line that follows two creatures is moved by the server and by each client.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFBeamVfxComponent : Component
{
    /// <summary>The sprite states to show, in order, each for an equal share of <see cref="Duration"/>.</summary>
    [DataField(required: true)]
    public List<string> States = new();

    /// <summary>Seconds from the line appearing to it being gone.</summary>
    [DataField]
    public float Duration = 1.2f;

    /// <summary>How long the line is, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Length;

    /// <summary>When it appears. Before that it is hidden.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StartsAt;

    /// <summary>The two creatures the line joins, when it follows them.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? From;

    [DataField, AutoNetworkedField]
    public EntityUid? To;

    /// <summary>The length the client last laid its sprite out for.</summary>
    [ViewVariables]
    public float BuiltLength;
}
