using Content.Client.CF.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared.CF;
using Content.Shared.CF.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;

namespace Content.Client.CF.Hud;

/// <summary>
/// The frames, slots and backdrop colours of the CF HUD, from the HUD theme setting (<c>interface.theme</c>). Our own HUD
/// theme draws them with a <see cref="CFStyleThemeSkin"/>'s pictures. Any other draws plain grey boxes round its own stock
/// slot pictures. Windows have the colour theme (<see cref="WindowTheme"/>). Colours that mean something (red hit points,
/// green action diamonds, good and bad conditions) do not come from here.
/// </summary>
public static class CFHudPalette
{
    /// <summary>Our own HUD theme, a <c>uiTheme</c> and a <c>hudTheme</c> of this id.</summary>
    public const string CarpFinderTheme = "CFCarpFinderTheme";

    private static readonly Color DefaultFrame = new(32, 32, 38, 225);
    private static readonly Color DefaultBorder = new(96, 96, 104, 220);
    private static readonly Color DefaultWell = new(12, 12, 16, 230);
    private static readonly Color DefaultBackdrop = new(16, 16, 20, 170);

    private static StylesheetManager? Manager => IoCManager.Resolve<IStylesheetManager>() as StylesheetManager;

    /// <summary>The theme windows are drawn with, or null when there is none.</summary>
    public static CFStyleTheme? WindowTheme => Manager?.CurrentTheme;

    /// <summary>The theme the CF HUD is drawn with, or null when there is none.</summary>
    public static CFStyleTheme? Theme => Manager?.HudPanelTheme;

    public static CFStyleThemeSkin? Skin => Theme?.Proto.Skin;

    /// <summary>The sheet the CF HUD needs when the rest of the game screen has another, or null.</summary>
    public static Robust.Client.UserInterface.Stylesheet? OwnSheet => Manager?.HudPanelSheet;

    /// <summary>
    /// Raised when the theme changes, so a HUD panel can take its colours again.
    /// </summary>
    public static event Action? Changed
    {
        add
        {
            if (Manager is { } manager)
                manager.ThemeChanged += value;
        }
        remove
        {
            if (Manager is { } manager)
                manager.ThemeChanged -= value;
        }
    }

    /// <summary>How solid the backgrounds are, from the options.</summary>
    public static float Opacity
        => Math.Clamp(IoCManager.Resolve<IConfigurationManager>().GetCVar(CFCVars.HudOpacity), 0f, 1f);

    /// <summary>
    /// How solid a panel that lies on a window is. The window behind it is see-through already, and two layers as solid
    /// as each other would show almost nothing, so it is a lighter tint. Fully solid when the option is.
    /// </summary>
    public static float InnerOpacity => MathF.Pow(Opacity, 3f);

    /// <summary>The deck and the defenses.</summary>
    public static StyleBox Frame()
    {
        return Skin is { } skin ? Box(skin.Frame, Opacity) : Card();
    }

    /// <summary>A plain bordered panel, for something there are many of.</summary>
    public static StyleBoxFlat Card() => Card(Theme);

    /// <summary>A <see cref="Card()"/> for something in a window, in the colour theme's colours.</summary>
    public static StyleBoxFlat WindowCard() => Card(WindowTheme);

    private static StyleBoxFlat Card(CFStyleTheme? of)
    {
        var theme = of?.Proto;
        return new StyleBoxFlat
        {
            BackgroundColor = Fade((theme?.Surface ?? DefaultFrame).WithAlpha(DefaultFrame.A)),
            BorderColor = theme?.Border.WithAlpha(DefaultBorder.A) ?? DefaultBorder,
            BorderThickness = new Thickness(1),
        };
    }

    /// <summary>A small panel with room round what it holds: a condition, the name of a held item.</summary>
    public static StyleBox Small()
    {
        if (Skin?.Small is { } small)
            return Box(small, Opacity);

        var card = Card();
        card.SetContentMarginOverride(StyleBox.Margin.Horizontal, 8);
        card.SetContentMarginOverride(StyleBox.Margin.Vertical, 2);
        return card;
    }

    public static StyleBox Box(CFStyleThemeBox box, float opacity = 1f)
    {
        return CFThemeBox.Or(box, IoCManager.Resolve<IResourceCache>(), Card(), opacity);
    }

    /// <summary>A background colour, as see-through as the player wants it.</summary>
    public static Color Fade(Color color)
    {
        return color.WithAlpha(color.A * Opacity);
    }

    /// <summary>The background colour of a panel that lies on a window (<see cref="InnerOpacity"/>).</summary>
    public static Color FadeInner(Color color)
    {
        return color.WithAlpha(color.A * InnerOpacity);
    }

    /// <summary>
    /// The dark well the action diamonds sit in.
    /// </summary>
    public static Color Well => Fade(Skin?.Well ?? Theme?.Proto.Background.WithAlpha(DefaultWell.A) ?? DefaultWell);

    /// <summary>A strip behind a heading in a window.</summary>
    public static Color WindowStrip => Fade(WindowTheme?.Proto.Background.WithAlpha(DefaultWell.A) ?? DefaultWell);

    /// <summary>
    /// The see-through strip behind the conditions.
    /// </summary>
    public static Color Backdrop => Fade(Theme?.Proto.Background.WithAlpha(DefaultBackdrop.A) ?? DefaultBackdrop);
}
