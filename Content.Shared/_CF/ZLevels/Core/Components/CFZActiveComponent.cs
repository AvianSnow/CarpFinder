namespace Content.Shared.CF.ZLevels.Core.Components;

/// <summary>
/// CarpFinder: marks a <see cref="CFZPhysicsComponent"/> body whose vertical physics is being stepped. Added when the
/// body wakes and removed when it settles. Being a component, the step finds awake bodies with an entity query,
/// which skips paused maps, instead of a list that had to be searched on every move.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class CFZActiveComponent : Component;
