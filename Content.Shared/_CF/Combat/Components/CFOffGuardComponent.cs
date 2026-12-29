using Robust.Shared.GameStates;

namespace Content.Shared.CF.Combat;

/// <summary>
/// The creature is off-guard to melee attacks from the creatures flanking it, or that did a moment ago.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFOffGuardComponent : Component
{
    /// <summary>Replicated so examine text and the character sheet can show the condition.</summary>
    [AutoNetworkedField]
    public bool Active;

    /// <summary>
    /// Server-only. The creatures flanking it now. Their melee Strikes get the off-guard AC penalty.
    /// </summary>
    public HashSet<EntityUid> FlankedBy = new();

    /// <summary>
    /// Server-only. Creatures whose flank has broken, and when it stops counting for them
    /// (<see cref="CFFlanking.LingerSeconds"/>).
    /// </summary>
    public Dictionary<EntityUid, TimeSpan> Lingering = new();
}
