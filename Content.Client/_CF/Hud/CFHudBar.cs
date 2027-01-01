using System.Numerics;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>The picture a <see cref="CFHudBar"/> has on a theme with a skin.</summary>
public enum CFHudBarKind : byte
{
    Health,
    Shield,
}

/// <summary>A horizontal bar with its value written on it, for hit points and temporary hit points.</summary>
public sealed class CFHudBar : Control
{
    private const string FontPath = "/Fonts/NotoSans/NotoSans-Bold.ttf";
    private const string Pictures = "/Textures/_CF/Interface/Pack/Bars/";
    private const float PictureScale = 2f;

    private static readonly Color Track = new(12, 12, 16, 230);
    private static readonly Color Edge = new(96, 96, 104, 220);
    private static readonly Color Outline = new(48, 24, 20);

    private readonly IResourceCache _cache;
    private readonly Font _font;
    private float _target;
    private float _shown;
    private bool _ready;
    private string _text = string.Empty;
    private StyleBoxTexture? _empty;
    private StyleBoxTexture? _full;

    public static readonly Color HealthFill = new(176, 28, 32);
    public static readonly Color TemporaryFill = new(36, 96, 196);

    public Color Fill { get; set; } = Color.Red;

    public CFHudBarKind Kind { get; set; }

    public CFHudBar()
    {
        _cache = IoCManager.Resolve<IResourceCache>();
        _font = new VectorFont(_cache.GetResource<FontResource>(FontPath), 12);
        MouseFilter = MouseFilterMode.Stop;
    }

    /// <summary>Takes the bar's pictures again, or leaves it plain.</summary>
    public void ApplyTheme()
    {
        if (CFHudPalette.Skin == null)
        {
            _empty = _full = null;
            MinHeight = 24;
            return;
        }

        var name = Kind == CFHudBarKind.Health ? "health" : "shield";
        _empty = Picture(name + "_empty");
        _full = Picture(name);
        MinHeight = _full.Texture!.Height * PictureScale;
    }

    private StyleBoxTexture Picture(string name)
    {
        var box = new StyleBoxTexture
        {
            Texture = _cache.GetTexture(Pictures + name + ".png"),
            TextureScale = new Vector2(PictureScale, PictureScale),
        };
        // The shield bar begins with a shield, which is never stretched.
        var health = Kind == CFHudBarKind.Health;
        box.SetPatchMargin(StyleBox.Margin.Left, health ? 6 : 13);
        box.SetPatchMargin(StyleBox.Margin.Top, health ? 3 : 4);
        box.SetPatchMargin(StyleBox.Margin.Right, health ? 7 : 3);
        box.SetPatchMargin(StyleBox.Margin.Bottom, health ? 3 : 4);
        return box;
    }

    /// <param name="fraction">How full, from 0 to 1.</param>
    /// <param name="text">What to write on it.</param>
    public void Set(float fraction, string text)
    {
        _target = Math.Clamp(fraction, 0f, 1f);
        _text = text;
        if (_ready)
            return;

        _shown = _target;
        _ready = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _shown += (_target - _shown) * Math.Min(1f, args.DeltaSeconds * 8f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = PixelSizeBox;
        var size = handle.GetDimensions(_font, _text, UIScale);
        if (_empty == null || _full == null)
        {
            handle.DrawRect(box, Track);
            if (_shown > 0f)
                handle.DrawRect(new UIBox2(0f, 0f, box.Width * _shown, box.Height), Fill);
            handle.DrawRect(box, Edge, filled: false);
            handle.DrawString(_font, new Vector2(6f * UIScale, (box.Height - size.Y) / 2f), _text, UIScale, Color.White);
            return;
        }

        _empty.Draw(handle, box, UIScale);
        // The ends keep their shape, so a sliver of health is still as wide as both of them.
        var ends = (_full.PatchMarginLeft + _full.PatchMarginRight) * PictureScale * UIScale;
        if (_shown > 0.005f)
            _full.Draw(handle, new UIBox2(0f, 0f, ends + (box.Width - ends) * _shown, box.Height), UIScale);

        var at = new Vector2((box.Width - size.X) / 2f, (box.Height - size.Y) / 2f);
        foreach (var way in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
            handle.DrawString(_font, at + way * UIScale, _text, UIScale, Outline);

        handle.DrawString(_font, at, _text, UIScale, Color.White);
    }
}
