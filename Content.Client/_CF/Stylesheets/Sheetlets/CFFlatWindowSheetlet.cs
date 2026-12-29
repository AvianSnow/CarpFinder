// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.CF.UserInterface.PopOut;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.CF.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;
using static Content.Client.Stylesheets.StylesheetHelpers;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

[CFSheetlet]
public sealed class CFFlatWindowSheetlet : Sheetlet<NanotrasenStylesheet>
{
    /// <summary>How far a window's contents keep from the edge of its picture frame.</summary>
    private const float FrameWidth = 8f;

    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;

        var windowFallback = CFFlatBox.BorderedOrChamfered(theme.ClassicDecor, proto.Background, proto.Border, proto.BorderThickness);
        var headerFallback = CFFlatBox.BorderedOrChamfered(theme.ClassicDecor, proto.Surface, proto.Border, 1)
            .WithContentMargin(StyleBox.Margin.Bottom, 0);

        var windowBox = UseThemeDecor(theme.ClassicDecor, proto.Window)
            ? CFThemeBox.Or(proto.Window, ResCache, windowFallback)
            : windowFallback;
        var headerBox = UseThemeDecor(theme.ClassicDecor, proto.Header)
            ? CFThemeBox.Or(proto.Header, ResCache, headerFallback)
            : headerFallback;
        var alertHeaderBox = CFFlatBox.Underlined(theme.Negative.Background, theme.Negative.Base, 1)
            .WithContentMargin(StyleBox.Margin.Bottom, 0);

        var rules = new List<StyleRule>();

        rules.Add(E().Class(DefaultWindow.StyleClassWindowPanel).Panel(windowBox));
        rules.Add(E().Class(DefaultWindow.StyleClassWindowHeader).Panel(headerBox));

        if (!theme.ClassicDecor)
        {
            rules.AddRange([
                E().Class(StyleClass.BorderedWindowPanel).Panel(windowBox),
                E().Class(StyleClass.AlertWindowHeader).Panel(alertHeaderBox),
                E<PanelContainer>().Class("WindowHeadingBackground").Panel(CFFlatBox.Fill(proto.Surface)),

                Panel(StyleClass.BackgroundPanel, BackgroundBox(proto.Background, proto.Border)),
                Panel(StyleClass.BackgroundPanelDark, BackgroundBox(proto.Surface, proto.Border)),
                Panel(StyleClass.BackgroundPanelOpenLeft, BackgroundBox(proto.Background, proto.Border)
                    .WithContentMargin(StyleBox.Margin.Left, 8)),
                Panel(StyleClass.BackgroundPanelOpenRight, BackgroundBox(proto.Background, proto.Border)
                    .WithContentMargin(StyleBox.Margin.Right, 8)),
                E<PanelContainer>().Class("BackgroundDark").Panel(CFFlatBox.Fill(proto.Background)),
            ]);
        }

        if (theme.ClassicDecor)
        {
            rules.Add(E<PanelContainer>()
                .Class("BackgroundDark")
                .Panel(CFFlatBox.Fill(sheet.SecondaryPalette.BackgroundDark)));
        }

        if (proto.WindowBackground is {} windowBackground)
        {
            rules.Add(Child()
                .Parent(E<FancyWindow>())
                .Child(E<PanelContainer>().Class(StyleClass.BackgroundPanel))
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.BaseStyleBox(sheet))
                .Modulate(windowBackground));
        }

        // CarpFinder: the character setup's panels are near black in stock, which a light page's dark words vanish on.
        if (proto.Light || proto.Skin != null)
            rules.Add(E<PanelContainer>().Class(StyleClass.PanelDeep).Panel(CFFlatBox.Fill(proto.Light ? proto.SurfaceRaised : proto.Background)));

        // CarpFinder: a skin has a picture frame, a ribbon under the title, and room for both.
        if (proto.Skin is { } skin)
        {
            rules.AddRange([
                E<DefaultWindow>().ParentOf(E<BoxContainer>()).Margin(FrameWidth),
                E<FancyWindow>().ParentOf(E<BoxContainer>()).Margin(FrameWidth),
                E<FancyWindow>().ParentOf(E<PanelContainer>().Class(StyleClass.BackgroundPanel)).Panel(windowBox),
                E<PanelContainer>().Class("WindowHeadingBackground").Panel(headerBox),
                E<Label>().Class(DefaultWindow.StyleClassWindowTitle).FontColor(skin.TitleText),
                E<Label>().Class(DefaultWindow.StyleClassWindowTitle).AlignMode(Label.AlignMode.Center),
                E<Label>().Class("FancyWindowTitle").FontColor(skin.TitleText),
                E<Label>().Class("FancyWindowTitle").AlignMode(Label.AlignMode.Center),
                .. ChromeButton(DefaultWindow.StyleClassWindowCloseButton, skin.TitleText, Color.White),
                .. ChromeButton(FancyWindow.StyleClassWindowHelpButton, skin.TitleText, Color.White),
                E<TextureButton>().Class(CFPopOutHelper.HeaderButtonStyleClass).Margin(3),
                .. ChromeButton(CFPopOutHelper.HeaderButtonStyleClass, skin.TitleText, Color.White),
                E<Label>().Class("WindowFooterText").FontColor(proto.TextMuted),
            ]);
            return [.. rules];
        }

        rules.AddRange([
            .. ChromeButton(DefaultWindow.StyleClassWindowCloseButton, proto.TextMuted, theme.Negative.Text),
            .. ChromeButton(FancyWindow.StyleClassWindowHelpButton, proto.TextMuted, proto.Text),
            // Pop out and maximize, beside the close button.
            E<TextureButton>().Class(CFPopOutHelper.HeaderButtonStyleClass).Margin(3),
            .. ChromeButton(CFPopOutHelper.HeaderButtonStyleClass, proto.TextMuted, proto.Text),

            E<Label>().Class("WindowFooterText").FontColor(proto.TextMuted),
        ]);

        return [.. rules];
    }

    private static readonly ResPath ClassicWindowBackground = new("/Textures/Interface/Nano/window_background.png");
    private static readonly ResPath ClassicWindowHeader = new("/Textures/Interface/Nano/window_header.png");

    private static bool UseThemeDecor(bool classicDecor, CFStyleThemeBox? decor)
    {
        if (classicDecor || decor == null)
            return true;

        return decor.Texture != ClassicWindowBackground && decor.Texture != ClassicWindowHeader;
    }

    private static StyleRule[] ChromeButton(string styleClass, Color normal, Color hovered)
        =>
        [
            E<TextureButton>().Class(styleClass).PseudoNormal().Modulate(normal),
            E<TextureButton>().Class(styleClass).PseudoHovered().Modulate(hovered),
            E<TextureButton>().Class(styleClass).PseudoPressed().Modulate(hovered.WithAlpha(0.7f)),
        ];

    private static StyleRule Panel(string styleClass, StyleBox box)
        => E().Class(styleClass).Prop(PanelContainer.StylePropertyPanel, box).Modulate(Color.White);

    private static StyleBoxFlat BackgroundBox(Color color, Color border)
        => CFFlatBox.Bordered(color, border)
            .WithPadding(StyleBox.Margin.All, 1)
            .WithContentMargin(StyleBox.Margin.Vertical, 2)
            .WithContentMargin(StyleBox.Margin.Horizontal, 14);
}
