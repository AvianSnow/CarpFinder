// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Fonts;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// A sheetlet that applies a flat, modern style to the HUD, including menu buttons and chat controls.
/// </summary>
[CFSheetlet]
public sealed class CFFlatHudSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;
        var menuButtonBox = CFFlatBox.Fill(Color.White).WithPadding(StyleBox.Margin.All, 1);
        var chatButtonBox = CFFlatBox.Fill(Color.White)
            .WithContentMargin(StyleBox.Margin.Horizontal, 6)
            .WithContentMargin(StyleBox.Margin.Vertical, 2);

        var rules = new List<StyleRule>
        {
            // Menu bar
            E<MenuButton>().Box(menuButtonBox),
            E<MenuButton>().Class(StyleClass.ButtonSquare).Box(menuButtonBox),
            E<MenuButton>().Class(StyleClass.ButtonOpenLeft).Box(menuButtonBox),
            E<MenuButton>().Class(StyleClass.ButtonOpenRight).Box(menuButtonBox),
            E<MenuButton>().Class(StyleClass.ButtonOpenBoth).Box(menuButtonBox),
            E<Label>()
                .Class(MenuButton.StyleClassLabelTopButton)
                .Font(sheet.BaseFont.GetFont(9, FontKind.Bold)),

            // Chat
            E().Class(SeparatedChatGameScreen.StyleClassChatContainer).Panel(CFFlatBox.Fill(proto.Surface)),
        };

        if (theme.ClassicDecor)
        {
            var chatRow = (proto.WindowBackground ?? proto.Background).WithAlpha(221f / 255f);
            rules.Add(E<PanelContainer>()
                .Class(ChatInputBox.StyleClassChatPanel)
                .Panel(CFFlatBox.Fill(chatRow)));
        }
        else
        {
            rules.AddRange([
                E<ChatInputBox>().Class(ChatInputBox.StyleClassChatPanel).Panel(new StyleBoxEmpty()),
                E<PanelContainer>().Class(ChatInputBox.StyleClassChatPanel).Panel(CFFlatBox.Fill(proto.Background)),
                E<LineEdit>()
                    .Class(ChatInputBox.StyleClassChatLineEdit)
                    .Prop(LineEdit.StylePropertyStyleBox, CFFlatBox.Bordered(proto.Surface, proto.Border)
                        .WithContentMargin(StyleBox.Margin.Horizontal, 6)
                        .WithContentMargin(StyleBox.Margin.Vertical, 3)),
                E<ContainerButton>().Class(ChatInputBox.StyleClassChatFilterOptionButton).Box(chatButtonBox),
                E<ContainerButton>().Class(ChannelSelectorItemButton.StyleClassChatSelectorOptionButton).Box(chatButtonBox),
            ]);
        }

        IconColors<MenuButton>(rules, theme);
        IconColors<ChannelFilterButton>(rules, theme);

        return rules.ToArray();
    }

    private static void IconColors<T>(List<StyleRule> rules, CFStyleTheme theme) where T : Control
        => rules.AddRange([
            E<T>().PseudoNormal().Prop(CFStyleProperty.IconColor, theme.Proto.TextMuted),
            E<T>().PseudoHovered().Prop(CFStyleProperty.IconColor, theme.Proto.Text),
            E<T>().PseudoPressed().Prop(CFStyleProperty.IconColor, theme.Accent),
            E<T>().PseudoDisabled().Prop(CFStyleProperty.IconColor, theme.Proto.TextDisabled),
        ]);
}
