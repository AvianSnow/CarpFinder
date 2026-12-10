using System.Numerics;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CF.UserInterface.Controls;

/// <summary>
/// Keeps a window inside a small screen, such as a Steam Deck's 1280 by 800, or less at a larger UI scale.
/// </summary>
public static class CFWindowFit
{
    /// <summary>
    /// Shrinks a window that is larger than the screen to the screen's size. Call it from <c>Opened</c>.
    /// The window's minimum size has to allow it.
    /// </summary>
    public static void Fit(BaseWindow window)
    {
        if (window.Parent is not { } screen || screen.Size.X <= 0 || screen.Size.Y <= 0)
            return;

        if (float.IsNaN(window.SetWidth) || float.IsNaN(window.SetHeight))
            return;

        var fitted = Vector2.Min(window.SetSize, screen.Size);
        if (fitted != window.SetSize)
            window.SetSize = fitted;
    }
}
