using Content.Client.CF.Stylesheets;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;

namespace Content.Client.CF.Hud;

/// <summary>
/// The frame and backdrop colours of the CF HUD, from the UI theme the game screen uses. Colours that mean something
/// (red hit points, good and bad conditions, the deck's tab colours) do not come from here.
/// </summary>
public static class CFHudPalette
{
    private static readonly Color DefaultFrame = new(32, 32, 38, 225);
    private static readonly Color DefaultBorder = new(96, 96, 104, 220);
    private static readonly Color DefaultWell = new(12, 12, 16, 230);
    private static readonly Color DefaultBackdrop = new(16, 16, 20, 170);

    /// <summary>
    /// The theme the game screen is drawn with, or null when there is none.
    /// </summary>
    public static CFStyleTheme? Theme
        => IoCManager.Resolve<IStylesheetManager>() is StylesheetManager manager ? manager.CurrentHudTheme : null;

    /// <summary>
    /// Raised when the theme changes, so a HUD panel can take its colours again.
    /// </summary>
    public static event Action? Changed
    {
        add
        {
            if (IoCManager.Resolve<IStylesheetManager>() is StylesheetManager manager)
                manager.ThemeChanged += value;
        }
        remove
        {
            if (IoCManager.Resolve<IStylesheetManager>() is StylesheetManager manager)
                manager.ThemeChanged -= value;
        }
    }

    /// <summary>
    /// A bordered panel: the deck, the bar under the hit points, the Armor Class box.
    /// </summary>
    public static StyleBoxFlat Frame()
    {
        var theme = Theme?.Proto;
        return new StyleBoxFlat
        {
            BackgroundColor = theme?.Surface.WithAlpha(DefaultFrame.A) ?? DefaultFrame,
            BorderColor = theme?.Border.WithAlpha(DefaultBorder.A) ?? DefaultBorder,
            BorderThickness = new Thickness(1),
        };
    }

    /// <summary>
    /// The dark well the action diamonds sit in.
    /// </summary>
    public static Color Well => Theme?.Proto.Background.WithAlpha(DefaultWell.A) ?? DefaultWell;

    /// <summary>
    /// The see-through strip behind the conditions.
    /// </summary>
    public static Color Backdrop => Theme?.Proto.Background.WithAlpha(DefaultBackdrop.A) ?? DefaultBackdrop;
}
