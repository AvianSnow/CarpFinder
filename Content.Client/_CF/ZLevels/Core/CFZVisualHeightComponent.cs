namespace Content.Client.CF.ZLevels.Core;

/// <summary>
/// CarpFinder, client only: a body whose height is drawn this frame, or was last frame and needs putting back. Only
/// these are visited each frame, not every body with vertical physics.
/// </summary>
[RegisterComponent]
public sealed partial class CFZVisualHeightComponent : Component
{
    /// <summary>The height drawn, eased toward the networked one. Used as is for a body the client predicts.</summary>
    [ViewVariables]
    public float VisualPosition;

    /// <summary>The level <see cref="VisualPosition"/> is measured from, so a level change does not jump.</summary>
    [ViewVariables]
    public int VisualLevel;
}
