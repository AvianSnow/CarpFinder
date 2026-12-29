namespace Content.Shared.CF.Algorithms;

/// <summary>
/// On a creature inside something: a closet, a bag, a hand. Such a creature is in no physics tree, so
/// <see cref="CFSpatialQuerySystem"/> keeps these few apart rather than opening every container it passes.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class CFContainedCreatureComponent : Component;
