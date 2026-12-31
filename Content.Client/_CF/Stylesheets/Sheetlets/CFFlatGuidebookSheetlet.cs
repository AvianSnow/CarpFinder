using Content.Client.CF.Hud;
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
/// Rows of a tree, such as the guidebook's list, let the window behind them show (<c>ui.hud_opacity</c>). The window
/// itself is <see cref="CFFlatWindowSheetlet"/>'s.
/// </summary>
[CFSheetlet]
public sealed class CFFlatGuidebookSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme == null || CFHudPalette.Opacity >= 1f)
            return [];

        return
        [
            Row(TreeItem.StyleClassEvenRow, CFHudPalette.FadeInner(sheet.SecondaryPalette.BackgroundLight)),
            Row(TreeItem.StyleClassOddRow, CFHudPalette.FadeInner(sheet.SecondaryPalette.Background)),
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
