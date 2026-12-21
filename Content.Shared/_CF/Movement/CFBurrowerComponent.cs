using Robust.Shared.GameStates;

namespace Content.Shared.CF.Movement;

/// <summary>Show disturbed earth while moving over soil. Pair with SpriteMovement on the creature.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFBurrowerComponent : Component;
