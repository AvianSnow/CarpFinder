// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
// Changed for CarpFinder: the lobby opacity is a sheet rebuild too, the "Classic" migration names NanoTrasen with its real casing, and
// CurrentTheme and ThemeChanged so code that draws its own colours (the CF HUD) can follow the theme.
using Content.Shared.CF.Stylesheets;
using System.Linq;
using Content.Client.CF.Hud;
using Content.Client.CF.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Shared.CF;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Themes;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Stylesheets;

public sealed partial class StylesheetManager
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private bool _styleThemeRebuildQueued;

    private CFStyleTheme? _hudStyleTheme;

    private Stylesheet? _hudSheet;

    private static readonly ProtoId<CFStyleThemePrototype> CarpFinderColours = "Hearthwood";

    private static readonly ProtoId<CFStyleThemePrototype> StockColours = "NanoTrasen";

    /// <summary>
    /// What the CF HUD is drawn with, from the HUD theme setting. Our own HUD theme takes the colour theme's pictures when
    /// it has any, else Hearthwood's. Every other one is stock's: its own slot pictures in plain grey frames.
    /// </summary>
    public CFStyleTheme? HudPanelTheme { get; private set; }

    /// <summary>The sheet for <see cref="HudPanelTheme"/>, or null when the game screen's is the same.</summary>
    public Stylesheet? HudPanelSheet { get; private set; }

    /// <summary>
    /// The theme the main sheet was last built from, or null when there are no themes.
    /// </summary>
    public CFStyleTheme? CurrentTheme { get; private set; }

    /// <summary>
    /// The theme the game screen uses: the theme's own <c>hud</c> theme if it names one, else <see cref="CurrentTheme"/>.
    /// </summary>
    public CFStyleTheme? CurrentHudTheme => _hudStyleTheme ?? CurrentTheme;

    /// <summary>
    /// Raised after the sheets are rebuilt for a new theme or accent.
    /// </summary>
    public event Action? ThemeChanged;

    private static readonly Dictionary<string, string> RemovedStyleThemes = new()
    {
        ["Classic"] = "NanoTrasen",
    };

    private void InitializeStyleTheme()
    {
        if (RemovedStyleThemes.TryGetValue(_cfg.GetCVar(CFCVars.StyleTheme), out var replacement))
        {
            _cfg.SetCVar(CFCVars.StyleTheme, replacement);
            _cfg.SaveToFile();
        }

        SyncClassicDecorToTheme();
        _cfg.OnValueChanged(CFCVars.StyleTheme, _ =>
        {
            SyncClassicDecorToTheme();
            QueueStyleThemeRebuild();
        });
        _cfg.OnValueChanged(CFCVars.StyleClassicDecor, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.StyleAccent, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.StyleCustomAccent, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.StyleSecondaryAccent, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.StyleCustomSecondaryAccent, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.LobbyOpacity, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CFCVars.HudOpacity, _ => QueueStyleThemeRebuild());
        _cfg.OnValueChanged(CVars.InterfaceTheme, _ => QueueStyleThemeRebuild());
        _prototype.PrototypesReloaded += args =>
        {
            if (args.WasModified<CFStyleThemePrototype>())
                QueueStyleThemeRebuild();
        };
        _userInterfaceManager.OnScreenChanged += args => ApplyHudSheet(args.New);

        RebuildHudSheet();
    }

    private object ResolveStyleTheme()
    {
        if (!_prototype.TryIndex<CFStyleThemePrototype>(_cfg.GetCVar(CFCVars.StyleTheme), out var proto))
        {
            proto = _prototype.EnumeratePrototypes<CFStyleThemePrototype>().MinBy(p => p.Order);
            if (proto == null)
            {
                _hudStyleTheme = null;
                CurrentTheme = null;
                return new BaseStylesheet.NoConfig();
            }
        }

        _hudStyleTheme = proto.Hud is { } hud && _prototype.TryIndex(hud, out var hudProto)
            ? new CFStyleTheme(hudProto, ResolveAccent(hudProto), ResolveSecondaryAccent(hudProto), ResolveClassicDecor())
            : null;

        CurrentTheme = new CFStyleTheme(proto, ResolveAccent(proto), ResolveSecondaryAccent(proto), ResolveClassicDecor());
        return CurrentTheme;
    }

    private void SyncClassicDecorToTheme()
    {
        if (_cfg.GetCVar(CFCVars.StyleClassicDecorExplicit))
            return;

        if (!_prototype.TryIndex<CFStyleThemePrototype>(_cfg.GetCVar(CFCVars.StyleTheme), out var proto))
            proto = _prototype.EnumeratePrototypes<CFStyleThemePrototype>().MinBy(p => p.Order);

        if (proto == null)
            return;

        _cfg.SetCVar(CFCVars.StyleClassicDecor, proto.ClassicDecor);
    }

    private bool ResolveClassicDecor()
        => _cfg.GetCVar(CFCVars.StyleClassicDecor);

    private Color ResolveAccent(CFStyleThemePrototype proto)
    {
        if (_cfg.GetCVar(CFCVars.StyleCustomAccent)
            && Color.TryFromHex(_cfg.GetCVar(CFCVars.StyleAccent), out var custom))
            return custom;

        return proto.Accent ?? Color.FromHex(CFCVars.StyleAccent.DefaultValue);
    }

    private Color? ResolveSecondaryAccent(CFStyleThemePrototype proto)
    {
        if (_cfg.GetCVar(CFCVars.StyleCustomSecondaryAccent)
            && Color.TryFromHex(_cfg.GetCVar(CFCVars.StyleSecondaryAccent), out var custom))
            return custom;

        return proto.SecondaryAccent;
    }

    private void QueueStyleThemeRebuild()
    {
        if (_styleThemeRebuildQueued)
            return;

        _styleThemeRebuildQueued = true;
        _userInterfaceManager.DeferAction(RebuildStyleTheme);
    }

    /// <summary>
    /// Builds the main sheet again from the theme CVars and swaps it in.
    /// </summary>
    public void RebuildStyleTheme()
    {
        _styleThemeRebuildQueued = false;

        var sheet = new NanotrasenStylesheet(ResolveStyleTheme(), this);
        Stylesheets[sheet.StylesheetName] = sheet.Stylesheet;
        SheetNanotrasen = sheet.Stylesheet;
        _userInterfaceManager.Stylesheet = SheetNanotrasen;
        RebuildHudSheet();
        ThemeChanged?.Invoke();
    }

    private void RebuildHudSheet()
    {
        _hudSheet = _hudStyleTheme is { } hudTheme
            ? new NanotrasenStylesheet(hudTheme, this).Stylesheet
            : null;
        ApplyHudSheet(_userInterfaceManager.ActiveScreen);

        HudPanelTheme = ResolveHudPanelTheme();
        if (HudPanelTheme == CurrentHudTheme)
            HudPanelSheet = null;
        else if (HudPanelTheme == CurrentTheme)
            HudPanelSheet = SheetNanotrasen;
        else
            HudPanelSheet = new NanotrasenStylesheet(HudPanelTheme!, this).Stylesheet;
    }

    private CFStyleTheme? ResolveHudPanelTheme()
    {
        // An empty or unknown setting is a player who never chose one.
        var hud = _cfg.GetCVar(CVars.InterfaceTheme);
        var own = hud == CFHudPalette.CarpFinderTheme || !_prototype.HasIndex<UITheme>(hud);
        if (own && CurrentTheme?.Proto.Skin != null)
            return CurrentTheme;

        var colours = own ? CarpFinderColours : StockColours;
        if (CurrentTheme?.Proto.ID == colours.Id)
            return CurrentTheme;
        if (CurrentHudTheme?.Proto.ID == colours.Id)
            return CurrentHudTheme;

        return _prototype.TryIndex(colours, out var proto)
            ? new CFStyleTheme(proto, ResolveAccent(proto), ResolveSecondaryAccent(proto), proto.ClassicDecor)
            : CurrentHudTheme;
    }

    private void ApplyHudSheet(UIScreen? screen)
        => screen?.Stylesheet = _hudSheet;
}
