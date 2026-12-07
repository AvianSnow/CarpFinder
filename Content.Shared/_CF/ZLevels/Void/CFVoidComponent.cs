using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.ZLevels.Void;

/// <summary>
/// A map whose open sky drops into the void. Anything loose over a spot with no floor, on no grid, and with no level
/// below it to fall to, is lost: an item at once, a creature after <see cref="Grace"/> to get back and a try at
/// Grab an Edge. Every sky map has it (<c>CFSkyWorld</c>). A planet with a biome never drops anything.
/// <see cref="CFVoidSystem"/> runs it.
/// </summary>
[RegisterComponent]
public sealed partial class CFVoidComponent : Component
{
    /// <summary>How long a creature over the void has to get back before it must grab the edge.</summary>
    [DataField]
    public TimeSpan Grace = TimeSpan.FromSeconds(2);

    /// <summary>The Reflex DC of Grab an Edge. 10 is the untrained simple DC.</summary>
    [DataField]
    public int GrabDc = 10;

    /// <summary>How far away the floor a successful grab pulls the creature onto can be.</summary>
    [DataField]
    public float LeapFeet = 10;
}

/// <summary>
/// A body over the void. Until <see cref="Slipping"/> it is only watched: something thrown, leaping or flying comes down
/// first. A slipping creature walks as on solid ground, so it can step back, until <see cref="SlipEnds"/>. The
/// component goes once the body is over a floor again.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class CFVoidSlipComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Slipping;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SlipEnds;

    [DataField]
    public int GrabDc = 10;

    [DataField]
    public float LeapFeet = 10;
}

/// <summary>A body falling into the void. It is deleted at <see cref="Gone"/>, with all it carries.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFVoidFallingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Gone;
}

/// <summary>
/// Something mapped standing where it should, over a tile with no floor, such as a cliff face hung over the sky. The
/// engine cannot anchor anything to an empty tile, so it would be left loose and pushed away. This keeps it static
/// where it was put.
/// </summary>
[RegisterComponent]
public sealed partial class CFHoldsPlaceComponent : Component;
