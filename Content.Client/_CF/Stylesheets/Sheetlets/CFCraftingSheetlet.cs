using System.Numerics;
using Content.Client.CF.Hud;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The workbench window's stations. Frames follow the theme; each station's work surface is a fixed colour,
/// because it stands for a material. Textures are used as they are: Starlight's Industrial frame for the anvil and
/// its WorldMachine frame for slots, both CC-BY-SA-3.0 (<c>_Starlight/Interface/attributions.yml</c>).
/// </summary>
[CFSheetlet]
public sealed class CFCraftingSheetlet : Sheetlet<NanotrasenStylesheet>
{
    private const string IronFrame = "/Textures/_Starlight/Interface/StyleThemes/Industrial/window.png";
    private const string BrassFrame = "/Textures/_Starlight/Interface/StyleThemes/WorldMachine/window.png";

    private static readonly Color CastIron = Color.FromHex("#2A292E");
    private static readonly Color Ember = Color.FromHex("#FF5500");
    private static readonly Color Oak = Color.FromHex("#5E3D26");
    private static readonly Color Mat = Color.FromHex("#2E5E3E");
    private static readonly Color Brass = Color.FromHex("#B88A44");

    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        if (sheet.Theme is not { } theme)
            return [];

        var proto = theme.Proto;

        var anvil = Frame(IronFrame, 12, CFFlatBox.Bordered(CastIron, Ember, 2));
        anvil.SetContentMarginOverride(StyleBox.Margin.All, 14);

        var slot = Frame(BrassFrame, 5, CFFlatBox.Bordered(proto.Background, Brass, 2));
        slot.SetContentMarginOverride(StyleBox.Margin.All, 5);

        var tailor = CFFlatBox.Bordered(Oak, proto.Border, 2);
        tailor.SetContentMarginOverride(StyleBox.Margin.All, 10);
        var mat = CFFlatBox.Bordered(Mat, Brass, 1);
        mat.SetContentMarginOverride(StyleBox.Margin.All, 8);

        var plain = CFFlatBox.Bordered(CFHudPalette.FadeInner(proto.Surface), proto.Border, 1);
        plain.SetContentMarginOverride(StyleBox.Margin.All, 8);
        var panel = CFFlatBox.Bordered(CFHudPalette.FadeInner(proto.SurfaceRaised), proto.Border, 1);
        panel.SetContentMarginOverride(StyleBox.Margin.All, 6);

        return
        [
            E<PanelContainer>().Class(CFStyleClass.CraftStationAnvil).Panel(anvil),
            E<PanelContainer>().Class(CFStyleClass.CraftStationTailor).Panel(tailor),
            E<PanelContainer>().Class(CFStyleClass.CraftStationMat).Panel(mat),
            E<PanelContainer>().Class(CFStyleClass.CraftStationPlain).Panel(plain),
            E<PanelContainer>().Class(CFStyleClass.CraftSlot).Panel(slot),
            E<PanelContainer>().Class(CFStyleClass.CraftPanel).Panel(panel),
        ];
    }

    /// <summary>A nine-slice of a texture as it is, or the flat box if it cannot be loaded.</summary>
    private StyleBox Frame(string path, float patch, StyleBox fallback)
    {
        try
        {
            var box = new StyleBoxTexture { Texture = ResCache.GetTexture(path), TextureScale = new Vector2(2, 2) };
            box.SetPatchMargin(StyleBox.Margin.All, patch);
            return box;
        }
        catch (Exception e)
        {
            Logger.GetSawmill("style").Error($"Failed to load {path}, falling back to a flat box: {e}");
            return fallback;
        }
    }
}
