using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Quests;

/// <summary>A run of footprints Seek found, from the seeker toward a quest's next thing. Drawn only where it is sent.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestFootprintsEvent(List<NetCoordinates> points) : EntityEventArgs
{
    public readonly List<NetCoordinates> Points = points;
}

/// <summary>Something a quest wants, close to the spot Sought: it sparkles for a moment.</summary>
[Serializable, NetSerializable]
public sealed class CFQuestGlintEvent(NetCoordinates at) : EntityEventArgs
{
    public readonly NetCoordinates At = at;
}
