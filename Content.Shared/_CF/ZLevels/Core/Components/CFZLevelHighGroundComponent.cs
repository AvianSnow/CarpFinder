// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// Allows entities not to fall if they are above this entity at a higher level.
/// Think of it as the ability to walk on top of walls, for example.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFZLevelHighGroundComponent : Component
{
    /// <summary>
    /// Height profile points, forming a simple curve (0..1 by X, height by Y), from the high side to the low one.
    /// CarpFinder: the curve is laid between <see cref="Foot"/> and <see cref="Head"/>, eased. See <see cref="CFRampShape"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<float> HeightCurve = new()
    {
        1.05f,
        1.05f,
    };

    /// <summary>
    /// Forcibly attaches the entity to itself along the z-axis if the character descends smoothly.
    /// Needed for prevent falling from staircases.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Stick;

    /// <summary>
    /// We cant mapping entities rotated by 45 radians, so we just use this.
    /// La shitcode.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Corner;

    // CarpFinder: the four below come from the prototype on both sides, so they are not sent.

    /// <summary>A corner on the inside of a bend, high on two sides, not on the outside.</summary>
    [DataField]
    public bool Inner;

    /// <summary>
    /// How far from the low side the slope begins, in tiles. Up to here a body still walks on the ground it came from.
    /// </summary>
    [DataField]
    public float Foot;

    /// <summary>
    /// How far from the low side the slope ends. A body has to come up a whole level before the thin wall at the high side
    /// stops it, which for a big creature is near the middle of the tile.
    /// </summary>
    [DataField]
    public float Head = 1f;

    /// <summary>The Speed multiplier where the slope is steepest. It eases to 1 at the foot and on the top.</summary>
    [DataField]
    public float SlopeSpeed = 1f;
}
