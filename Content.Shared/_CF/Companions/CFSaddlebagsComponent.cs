using Robust.Shared.GameStates;

namespace Content.Shared.CF.Companions;

/// <summary>
/// Saddlebags a pet wears on its back. Anyone who could not harm the pet can open them from its right-click menu,
/// without stripping them off first.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFSaddlebagsComponent : Component;
