using Robust.Shared.GameStates;

namespace Content.Shared.CF.Planet;

/// <summary>
/// On the surface map of the planet below the castle: a map that is its own grid, whose ground is generated region by
/// region (<c>CFPlanetBelowSystem</c>). An airship sinking onto it sets down as on a planet's biome.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFPlanetGroundComponent : Component;
