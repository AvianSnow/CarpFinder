using Robust.Shared.Configuration;

namespace Content.Shared.CF;

// The theme CVars are ported from Starlight (https://github.com/ss14Starlight/space-station-14), with their names.
public sealed partial class CFCVars
{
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
    /// How opaque the lobby's cards, top bar and ready panel are, so the lobby art shows through. From Starlight.
    /// </summary>
    public static readonly CVarDef<float> LobbyOpacity =
        CVarDef.Create("ui.lobby_opacity", 0.95f, CVar.CLIENTONLY | CVar.ARCHIVE);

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
}
