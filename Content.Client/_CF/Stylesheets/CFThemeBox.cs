// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Shared.CF.Stylesheets;
using System.Numerics;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client.CF.Stylesheets;

public static class CFThemeBox
{
    public static StyleBox Create(CFStyleThemeBox decor, IResourceCache resCache)
    {
        var box = new StyleBoxTexture
        {
            Texture = resCache.GetTexture(decor.Texture),
            Mode = decor.Tile ? StyleBoxTexture.StretchMode.Tile : StyleBoxTexture.StretchMode.Stretch,
            TextureScale = new Vector2(decor.Scale, decor.Scale),
            Modulate = decor.Modulate,
        };

        var patch = decor.Patch;
        if (patch.Length >= 4)
        {
            box.SetPatchMargin(StyleBox.Margin.Left, patch[0]);
            box.SetPatchMargin(StyleBox.Margin.Top, patch[1]);
            box.SetPatchMargin(StyleBox.Margin.Right, patch[2]);
            box.SetPatchMargin(StyleBox.Margin.Bottom, patch[3]);
        }
        else if (patch.Length > 0)
        {
            box.SetPatchMargin(StyleBox.Margin.All, patch[0]);
        }

        if (decor.Expand > 0)
            box.SetExpandMargin(StyleBox.Margin.All, decor.Expand);

        if (decor.Content is { } content)
            box.SetContentMarginOverride(StyleBox.Margin.All, content);

        // CarpFinder: words need more room at the sides than above.
        if (decor.ContentSides is { } sides)
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, sides);

        // CarpFinder: a frame with an empty middle, over a colour.
        if (decor.Fill is { } fill)
            return new CFFramedBox(box, fill, decor.FillInset);

        return box;
    }

    public static StyleBox Or(CFStyleThemeBox? decor, IResourceCache resCache, StyleBox fallback)
    {
        if (decor == null)
            return fallback;

        try
        {
            return Create(decor, resCache);
        }
        catch (Exception e)
        {
            Logger.GetSawmill("style").Error($"Failed to load theme texture {decor.Texture}, falling back to the flat style: {e}");
            return fallback;
        }
    }
}
