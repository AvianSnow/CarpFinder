using Content.Shared.CF.Adventure;

namespace Content.Shared.CF.Airship;

/// <summary>
/// An airship wing that steers the ship it is anchored on: it pushes it forward, back, left and right, whichever way
/// the wing faces, and turns it as a gyroscope does. It needs no power and shows nothing while it works. It is meant
/// for a small airship, which then needs no thrusters or gyroscope of its own. The pushing is done by
/// <c>CFAirshipWingSystem</c>, which adds to the totals stock's shuttle movement reads.
/// </summary>
[RegisterComponent]
public sealed partial class CFAirshipWingComponent : Component
{
    /// <summary>Force in each of the four directions: a tenth of what a thruster gives in one.</summary>
    [DataField]
    public float Thrust = 16000f;

    /// <summary>Turning force, before the small-ship scale stock gyroscopes use: a fortieth of a gyroscope's.</summary>
    [DataField]
    public float AngularThrust = 80000f;

    /// <summary>Below this inertia, turning force shrinks with the ship's inertia, as a stock gyroscope's does.</summary>
    [DataField]
    public float InertiaThreshold = 850000f;

    /// <summary>The ship the wing is adding to now, if any.</summary>
    [ViewVariables]
    public EntityUid? Ship;

    /// <summary>The turning force the wing added last, so the same amount is taken away again.</summary>
    [ViewVariables]
    public float AppliedAngular;
}
