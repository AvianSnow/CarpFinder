// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its lobby rework.
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Colorspace;
using Content.Client.Stylesheets.Fonts;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Shared.CF;
using Content.Shared.CF.UserInterface;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The lobby: its top bar, cards and ready panel are the theme's background at <see cref="CFCVars.LobbyOpacity"/>,
/// so the lobby art shows through them.
/// </summary>
[CFSheetlet]
public sealed class CFFlatLobbySheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;
        var opacity = IoCManager.Resolve<IConfigurationManager>().GetCVar(CFCVars.LobbyOpacity);
        var translucent = proto.Background.WithAlpha(Math.Clamp(opacity, 0f, 1f));
        var onAccent = theme.Accent.LabFromSrgb().X > 0.6f ? proto.Background : proto.Text;

        var rules = new List<StyleRule>
        {
            E<PanelContainer>().Class(CFStyleClass.LobbyTopBar).Panel(CFFlatBox.Underlined(translucent, proto.Border, 1)),
            E<PanelContainer>().Class(CFStyleClass.LobbyCard).Panel(CFFlatBox.Bordered(translucent, proto.Border)),

            E<ContainerButton>()
                .Class(CFStyleClass.LobbyReadyButton)
                .ParentOf(E<Label>())
                .FontColor(onAccent),

            E<PanelContainer>()
                .Class(CFStyleClass.HubPanel)
                .Panel(new StyleBoxFlat
                {
                    BackgroundColor = translucent,
                    BorderColor = theme.Accent,
                    BorderThickness = new Thickness(3, 1, 1, 1),
                }),
        };

        var bigBox = CFFlatBox.Fill(Color.White)
            .WithContentMargin(StyleBox.Margin.Horizontal, 16)
            .WithContentMargin(StyleBox.Margin.Vertical, 6);
        rules.AddRange([
            E<ContainerButton>()
                .Class(ContainerButton.StyleClassButton)
                .Class(CFStyleClass.LobbyBarButton)
                .Box(CFFlatBox.Fill(Color.White)
                    .WithContentMargin(StyleBox.Margin.Horizontal, 10)
                    .WithContentMargin(StyleBox.Margin.Vertical, 4)),

            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class(CFStyleClass.LobbyReadyButton).Box(bigBox),
            E<ContainerButton>()
                .Class(CFStyleClass.LobbyReadyButton)
                .ParentOf(E<Label>())
                .Font(sheet.BaseFont.GetFont(14, FontKind.Bold)),
            E<ContainerButton>()
                .Class(CFStyleClass.LobbyActionButton)
                .ParentOf(E<Label>())
                .Font(sheet.BaseFont.GetFont(14)),
        ]);

        // Top bar buttons: no fill until hovered.
        ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules(rules,
            theme.Primary with { Element = Color.Transparent },
            CFStyleClass.LobbyBarButton);

        // Observe
        Action(rules, CFStyleClass.LobbyActionButton, proto, theme, translucent);

        // Ready
        ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules(rules,
            theme.Highlight with { PressedElement = theme.Positive.Base },
            CFStyleClass.LobbyReadyButton);

        foreach (var styleClass in new[] { CFStyleClass.LobbyReadyButton, CFStyleClass.LobbyActionButton })
        {
            rules.AddRange([
                E<ContainerButton>()
                    .Class(ContainerButton.StyleClassButton)
                    .Class(styleClass)
                    .PseudoDisabled()
                    .Box(CFFlatBox.Bordered(translucent, proto.Border)
                        .WithContentMargin(StyleBox.Margin.Horizontal, 16)
                        .WithContentMargin(StyleBox.Margin.Vertical, 6))
                    .Modulate(Color.White),
                E<ContainerButton>()
                    .Class(styleClass)
                    .PseudoDisabled()
                    .ParentOf(E<Label>())
                    .FontColor(proto.TextDisabled),
            ]);
        }

        return rules.ToArray();
    }

    private static void Action(List<StyleRule> rules, string styleClass, CFStyleThemePrototype proto, CFStyleTheme theme, Color translucent)
    {
        MutableSelectorElement Button() => E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class(styleClass);
        StyleBoxFlat Box(Color color) => CFFlatBox.Bordered(color, proto.Border)
            .WithContentMargin(StyleBox.Margin.Horizontal, 16)
            .WithContentMargin(StyleBox.Margin.Vertical, 6);

        rules.AddRange([
            Button().PseudoNormal().Box(Box(translucent)).Modulate(Color.White),
            Button().PseudoHovered().Box(Box(proto.ElementHovered)).Modulate(Color.White),
            Button().PseudoPressed().Box(Box(theme.ElementActive)).Modulate(Color.White),
            Button().PseudoDisabled().Box(Box(translucent)).Modulate(Color.White),
        ]);
    }
}
