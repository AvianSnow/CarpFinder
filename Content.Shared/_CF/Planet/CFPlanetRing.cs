using Robust.Shared.Serialization;

namespace Content.Shared.CF.Planet;

/// <summary>
/// A ring of the planet below: everything nearer the spot under the castle than <see cref="MaxDistance"/> tiles, and
/// beyond the ring before it, is of a level from <see cref="MinLevel"/> to <see cref="MaxLevel"/>, for everyone.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class CFPlanetRing
{
    [DataField]
    public float MaxDistance = float.MaxValue;

    [DataField]
    public int MinLevel;

    [DataField]
    public int MaxLevel;
}
