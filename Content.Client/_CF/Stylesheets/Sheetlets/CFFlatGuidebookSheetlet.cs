using Content.Client.CF.Hud;
using Content.Client.Guidebook.Controls;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Controls.FancyTree;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The guidebook, which can be read with the game showing through it: its background and the rows of its list are as
/// solid as the HUD's (<c>ui.hud_opacity</c>).
/// </summary>
[CFSheetlet]
public sealed class CFFlatGuidebookSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme || CFHudPalette.Opacity is var opacity && opacity >= 1f)
            return [];

        var proto = theme.Proto;
        var background = E<GuidebookWindow>().ParentOf(E<PanelContainer>().Class(StyleClass.BackgroundPanel));
        // A frame drawn over a fill stays solid. Any other background fades whole.
        var window = proto is { Skin: not null, Window: { } decor }
            ? background.Prop(PanelContainer.StylePropertyPanel,
                CFThemeBox.Or(decor, ResCache, CFFlatBox.Bordered(CFHudPalette.Fade(proto.Background), proto.Border), opacity))
            : background.Modulate((proto.WindowBackground ?? Color.White).WithAlpha(opacity));

        return
        [
            window,
            Row(TreeItem.StyleClassEvenRow, CFHudPalette.Fade(sheet.SecondaryPalette.BackgroundLight)),
            Row(TreeItem.StyleClassOddRow, CFHudPalette.Fade(sheet.SecondaryPalette.Background)),
            // Said again, because the rows above come after stock's.
            Row(TreeItem.StyleClassSelected, sheet.PrimaryPalette.Element),
            E<ContainerButton>()
                .Identifier(TreeItem.StyleIdentifierTreeButton)
                .Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, new StyleBoxFlat(sheet.PrimaryPalette.HoveredElement)),
        ];
    }

    private static StyleRule Row(string styleClass, Color color)
    {
        return E<ContainerButton>()
            .Identifier(TreeItem.StyleIdentifierTreeButton)
            .Class(styleClass)
            .Prop(ContainerButton.StylePropertyStyleBox, new StyleBoxFlat(color));
    }
}
