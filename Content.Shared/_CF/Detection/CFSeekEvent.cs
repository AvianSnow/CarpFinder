using Robust.Shared.Map;

namespace Content.Shared.CF.Detection;

/// <summary>
/// Raised on everything when a player's own character has Sought round <see cref="Spot"/>, so other things can be
/// found by the same Seek. Server only. A companion or mount Seeking for someone raises nothing.
/// </summary>
[ByRefEvent]
public readonly record struct CFSeekEvent(EntityUid Seeker, MapCoordinates Spot);
