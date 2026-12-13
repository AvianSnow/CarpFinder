using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// An adventure an airship can set course for, listed on the airship navigator.
/// A random one is built fresh from a <see cref="Planet"/> each time; a player-made one loads its <see cref="Map"/>.
/// Give it one or the other.
/// </summary>
[Prototype("adventure")]
public sealed partial class CFAdventurePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>One line on the navigator about what waits there.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>The party level it is meant for. A random adventure's encounters are built for it.</summary>
    [DataField(required: true)]
    public int Level = 1;

    /// <summary>A random adventure: the kind of planet to build.</summary>
    [DataField]
    public ProtoId<CFPlanetSitePrototype>? Planet;

    /// <summary>
    /// A random adventure's site, in place of the one its <see cref="Planet"/> names: a crypt or a forest on the same
    /// ground. Left out, the planet's own site is built.
    /// </summary>
    [DataField]
    public ProtoId<CFAdventureSitePrototype>? Site;

    /// <summary>
    /// A random adventure built as a small planet below: the airship arrives in open sky over hills and trees, and the
    /// site may go down under the ground. Left out, the old flat planet is built.
    /// </summary>
    [DataField]
    public CFVoyageWorld? World;

    /// <summary>A player-made adventure: the map file to load.</summary>
    [DataField]
    public ResPath? Map;

    /// <summary>
    /// A player-made adventure's floors above its <see cref="Map"/>, at depth 1, 2 and up, in order.
    /// They are linked with the ground into one z-network, so stairs, ladders and holes reach them.
    /// </summary>
    [DataField]
    public List<ResPath> MapsAbove = new();

    /// <summary>Floors below its <see cref="Map"/>, deepest first, as a gameMap's <c>CFStationZLevels</c> lists them.</summary>
    [DataField]
    public List<ResPath> MapsBelow = new();

    /// <summary>
    /// Where the airship lands on a player-made map whose ground is the map itself (a planet), as map coordinates.
    /// A <c>CFAirshipLanding</c> marker on the map wins over this. On a sky map with islands the airship arrives
    /// beside the largest island instead, and can fly from there.
    /// </summary>
    [DataField]
    public Vector2 Landing;

    public CFAdventureKind Kind => Map != null ? CFAdventureKind.PlayerMade : CFAdventureKind.Random;
}

public enum CFAdventureKind : byte
{
    Random,
    PlayerMade,
}

/// <summary>Where an airship lands on a player-made map. Place one when mapping an adventure.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFAirshipLandingComponent : Component;

/// <summary>
/// A mooring on a home map. At map init the airship saved at <see cref="Path"/> is loaded with the middle of its
/// tiles on this marker, turned as the marker is turned. Its bow is the grid's north, so a marker turned 90 degrees
/// puts the bow west. Place one in the editor at a dock: the editor never inits the map, so no ship appears there.
/// </summary>
[RegisterComponent]
public sealed partial class CFAirshipBerthComponent : Component
{
    [DataField(required: true)]
    public ResPath Path;

    /// <summary>The airship this berth moored. Not saved.</summary>
    [ViewVariables]
    public EntityUid? Airship;
}
