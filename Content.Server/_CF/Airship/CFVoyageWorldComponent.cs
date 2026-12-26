using Robust.Shared.Map;

namespace Content.Server.CF.Airship;

/// <summary>
/// On the map an airship's voyage goes to: whose voyage it is, so the world is thrown away even when that airship never
/// comes home (<see cref="CFVoyageCleanupSystem"/>).
/// </summary>
[RegisterComponent]
public sealed partial class CFVoyageWorldComponent : Component
{
    /// <summary>The navigator that had the world made.</summary>
    [ViewVariables]
    public EntityUid Navigator;

    /// <summary>The z-network linking the world's levels, if it has more than one.</summary>
    [ViewVariables]
    public EntityUid? Network;

    /// <summary>Where the airship left from: a ghost still here is put there when the world goes.</summary>
    [ViewVariables]
    public EntityCoordinates Home;

    /// <summary>Since when no living player character has been here or aboard. Null while someone is.</summary>
    [ViewVariables]
    public TimeSpan? EmptySince;

    /// <summary>Since when every player character here or aboard has been dead. Null while one lives or none is here.</summary>
    [ViewVariables]
    public TimeSpan? FallenSince;

    /// <summary>How long the world waits with nobody in it, so a crew can come back for its dead.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan AbandonAfter = TimeSpan.FromMinutes(15);

    /// <summary>How long the airship waits once every hero there is dead before it carries them home.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan FallenAfter = TimeSpan.FromSeconds(30);
}
