// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.CF.Hud;
using Content.Client.CF.Options.UI;
using Content.Client.CF.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// A sheetlet that provides styles for the flat navigation panel and buttons used in the SectionNav control.
/// </summary>
[CFSheetlet]
public sealed class CFFlatNavSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;

        return
        [
            E<PanelContainer>()
                .Class(CFSectionNav.StyleClassNavPanel)
                .Panel(new StyleBoxFlat
                {
                    BackgroundColor = CFHudPalette.FadeInner(proto.Surface),
                    BorderColor = proto.Border,
                    BorderThickness = new Thickness(0, 0, 1, 0),
                }),

            NavButton().PseudoNormal().Box(Item(Color.Transparent, null)).Modulate(Color.White),
            NavButton().PseudoHovered().Box(Item(proto.ElementHovered, null)).Modulate(Color.White),
            NavButton().PseudoPressed().Box(Item(theme.ElementActive, theme.Accent)).Modulate(Color.White),
            NavButton().PseudoDisabled().Box(Item(Color.Transparent, null)).Modulate(Color.White),

            E<ContainerButton>()
                .Class(CFSectionNav.StyleClassNavButton)
                .ParentOf(E<Label>())
                .AlignMode(Label.AlignMode.Left),

            Swatch().PseudoNormal().Box(Frame(Color.Transparent)).Modulate(Color.White),
            Swatch().PseudoHovered().Box(Frame(proto.TextMuted)).Modulate(Color.White),
            Swatch().PseudoPressed().Box(Frame(proto.Text)).Modulate(Color.White),
        ];
    }

    private static MutableSelectorElement NavButton()
        => E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class(CFSectionNav.StyleClassNavButton);

    private static MutableSelectorElement Swatch()
        => E<ContainerButton>().Class(CFStyleThemePicker.StyleClassSwatchButton);

    private static StyleBoxFlat Frame(Color border)
        => new()
        {
            BackgroundColor = Color.Transparent,
            BorderColor = border,
            BorderThickness = new Thickness(2),
            ContentMarginLeftOverride = 3,
            ContentMarginRightOverride = 3,
            ContentMarginTopOverride = 3,
            ContentMarginBottomOverride = 3,
        };

    private static StyleBoxFlat Item(Color color, Color? marker)
        => new()
        {
            BackgroundColor = color,
            BorderColor = marker ?? Color.Transparent,
            BorderThickness = new Thickness(marker == null ? 0 : 2, 0, 0, 0),
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 12,
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 6,
        };
}
