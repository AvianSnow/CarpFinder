using Content.Shared.Bed.Sleep;

namespace Content.Server.CF.GOAP.Camp;

/// <summary>Transient state of one tribe member. Hunger, thirst and the next chat stay with society.</summary>
[RegisterComponent]
public sealed partial class CFCampComponent : Component
{
    [ViewVariables] public float Rest;
    [ViewVariables] public float WakeAt;
    [ViewVariables] public TimeSpan LastUpdate;
    [ViewVariables] public TimeSpan RestAfter;
    [ViewVariables] public TimeSpan TalkAfter;
    [ViewVariables] public string? Offer;
    [ViewVariables] public EntityUid? Bed;
    [ViewVariables] public EntityUid? Partner;

    // Identity matters. A spell or a player may start another sleep between thinks.
    public SleepingComponent? Nap;
    public EntityUid Tribe;
    public bool Speaker;
    public bool Accepted;
    public int Turn;
    public string Topic = string.Empty;
    public TimeSpan NextLine;
    public TimeSpan Deadline;
}
