using Content.Client.CF.Stylesheets;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client.CF.Hud;

/// <summary>
/// The box behind an item slot or an action, drawn as the UI theme's skin has it. On a theme with no skin it draws
/// nothing, and the slot keeps its stock picture, which has a box of its own.
/// </summary>
public sealed class CFSlotSkin : Control
{
    private const string Glyphs = "/Textures/_CF/Interface/SlotGlyphs/";

    private StyleBox? _box;

    /// <summary>The theme changed, or the slot came on screen: dress it again.</summary>
    public event Action? Changed;

    /// <summary>Whether to draw the box now. Always, when null.</summary>
    public Func<bool>? Shown;

    public CFSlotSkin()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        CFHudPalette.Changed += Refresh;
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        CFHudPalette.Changed -= Refresh;
    }

    private void Refresh()
    {
        _box = CFHudPalette.Skin is { } skin ? CFHudPalette.Box(skin.Slot, CFHudPalette.Opacity) : null;
        Changed?.Invoke();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_box != null && Shown?.Invoke() != false)
            _box.Draw(handle, PixelSizeBox, UIScale);
    }

    /// <summary>
    /// The picture for an item slot whose stock one is <paramref name="stock"/>: with a skin, the same picture without
    /// its box, and none while the slot holds something.
    /// </summary>
    /// <param name="path">The slot's name in the HUD theme, such as <c>Slots/belt</c>.</param>
    public static void Dress(TextureRect rect, Texture? stock, string? path, bool full)
    {
        if (CFHudPalette.Skin is not { } skin)
        {
            rect.Texture = stock;
            rect.ModulateSelfOverride = null;
            return;
        }

        rect.ModulateSelfOverride = skin.SlotGlyph;
        rect.Texture = null;
        if (full || path == null || !path.StartsWith("Slots/"))
            return;

        var picture = new ResPath(Glyphs + path.Substring("Slots/".Length) + ".png");
        if (IoCManager.Resolve<IResourceManager>().ContentFileExists(picture))
            rect.Texture = IoCManager.Resolve<IResourceCache>().GetTexture(picture);
    }

    /// <summary>Marks the slot in use with the skin's corners, in place of stock's teal square.</summary>
    public static void DressHighlight(TextureRect rect, Texture? stock)
    {
        rect.RemoveAllChildren();
        rect.Texture = stock;
        if (CFHudPalette.Skin is not { } skin)
            return;

        rect.Texture = null;
        rect.AddChild(new PanelContainer
        {
            PanelOverride = CFHudPalette.Box(skin.Selected),
            MouseFilter = MouseFilterMode.Ignore,
        });
    }
}
