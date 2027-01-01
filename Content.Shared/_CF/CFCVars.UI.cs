using Robust.Shared.Configuration;

namespace Content.Shared.CF;

// The theme CVars are ported from Starlight (https://github.com/ss14Starlight/space-station-14), with their names.
public sealed partial class CFCVars
{
    /// <summary>
    /// Which of our changes to the HUD's defaults this player has had (<c>CFHudDefaults</c>). Before 1, the layout called
    /// Default was ours, and the HUD theme did nothing anyone could see.
    /// </summary>
    public static readonly CVarDef<int> HudRevision =
        CVarDef.Create("ui.hud_revision", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The colour theme of the interface: a <c>styleTheme</c> prototype id.
    /// </summary>
    public static readonly CVarDef<string> StyleTheme =
        CVarDef.Create("ui.style_theme", "Hearthwood", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Accent colour of the interface: window titles, headings, selected tabs.
    /// </summary>
    public static readonly CVarDef<string> StyleAccent =
        CVarDef.Create("ui.style_accent", "#D4D4D8", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Use <see cref="StyleAccent"/> instead of the accent of the selected theme.
    /// </summary>
    public static readonly CVarDef<bool> StyleCustomAccent =
        CVarDef.Create("ui.style_custom_accent", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Secondary accent colour of the interface: pressed buttons, selected list items, slider fills.
    /// </summary>
    public static readonly CVarDef<string> StyleSecondaryAccent =
        CVarDef.Create("ui.style_secondary_accent", "#D4D4D8", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Use <see cref="StyleSecondaryAccent"/> instead of the secondary accent of the selected theme.
    /// </summary>
    public static readonly CVarDef<bool> StyleCustomSecondaryAccent =
        CVarDef.Create("ui.style_custom_secondary_accent", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Chamfered "classic" boxes instead of flat ones. Follows the theme until the player sets it themselves.
    /// </summary>
    public static readonly CVarDef<bool> StyleClassicDecor =
        CVarDef.Create("ui.style_classic_decor", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Set once the player changes <see cref="StyleClassicDecor"/>, so a new theme no longer changes it.
    /// </summary>
    public static readonly CVarDef<bool> StyleClassicDecorExplicit =
        CVarDef.Create("ui.style_classic_decor_explicit", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Width of the chat panel on the separated chat screen, in pixels at UI scale 1. 610 fits the top bar on one row,
    /// as wide as the chat was before this was a setting; narrower, its buttons wrap.
    /// </summary>
    public static readonly CVarDef<int> ChatSeparatedMinWidth =
        CVarDef.Create("ui.separated_chat_min_width", 610, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// How opaque the backgrounds of the game HUD and of every window are. Frames, words, icons, buttons and bars stay
    /// solid. The chat and the lobby have settings of their own, with the same default.
    /// </summary>
    public static readonly CVarDef<float> HudOpacity =
        CVarDef.Create("ui.hud_opacity", 0.85f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The side HUD layouts whose worn gear is unfolded, comma-separated.
    /// </summary>
    public static readonly CVarDef<string> HudGearOpen =
        CVarDef.Create("ui.hud_gear_open", "TwoSides", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Width of the right bar of the side HUD layouts that have one, in pixels at UI scale 1. Dragged by its left edge.
    /// </summary>
    public static readonly CVarDef<int> SideRightWidth =
        CVarDef.Create("ui.side_right_width", 440, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// How opaque the lobby's cards, top bar and ready panel are, so the lobby art shows through. From Starlight.
    /// </summary>
    public static readonly CVarDef<float> LobbyOpacity =
        CVarDef.Create("ui.lobby_opacity", 0.85f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Width of the lobby's chat column, in pixels at UI scale 1. Dragged by its left edge.
    /// </summary>
    public static readonly CVarDef<int> LobbyChatWidth =
        CVarDef.Create("ui.lobby_chat_width", 630, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The lobby chat is folded away, leaving its header and the ready panel.
    /// </summary>
    public static readonly CVarDef<bool> LobbyChatCollapsed =
        CVarDef.Create("ui.lobby_chat_collapsed", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The character editor window fills the screen when it opens.
    /// </summary>
    public static readonly CVarDef<bool> CharacterSetupMaximized =
        CVarDef.Create("ui.character_setup_maximized", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The character list is shown beside the character editor. Picking a character hides it.
    /// </summary>
    public static readonly CVarDef<bool> CharacterListShown =
        CVarDef.Create("ui.character_list_shown", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Which colour model the colour picker shows numbers for: 0 is RGB, 1 HSV, 2 HSL and 3 grayscale. From Starlight.
    /// </summary>
    public static readonly CVarDef<int> ColorPickerMode =
        CVarDef.Create("ui.color_picker_mode", 1, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The colour picker's saved colours: one hex colour per slot, separated by commas, an empty slot left empty.
    /// </summary>
    public static readonly CVarDef<string> ColorPickerSaved =
        CVarDef.Create("ui.color_picker_saved", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Airships are drawn with a hull hanging under the deck. Off, a ship is a flat deck with its wood edge.
    /// </summary>
    public static readonly CVarDef<bool> ShipHulls =
        CVarDef.Create("graphics.ship_hulls", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
