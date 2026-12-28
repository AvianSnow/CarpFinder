namespace Content.Shared.CF.Surfaces;

/// <summary>
/// On every puddle: lets CarpFinder's systems hear its liquid change. Stock's <c>PuddleComponent</c> already has its one
/// listener for that.
/// </summary>
[RegisterComponent]
public sealed partial class CFSurfaceComponent : Component;
