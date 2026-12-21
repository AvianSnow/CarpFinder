using Content.Shared.CF.Planet;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// How a random adventure stands in its world, when it is built as a small planet below
/// (<c>CFPlanetBelowSystem.BuildVoyage</c>): how far under the ground its site goes, the building over the way down,
/// what of the site the world's hills and trees keep off, and the ground's own hills and trees.
/// </summary>
[DataDefinition]
public sealed partial class CFVoyageWorld
{
    /// <summary>Floors the site goes down, one on each level under the ground: 0 on the ground, 1 a cave, 3 a crypt.</summary>
    [DataField]
    public int Floors;

    /// <summary>Levels of open sky-and-hill above the ground, each a level grid for hills, storeys and tree crowns.</summary>
    [DataField]
    public int Above = 1;

    /// <summary>Levels of earth under the ground. At least <see cref="Floors"/>.</summary>
    [DataField]
    public int Below;

    /// <summary>The buildings the way down may stand in, one picked by the seed.</summary>
    [DataField]
    public List<CFDescentHall> Halls = new() { CFDescentHall.Mausoleum };

    /// <summary>What of a site on the ground the world's hills and trees keep off.</summary>
    [DataField]
    public CFVoyageKeep Keep = CFVoyageKeep.Whole;

    /// <summary>The ground's hills and trees, in place of the planet's.</summary>
    [DataField]
    public CFPlanetTerrainSettings? Terrain;
}

/// <summary>What of a site the world's hills and trees keep off.</summary>
public enum CFVoyageKeep : byte
{
    /// <summary>All of it, its bounds.</summary>
    Whole,

    /// <summary>
    /// Only where it laid or set anything and its rooms: a forest's clearings and trail. The world's trees grow round
    /// them, in place of the forest's own.
    /// </summary>
    Clearings,
}
