// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Shared.CF.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

[CFSheetlet]
public sealed class CFFlatButtonSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        if (theme.ClassicDecor)
        {
            return
            [
                CButton().PseudoDisabled().ParentOf(E<Label>()).FontColor(theme.Proto.TextDisabled),
                CButton().PseudoDisabled().ParentOf(E()).ParentOf(E<Label>()).FontColor(theme.Proto.TextDisabled),
            ];
        }

        var decor = theme.Proto.Button;
        var baseBox = Box(decor, 14);
        var openLeftBox = Box(decor, 14).WithContentMargin(StyleBox.Margin.Left, 8);
        var openRightBox = Box(decor, 14).WithContentMargin(StyleBox.Margin.Right, 8);
        var squareBox = Box(decor, 8);

        var rules = new List<StyleRule>();
        if (theme.Proto.Skin is { } skin)
            AddSkin(rules, theme.Proto, skin);

        rules.AddRange([
            CButton().Box(baseBox),
            CButton().Class(StyleClass.ButtonOpenLeft).Box(openLeftBox),
            CButton().Class(StyleClass.ButtonOpenRight).Box(openRightBox),
            CButton().Class(StyleClass.ButtonOpenBoth).Box(squareBox),
            CButton().Class(StyleClass.ButtonSquare).Box(squareBox),
            CButton().Class(StyleClass.ButtonSmall).Box(CFFlatBox.Fill(Color.White)),

            CButton().PseudoDisabled().ParentOf(E<Label>()).FontColor(theme.Proto.TextDisabled),
            CButton().PseudoDisabled().ParentOf(E()).ParentOf(E<Label>()).FontColor(theme.Proto.TextDisabled),
        ]);

        return rules.ToArray();
    }

    /// <summary>
    /// CarpFinder: the skin's picture for a <see cref="Button"/>, and another while it is held down or switched on.
    /// Other clickable things (rows, menus, tabs) stay plain, or a window would be all frames.
    /// </summary>
    private void AddSkin(List<StyleRule> rules, CFStyleThemePrototype proto, CFStyleThemeSkin skin)
    {
        if (proto.Button is not { } up)
            return;

        foreach (var shape in new[] { null, StyleClass.ButtonOpenLeft, StyleClass.ButtonOpenRight, StyleClass.ButtonOpenBoth, StyleClass.ButtonSquare })
        {
            var margin = shape is StyleClass.ButtonOpenBoth or StyleClass.ButtonSquare ? 8 : 14;
            rules.Add(SkinButton().MaybeClass(shape).Box(Box(up, margin)));
            if (skin.ButtonPressed is { } down)
                rules.Add(SkinButton().MaybeClass(shape).PseudoPressed().Box(Box(down, margin)));
        }

        // The pictures have their own colours: these only light and dim them.
        Shades(rules, null, Color.White);
        Shades(rules, StyleClass.Positive, Color.FromHex("#C2E8A0"));
        Shades(rules, StyleClass.Negative, Color.FromHex("#FFA090"));

        rules.AddRange([
            SkinButton().ParentOf(E<Label>()).FontColor(skin.ButtonText),
            SkinButton().ParentOf(E()).ParentOf(E<Label>()).FontColor(skin.ButtonText),
            SkinButton().PseudoDisabled().ParentOf(E<Label>()).FontColor(skin.ButtonText.WithAlpha(0.6f)),
            SkinButton().PseudoDisabled().ParentOf(E()).ParentOf(E<Label>()).FontColor(skin.ButtonText.WithAlpha(0.6f)),
        ]);
    }

    private static void Shades(List<StyleRule> rules, string? styleClass, Color color)
    {
        rules.AddRange([
            SkinButton().MaybeClass(styleClass).PseudoNormal().Modulate(Shade(color, 0.88f)),
            SkinButton().MaybeClass(styleClass).PseudoHovered().Modulate(color),
            SkinButton().MaybeClass(styleClass).PseudoPressed().Modulate(color),
            SkinButton().MaybeClass(styleClass).PseudoDisabled().Modulate(Shade(color, 0.6f)),
        ]);
    }

    private static Color Shade(Color color, float light)
        => new(color.R * light, color.G * light, color.B * light);

    private static MutableSelectorElement SkinButton()
        => E<Button>().Class(ContainerButton.StyleClassButton);

    private StyleBox Box(CFStyleThemeBox? decor, float horizontalMargin)
        => CFThemeBox.Or(decor, ResCache, CFFlatBox.Fill(Color.White))
            .WithPadding(StyleBox.Margin.All, 1)
            .WithContentMargin(StyleBox.Margin.Vertical, 2)
            .WithContentMargin(StyleBox.Margin.Horizontal, horizontalMargin);

    private static MutableSelectorElement CButton()
        => E<ContainerButton>().Class(ContainerButton.StyleClassButton);
}
