// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), the UI theme prototype.
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Stylesheets;

/// <summary>
/// A prototype that defines a style theme for the user interface.
/// </summary>
[Prototype("styleTheme")]
public sealed partial class CFStyleThemePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Sort order in the options menu.
    /// </summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Whether this theme has dark text on light surfaces.
    /// </summary>
    [DataField]
    public bool Light;

    /// <summary>
    /// Primary accent color, controlling header text.
    /// If secondaryAccent is not specified, falls back to Accent.
    /// </summary>
    [DataField]
    public Color? Accent;

    /// <summary>
    /// Border width for tooltips/context menus.
    /// </summary>
    [DataField]
    public float BorderThickness = 1f;

    /// <summary>
    /// Border width for text inputs and inset panels.
    /// </summary>
    [DataField]
    public float SecondaryBorderThickness = 1f;

    [DataField]
    public CFStyleThemeBox? Window;

    [DataField]
    public CFStyleThemeBox? Header;

    [DataField]
    public CFStyleThemeBox? Button;

    /// <summary>
    /// CarpFinder: pictures for the in-game HUD, window titles, buttons, tabs and item slots. A theme with none keeps
    /// the plain boxes.
    /// </summary>
    [DataField]
    public CFStyleThemeSkin? Skin;

    /// <summary>
    /// When true, the theme keeps the classic textured window, panel, and button borders.
    /// </summary>
    [DataField]
    public bool ClassicDecor;

    /// <summary>
    /// Theme for the in-game HUD screen, if it should differ from this one. HUD textures are dark, so light themes
    /// keep a dark HUD and only restyle windows and menus.
    /// </summary>
    [DataField]
    public ProtoId<CFStyleThemePrototype>? Hud;

    [DataField]
    public Color Background;

    [DataField]
    public Color Surface;

    /// <summary>
    /// Inspection menu background.
    /// If not specified, falls back to surface.
    /// </summary>
    [DataField]
    public Color? SurfaceInspect;

    /// <summary>
    /// Background for dark inset panels.
    /// If PanelBackgroundDark is not specified, falls back to background.
    /// </summary>
    [DataField]
    public Color? PanelBackgroundDark;

    [DataField]
    public Color SurfaceRaised;

    [DataField]
    public Color Element;

    [DataField]
    public Color ElementHovered;

    [DataField]
    public Color ElementDisabled;

    [DataField]
    public Color Border;

    [DataField]
    public Color Text;

    [DataField]
    public Color TextMuted;

    [DataField]
    public Color TextDisabled;

    /// <summary>
    /// Placeholder text color for text inputs.
    /// If textPlaceholder is not specified, falls back to TextDisabled.
    /// </summary>
    [DataField]
    public Color? TextPlaceholder;

    [DataField]
    public Color Positive;

    [DataField]
    public Color Negative;

    /// <summary>
    /// Fill color for progress bars.
    /// If not specified, derived from the positive palette.
    /// </summary>
    [DataField]
    public Color? ProgressFill;

    /// <summary>
    /// How strongly the accent tints pressed and selected elements, from 0 (no tint) to 1 (pure accent).
    /// </summary>
    [DataField]
    public float AccentTint = 0.35f;

    /// <summary>
    /// Background for FancyWindow bodies. When null, window bodies
    /// keep the shared BackgroundPanel styling.
    /// </summary>
    [DataField]
    public Color? WindowBackground;

    /// <summary>
    /// When true, display most colors directly without any further filtering.
    /// </summary>
    [DataField]
    public bool RawColors;

    /// <summary>
    /// Secondary accent color, for pressed and selected buttons.
    /// If secondaryAccent is not specified, falls back to Accent.
    /// </summary>
    [DataField]
    public Color? SecondaryAccent;

    /// <summary>
    /// Tooltip text color. If textTooltip is not specified, falls back to text.
    /// </summary>
    [DataField]
    public Color? TextTooltip;
}

[DataDefinition]
public sealed partial class CFStyleThemeBox
{
    [DataField(required: true)]
    public ResPath Texture;

    [DataField]
    public float[] Patch = [0f];

    [DataField]
    public bool Tile;

    [DataField]
    public float Scale = 1f;

    [DataField]
    public float Expand;

    [DataField]
    public float? Content;

    [DataField]
    public Color Modulate = Color.White;

    /// <summary>CarpFinder: room at the sides, when it is not the same as above and below.</summary>
    [DataField]
    public float? ContentSides;

    /// <summary>CarpFinder: a colour behind a frame whose middle is empty.</summary>
    [DataField]
    public Color? Fill;

    /// <summary>CarpFinder: how far inside the frame's edge that colour starts.</summary>
    [DataField]
    public float FillInset;
}

/// <summary>
/// CarpFinder's own part of a theme. The pictures are pieces of UI assets pack 2 (Textures/_CF/Interface/Pack).
/// </summary>
[DataDefinition]
public sealed partial class CFStyleThemeSkin
{
    /// <summary>The deck and the defenses.</summary>
    [DataField(required: true)]
    public CFStyleThemeBox Frame = default!;

    /// <summary>A condition, a tooltip, the name of what a hand holds.</summary>
    [DataField]
    public CFStyleThemeBox? Small;

    /// <summary>The words on a window's title.</summary>
    [DataField]
    public Color TitleText = Color.White;

    /// <summary>A button that is held down or switched on.</summary>
    [DataField]
    public CFStyleThemeBox? ButtonPressed;

    [DataField]
    public Color ButtonText = Color.White;

    [DataField]
    public CFStyleThemeBox? Tab;

    [DataField]
    public Color TabText = Color.White;

    [DataField]
    public CFStyleThemeBox? TabActive;

    [DataField]
    public Color TabActiveText = Color.White;

    [DataField(required: true)]
    public CFStyleThemeBox Slot = default!;

    /// <summary>Drawn over the slot in use.</summary>
    [DataField(required: true)]
    public CFStyleThemeBox Selected = default!;

    /// <summary>The colour of the picture in an empty slot.</summary>
    [DataField]
    public Color SlotGlyph = Color.White;

    /// <summary>Behind the action diamonds, which are green and grey on every theme, so it stays dark.</summary>
    [DataField]
    public Color Well = Color.FromHex("#1E1712");

    /// <summary>The numbers worth finding first, such as proficiency letters.</summary>
    [DataField]
    public Color Gold = Color.FromHex("#E0B24F");

    /// <summary>The frame of the sky picture: <c>round</c> or <c>square</c>, as the pictures are named.</summary>
    [DataField]
    public string Sky = "square";
}
