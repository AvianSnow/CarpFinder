using Robust.Shared.GameStates;

namespace Content.Shared.CF.ZLevels.Ledge;

/// <summary>
/// A creature over an opening to the level below. While it is here and not <see cref="Expired"/> its z-gravity is off:
/// for the moment before its Reflex save is rolled, for as long as it is in the air over the opening (leaping, thrown),
/// and for good when it is <see cref="Forever"/>. The component stays, <see cref="Expired"/>, while it falls, so
/// crossing more of the opening asks for no second save, and goes once it is over floor.
/// <see cref="CFLedgeGraceSystem"/> runs it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CFLedgeGraceComponent : Component
{
    /// <summary>The save failed, or there was none to make: gravity is back and it falls.</summary>
    [DataField, AutoNetworkedField]
    public bool Expired;

    /// <summary>A Flying creature: it never falls through an opening.</summary>
    [DataField, AutoNetworkedField]
    public bool Forever;
}
