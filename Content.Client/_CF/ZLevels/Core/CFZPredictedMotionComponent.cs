using System.Numerics;
using Robust.Shared.Timing;

namespace Content.Client.CF.ZLevels.Core;

/// <summary>
/// CarpFinder, client only: where a body this client predicts stood at the end of the last tick and of this one, so
/// its height is drawn moving between the two as the engine draws its position. The player's own body always has it.
/// </summary>
[RegisterComponent]
public sealed partial class CFZPredictedMotionComponent : Component
{
    /// <summary>The tick <see cref="ToHeight"/> and <see cref="To"/> are from.</summary>
    public GameTick Tick;

    /// <summary>Heights counted in levels from the bottom of the stack, so a level change is no jump.</summary>
    public float FromHeight;
    public float ToHeight;

    /// <summary>The height drawn this frame, within the body's own level.</summary>
    [ViewVariables]
    public float Height;

    /// <summary>World positions.</summary>
    public Vector2 From;
    public Vector2 To;

    public EntityUid Parent;

    /// <summary>It stood on its own at the end of the last tick, on a grid or the map, not in or on something.</summary>
    public bool Loose;

    /// <summary>
    /// The body went to another parent this tick (off its grid over an open tile, or to another level). The engine
    /// does not move a body between parents, so it would jump and then stand still until the next tick.
    /// </summary>
    public bool Reparented;

    /// <summary>How far from its transform the body and its camera are drawn this frame, in the world.</summary>
    [ViewVariables]
    public Vector2 Shift;
}
