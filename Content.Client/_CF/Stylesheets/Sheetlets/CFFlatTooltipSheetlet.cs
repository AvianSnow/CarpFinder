// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

[CFSheetlet]
public sealed class CFFlatTooltipSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var tooltipText = theme.Proto.TextTooltip ?? theme.Proto.Text;
        return
        [
            .. OnLight(theme.Proto.Light),
            E<RichTextLabel>()
                .Class(StyleClass.TooltipTitle)
                .FontColor(tooltipText),
            E<RichTextLabel>()
                .Class(StyleClass.TooltipDesc)
                .FontColor(tooltipText),
            E<RichTextLabel>()
                .FontColor(tooltipText),
        ];
    }

    /// <summary>
    /// The engine writes rich text in light grey whatever the theme, and stock colours its words for dark windows. On a
    /// light theme all of it is drawn darker. Paper has its own ink, and speech has a dark bubble.
    /// </summary>
    private static StyleRule[] OnLight(bool light)
    {
        if (!light)
            return [];

        return
        [
            E<RichTextLabel>().Prop(Control.StylePropertyModulateSelf, new Color(0.45f, 0.36f, 0.31f)),
            E<RichTextLabel>().Class("PaperWrittenText").Prop(Control.StylePropertyModulateSelf, Color.White),
            E<PanelContainer>().Class("speechBox").ParentOf(E<RichTextLabel>()).Prop(Control.StylePropertyModulateSelf, Color.White),
        ];
    }
}
