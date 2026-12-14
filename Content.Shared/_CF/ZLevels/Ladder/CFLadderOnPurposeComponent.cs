namespace Content.Shared.CF.ZLevels.Ladder;

/// <summary>
/// A creature with no player that is crossing a ladder on purpose, as a companion following its master does. Only
/// then does the ladder read its AI's input as climbing, and let it slide down. Any other creature with no player
/// that walks into a ladder's wall stays where it is. Server only: the AI adds it while it crosses.
/// </summary>
[RegisterComponent]
public sealed partial class CFLadderOnPurposeComponent : Component;
