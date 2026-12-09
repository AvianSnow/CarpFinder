// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its lobby rework.
using Content.Client.CF.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// A sheetlet that applies a flat, modern style to dropdown buttons and their items.
/// </summary>
[CFSheetlet]
public sealed class CFFlatDropdownSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;
        var itemBox = CFFlatBox.Fill(Color.White)
            .WithContentMargin(StyleBox.Margin.Horizontal, 8)
            .WithContentMargin(StyleBox.Margin.Vertical, 3);

        var rules = new List<StyleRule>
        {
            E<PanelContainer>()
                .Class(CFDropdownButton.StyleClassDropdownPanel)
                .Panel(CFFlatBox.Bordered(proto.Surface, proto.Border).WithContentMargin(StyleBox.Margin.All, 2)),
            E<ContainerButton>()
                .Class(ContainerButton.StyleClassButton)
                .Class(CFDropdownButton.StyleClassDropdownItem)
                .Box(itemBox),
            E<ContainerButton>()
                .Class(CFDropdownButton.StyleClassDropdownItem)
                .ParentOf(E<Label>())
                .AlignMode(Label.AlignMode.Left),
        };

        ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules(rules,
            theme.Primary with { Element = proto.Surface },
            CFDropdownButton.StyleClassDropdownItem);

        foreach (var styleClass in new[] { CFDropdownButton.StyleClassDropdownItem, CFStyleClass.LobbyBarButton })
        {
            rules.Add(E<ContainerButton>()
                .Class(styleClass)
                .Class(StyleClass.Negative)
                .ParentOf(E<Label>())
                .FontColor(proto.Negative));
        }

        return rules.ToArray();
    }
}
