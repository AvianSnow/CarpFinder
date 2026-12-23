namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFLeadingDanceComponent : Component;

/// <summary>Raised on the dancer. Zero feet cancels an earlier offer without offering another move.</summary>
[ByRefEvent]
public readonly record struct CFLeadingDanceMoveEvent(EntityUid Target, EntityUid Source, int Feet, bool Paired);
