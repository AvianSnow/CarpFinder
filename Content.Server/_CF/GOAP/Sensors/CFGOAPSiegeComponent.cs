namespace Content.Server.CF.GOAP.Sensors;

/// <summary>
/// A creature sent against one thing, such as the raiders a quest's ward draws (<c>CFQuestBoardSystem</c>). While that
/// thing lives it is the creature's target above any other it sees, and when it cannot see it, it goes to where it
/// stands. The thing must be a living creature to be attacked: a ward is built as one.
/// </summary>
[RegisterComponent]
public sealed partial class CFGOAPSiegeComponent : Component
{
    [ViewVariables]
    public EntityUid Target;
}
