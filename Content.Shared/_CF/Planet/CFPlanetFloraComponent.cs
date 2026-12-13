namespace Content.Shared.CF.Planet;

/// <summary>
/// On whatever the planet's ground generator spawned (trees, rocks, bushes, ore): an airship setting down crushes it
/// rather than being stopped by it.
/// </summary>
[RegisterComponent]
public sealed partial class CFPlanetFloraComponent : Component;
