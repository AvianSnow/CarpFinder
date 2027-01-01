using Content.Client.CF.Hud;
using Content.Client.UserInterface.Screens;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client.CF.UserInterface;

/// <summary>
/// Players start with the CarpFinder HUD theme and layout. Those who had the old ones called Default are moved over once:
/// that layout was ours then, and is stock's now. Whatever they pick after that stays.
/// </summary>
public static class CFHudDefaults
{
    private const int Revision = 1;
    private const string StockTheme = "SS14DefaultTheme";

    public static void Apply(IConfigurationManager cfg)
    {
        // The engine's own default is no theme at all.
        cfg.OverrideDefault(CVars.InterfaceTheme, CFHudPalette.CarpFinderTheme);

        if (cfg.GetCVar(CFCVars.HudRevision) >= Revision)
            return;

        if (cfg.GetCVar(CCVars.UILayout) == nameof(ScreenType.Default))
            cfg.SetCVar(CCVars.UILayout, nameof(ScreenType.CarpFinder));

        if (cfg.GetCVar(CVars.InterfaceTheme) is "" or StockTheme)
            cfg.SetCVar(CVars.InterfaceTheme, CFHudPalette.CarpFinderTheme);

        cfg.SetCVar(CFCVars.HudRevision, Revision);
        cfg.SaveToFile();
    }
}
