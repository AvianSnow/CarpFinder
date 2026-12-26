using Robust.Shared.Network;

namespace Content.Server.CF.WorldSending;

/// <summary>
/// On the main map of a world that is only sent to the players on it: an adventure's. See <see cref="CFWorldSendingSystem"/>.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class CFHiddenWorldComponent : Component
{
    /// <summary>The world's maps, in the order they are sent, then its z-network, then its grids.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Maps = new();

    /// <summary>The z-network naming the maps. It is sent after them all, because it means nothing without them.</summary>
    [ViewVariables]
    public EntityUid? Network;

    [ViewVariables]
    public readonly HashSet<EntityUid> Grids = new();

    /// <summary>What each player who has been on the world is sent of it. It grows a piece at a time.</summary>
    [ViewVariables]
    public readonly Dictionary<NetUserId, HashSet<EntityUid>> Sent = new();
}

/// <summary>On every map of such a world: which one it belongs to.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class CFHiddenMapComponent : Component
{
    [ViewVariables]
    public EntityUid World;
}
