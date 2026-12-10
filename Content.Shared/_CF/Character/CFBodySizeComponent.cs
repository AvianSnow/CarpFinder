using Robust.Shared.GameStates;

namespace Content.Shared.CF.Character;

/// <summary>
/// How big a character's body is drawn, from the Height and Width of its build (<see cref="CFBodySize"/>).
/// The client scales the sprite by it; nothing else reads it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CFBodySizeComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Height = 1f;

    [DataField, AutoNetworkedField]
    public float Width = 1f;
}
