// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
namespace Content.Client.CF.Stylesheets;

/// <summary>
/// Style classes added by the themed sheet.
/// </summary>
public static class CFStyleClass
{
    /// <summary>
    /// A bordered panel set into a window, such as one card of options.
    /// </summary>
    public const string InsetPanel = "InsetPanel";

    /// <summary>
    /// The dark frame behind a sprite preview.
    /// </summary>
    public const string SpritePreview = "SpritePreview";

    /// <summary>
    /// A translucent panel over the lobby art, such as the character card or the song and art info.
    /// </summary>
    public const string LobbyCard = "LobbyCard";

    /// <summary>
    /// The bar along the top of the lobby with the server name and the menu buttons.
    /// </summary>
    public const string LobbyTopBar = "LobbyTopBar";

    /// <summary>
    /// A flat button on <see cref="LobbyTopBar"/>.
    /// </summary>
    public const string LobbyBarButton = "LobbyBarButton";

    /// <summary>
    /// The big ready button, filled with the accent colour.
    /// </summary>
    public const string LobbyReadyButton = "LobbyReadyButton";

    /// <summary>
    /// A big bordered button next to <see cref="LobbyReadyButton"/>, such as Observe.
    /// </summary>
    public const string LobbyActionButton = "LobbyActionButton";

    /// <summary>
    /// A panel with an accent edge on the left, for the ready block.
    /// </summary>
    public const string HubPanel = "HubPanel";

    /// <summary>The workbench window's anvil: cast iron in a riveted frame.</summary>
    public const string CraftStationAnvil = "CraftStationAnvil";

    /// <summary>The workbench window's tailor table: oak.</summary>
    public const string CraftStationTailor = "CraftStationTailor";

    /// <summary>The green cutting mat on the tailor table.</summary>
    public const string CraftStationMat = "CraftStationMat";

    /// <summary>A plain station: the theme's own inset panel.</summary>
    public const string CraftStationPlain = "CraftStationPlain";

    /// <summary>One material slot at a station, in a brass frame.</summary>
    public const string CraftSlot = "CraftSlot";

    /// <summary>The inspector and the bench bar: bordered panels in the theme's colours.</summary>
    public const string CraftPanel = "CraftPanel";
}

/// <summary>
/// Style properties added by the themed sheet.
/// </summary>
public static class CFStyleProperty
{
    /// <summary>
    /// The colour a button's icon and label are drawn in, per pseudo-state.
    /// </summary>
    public const string IconColor = "icon-color";
}
