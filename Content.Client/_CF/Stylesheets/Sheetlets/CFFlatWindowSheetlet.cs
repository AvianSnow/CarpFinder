// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.CF.Hud;
using Content.Client.CF.UserInterface.PopOut;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.SheetletConfigs;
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

        // CarpFinder: every window is as see-through as the HUD (ui.hud_opacity). Frames, ribbons and buttons stay solid.
        var opacity = CFHudPalette.Opacity;
        var windowFallback = CFFlatBox.BorderedOrChamfered(theme.ClassicDecor, CFHudPalette.Fade(proto.Background), proto.Border, proto.BorderThickness);
        var headerFallback = CFFlatBox.BorderedOrChamfered(theme.ClassicDecor, CFHudPalette.FadeInner(proto.Surface), proto.Border, 1)
            .WithContentMargin(StyleBox.Margin.Bottom, 0);

        var windowBox = UseThemeDecor(theme.ClassicDecor, proto.Window)
            ? CFThemeBox.Or(proto.Window, ResCache, windowFallback, opacity)
            : windowFallback;
        var headerBox = UseThemeDecor(theme.ClassicDecor, proto.Header)
            ? CFThemeBox.Or(proto.Header, ResCache, headerFallback, proto.Skin != null ? 1f : CFHudPalette.InnerOpacity)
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
                E<PanelContainer>().Class("WindowHeadingBackground").Panel(CFFlatBox.Fill(CFHudPalette.FadeInner(proto.Surface))),

                Panel(StyleClass.BackgroundPanel, BackgroundBox(CFHudPalette.Fade(proto.Background), proto.Border)),
                Panel(StyleClass.BackgroundPanelDark, BackgroundBox(CFHudPalette.FadeInner(proto.Surface), proto.Border)),
                Panel(StyleClass.BackgroundPanelOpenLeft, BackgroundBox(CFHudPalette.FadeInner(proto.Background), proto.Border)
                    .WithContentMargin(StyleBox.Margin.Left, 8)),
                Panel(StyleClass.BackgroundPanelOpenRight, BackgroundBox(CFHudPalette.FadeInner(proto.Background), proto.Border)
                    .WithContentMargin(StyleBox.Margin.Right, 8)),
                E<PanelContainer>().Class("BackgroundDark").Panel(CFFlatBox.Fill(CFHudPalette.FadeInner(proto.Background))),
            ]);
        }

        if (theme.ClassicDecor)
        {
            // CarpFinder: classic panels are a white picture under a colour, so it is the colour that fades.
            rules.AddRange([
                E<PanelContainer>()
                    .Class("BackgroundDark")
                    .Panel(CFFlatBox.Fill(CFHudPalette.FadeInner(sheet.SecondaryPalette.BackgroundDark))),
                E().Class(StyleClass.BackgroundPanel).Modulate(CFHudPalette.Fade(sheet.SecondaryPalette.Background)),
                E().Class(StyleClass.BackgroundPanelDark).Modulate(CFHudPalette.FadeInner(sheet.SecondaryPalette.BackgroundDark)),
                E().Class(StyleClass.BackgroundPanelOpenLeft).Modulate(CFHudPalette.FadeInner(sheet.SecondaryPalette.Background)),
                E().Class(StyleClass.BackgroundPanelOpenRight).Modulate(CFHudPalette.FadeInner(sheet.SecondaryPalette.Background)),
            ]);
        }

        if (proto.WindowBackground is {} windowBackground)
        {
            rules.Add(Child()
                .Parent(E<FancyWindow>())
                .Child(E<PanelContainer>().Class(StyleClass.BackgroundPanel))
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.BaseStyleBox(sheet))
                .Modulate(CFHudPalette.Fade(windowBackground)));
        }

        // CarpFinder: the character setup's panels are near black in stock, which a light page's dark words vanish on.
        IPanelConfig panels = sheet;
        var deep = proto.Light ? proto.SurfaceRaised : proto.Skin != null ? proto.Background : panels.DeepPanelBackgroundColor;
        rules.AddRange([
            Inner(StyleClass.PanelDeep, deep),
            Inner(StyleClass.Panel, sheet.SecondaryPalette.Background),
            Inner(StyleClass.PanelLight, sheet.SecondaryPalette.BackgroundLight),
            Inner(StyleClass.PanelDark, sheet.SecondaryPalette.BackgroundDark),
            Inner(StyleClass.PanelInsetDark, sheet.SecondaryPalette.BackgroundDark, sheet.PrimaryPalette.Background),
            Inner(StyleClass.PanelInsetDeep, panels.DeepPanelBackgroundColor, panels.DeepPanelBorderColor),
            // The desktop shows nothing useful through a window of its own.
            E<PanelContainer>().Class(CFPopOutHelper.BackgroundStyleClass).Panel(CFFlatBox.Fill(proto.Background)),
        ]);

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

    /// <summary>A plain panel on a window, with stock's 2 pixel border when it has one.</summary>
    private static StyleRule Inner(string styleClass, Color color, Color? border = null)
        => E<PanelContainer>().Class(styleClass).Panel(border is { } edge
            ? CFFlatBox.Bordered(CFHudPalette.FadeInner(color), edge, 2)
            : CFFlatBox.Fill(CFHudPalette.FadeInner(color)));

    private static StyleRule Panel(string styleClass, StyleBox box)
        => E().Class(styleClass).Prop(PanelContainer.StylePropertyPanel, box).Modulate(Color.White);

    private static StyleBoxFlat BackgroundBox(Color color, Color border)
        => CFFlatBox.Bordered(color, border)
            .WithPadding(StyleBox.Margin.All, 1)
            .WithContentMargin(StyleBox.Margin.Vertical, 2)
            .WithContentMargin(StyleBox.Margin.Horizontal, 14);
}
