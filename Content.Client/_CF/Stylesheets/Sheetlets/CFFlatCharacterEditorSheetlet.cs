// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), the marking cards of its character editor.
using Content.Client.CF.Lobby.UI.Body;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The marking and body sprite cards of the Body tab in the character editor.
/// </summary>
[CFSheetlet]
public sealed class CFFlatCharacterEditorSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;

        static MutableSelectorElement Card() => E<ContainerButton>().Class(CFMarkingCard.StyleClassCard);

        return
        [
            Card().PseudoNormal().Box(CFFlatBox.Bordered(proto.Surface, proto.Border)).Modulate(Color.White),
            Card().PseudoHovered().Box(CFFlatBox.Bordered(proto.ElementHovered, proto.Border)).Modulate(Color.White),
            Card().PseudoPressed().Box(CFFlatBox.Bordered(theme.ElementActive, proto.Border)).Modulate(Color.White),
            Card().PseudoDisabled().Box(CFFlatBox.Bordered(proto.Surface, proto.Border)).Modulate(Color.White.WithAlpha(0.45f)),

            Card().Class(CFMarkingCard.StyleClassPicked).PseudoNormal().Box(CFFlatBox.Bordered(proto.Surface, theme.Accent, 2)),
            Card().Class(CFMarkingCard.StyleClassPicked).PseudoHovered().Box(CFFlatBox.Bordered(proto.ElementHovered, theme.Accent, 2)),
            Card().Class(CFMarkingCard.StyleClassPicked).PseudoPressed().Box(CFFlatBox.Bordered(theme.ElementActive, theme.Accent, 2)),

            Card().Class(CFMarkingCard.StyleClassDragged).Modulate(Color.White.WithAlpha(0.5f)),
            Card().Class(CFMarkingCard.StyleClassDropTarget).Box(CFFlatBox.Bordered(theme.ElementActive, theme.Accent, 3)),

            E<ContainerButton>()
                .Class(CFMarkingCard.StyleClassRemove)
                .Box(CFFlatBox.Fill(Color.White).WithContentMargin(StyleBox.Margin.Horizontal, 3).WithContentMargin(StyleBox.Margin.Vertical, 0)),
            E<ContainerButton>().Class(CFMarkingCard.StyleClassRemove).PseudoNormal().Modulate(proto.Background.WithAlpha(0.8f)),
            E<ContainerButton>().Class(CFMarkingCard.StyleClassRemove).PseudoHovered().Modulate(proto.Negative),
            E<ContainerButton>().Class(CFMarkingCard.StyleClassRemove).PseudoPressed().Modulate(proto.Negative),
        ];
    }
}
