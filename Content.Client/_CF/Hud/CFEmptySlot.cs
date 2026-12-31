using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Hud;

/// <summary>
/// The box of a slot with nothing in it, which fills a deck list out to a grid. The theme's slot picture, or a thin edge on
/// a theme with none.
/// </summary>
public sealed class CFEmptySlot : Control
{
    private static readonly Color PlainEdge = new(96, 96, 104, 110);

    public CFEmptySlot()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = new Vector2(CFDeckLayout.Slot, CFDeckLayout.Slot);
        AddChild(new CFSlotSkin());
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (CFHudPalette.Skin == null)
            handle.DrawRect(PixelSizeBox, PlainEdge, false);
    }
}
