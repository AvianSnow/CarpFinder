// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.CF.Hud;
using Content.Client.ContextMenu.UI;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The right-click context menu. It opens over the game but lives in the popup root, so it follows the main theme.
/// </summary>
[CFSheetlet]
public sealed class CFFlatContextMenuSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;

        if (theme.ClassicDecor)
        {
            var menuFrame = CFFlatBox.Bordered(CFHudPalette.Fade(proto.Surface), proto.Border, proto.BorderThickness)
                .WithContentMargin(StyleBox.Margin.All, ContextMenuElement.ElementMargin);
            var rules = new List<StyleRule>
            {
                E<PanelContainer>()
                    .Class(ContextMenuPopup.StyleClassContextMenuPopup)
                    .Panel(menuFrame),
            };

            var buttonPalette = new ColorPalette(
                Base: proto.Surface,
                LightnessShift: 0f,
                ChromaShift: 0f,
                Element: Color.FromHex("#1119"),
                HoveredElement: proto.ElementHovered,
                PressedElement: theme.ElementActive,
                DisabledElement: proto.ElementDisabled,
                Background: proto.Surface,
                BackgroundLight: proto.SurfaceRaised,
                BackgroundDark: proto.Background,
                Text: proto.Text,
                TextDark: proto.TextMuted);

            ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules<ContextMenuElement>(rules,
                buttonPalette,
                ContextMenuElement.StyleClassContextMenuButton);

            return rules.ToArray();
        }

        var flatButtonPalette = theme.Primary with { Element = CFHudPalette.FadeInner(proto.Surface) };

        var flatRules = new List<StyleRule>
        {
            E<PanelContainer>()
                .Class(ContextMenuPopup.StyleClassContextMenuPopup)
                .Panel(CFFlatBox.Bordered(CFHudPalette.Fade(proto.Surface), proto.Border, proto.BorderThickness)
                    .WithContentMargin(StyleBox.Margin.All, ContextMenuElement.ElementMargin)),
        };

        ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules<ContextMenuElement>(flatRules,
            flatButtonPalette,
            ContextMenuElement.StyleClassContextMenuButton);

        return flatRules.ToArray();
    }
}
