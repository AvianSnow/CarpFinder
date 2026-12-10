// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its colour picker.
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.CF.UserInterface.ColorPicker;

internal static class CFColorPickerStyles
{
    public static readonly Color DefaultBorder = new(0, 0, 0, 0.5f);

    public static StyleBoxFlat Border(Color? border = null, int thickness = 1) => new()
    {
        BackgroundColor = Color.Transparent,
        BorderColor = border ?? DefaultBorder,
        BorderThickness = new Thickness(thickness),
    };

    public static StyleBoxFlat Filled(Color background, Color? border = null, int thickness = 1) => new()
    {
        BackgroundColor = background,
        BorderColor = border ?? DefaultBorder,
        BorderThickness = new Thickness(thickness),
    };

    public static void BorderOverlay(Control parent)
    {
        var border = new PanelContainer
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            PanelOverride = Border(),
        };
        LayoutContainer.SetAnchorPreset(border, LayoutContainer.LayoutPreset.Wide);
        parent.AddChild(border);
    }
}

/// <summary>
/// The gradients are drawn into small textures: the sandbox leaves no cheaper way.
/// </summary>
internal static class CFColorPickerTextures
{
    public const int GradientSize = 64;
    public const int HueHeight = 256;

    private const float DisallowedTint = 0.25f;

    /// <summary>
    /// Saturation left to right and value top to bottom, for one hue. Colours that are not allowed are darkened.
    /// </summary>
    public static Texture SaturationValue(float hue, Func<Color, bool>? allowed)
    {
        var hueColor = Color.FromHsv(new Vector4(hue, 1f, 1f, 1f));

        using var image = new Image<Rgba32>(GradientSize, GradientSize);
        for (var y = 0; y < GradientSize; y++)
        {
            var v = 1f - y / (float)(GradientSize - 1);
            for (var x = 0; x < GradientSize; x++)
            {
                var s = x / (float)(GradientSize - 1);
                var r = (1f - s + s * hueColor.R) * v;
                var g = (1f - s + s * hueColor.G) * v;
                var b = (1f - s + s * hueColor.B) * v;
                image[x, y] = Masked(new Color(r, g, b), allowed);
            }
        }

        return Texture.LoadFromImage(image, "cf-color-picker-sv");
    }

    public static Texture Hue(Func<Color, bool>? allowed)
    {
        using var image = new Image<Rgba32>(1, HueHeight);
        for (var y = 0; y < HueHeight; y++)
        {
            var hue = y / (float)(HueHeight - 1);
            image[0, y] = Masked(Color.FromHsv(new Vector4(hue, 1f, 1f, 1f)), allowed);
        }

        return Texture.LoadFromImage(image, "cf-color-picker-hue");
    }

    private static Rgba32 Masked(Color color, Func<Color, bool>? allowed)
    {
        var tint = allowed != null && !allowed(color) ? DisallowedTint : 1f;
        return new Rgba32(color.R * tint, color.G * tint, color.B * tint, 1f);
    }
}

/// <summary>
/// Something the mouse drags a marker over.
/// </summary>
internal abstract class CFColorPickerSlider : LayoutContainer
{
    protected readonly CFColorPicker Picker;
    private bool _grabbed;

    protected CFColorPickerSlider(CFColorPicker picker)
    {
        Picker = picker;
        MouseFilter = MouseFilterMode.Stop;
    }

    protected abstract void HandleAt(Vector2 relative);

    protected override void Resized()
    {
        base.Resized();
        Picker.SyncMarkers();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _grabbed = true;
        HandleAt(args.RelativePosition);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _grabbed = false;
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_grabbed)
            HandleAt(args.RelativePosition);
    }
}

/// <summary>
/// The square: saturation across, value down.
/// </summary>
internal sealed class CFSaturationValueBox : CFColorPickerSlider
{
    private readonly TextureRect _gradient;
    private readonly Control _marker;
    private float _hue = -1f;

    public CFSaturationValueBox(CFColorPicker picker) : base(picker)
    {
        _gradient = new TextureRect
        {
            Stretch = TextureRect.StretchMode.Scale,
            MouseFilter = MouseFilterMode.Ignore,
        };
        SetAnchorPreset(_gradient, LayoutPreset.Wide);
        AddChild(_gradient);

        CFColorPickerStyles.BorderOverlay(this);

        var outer = new PanelContainer
        {
            MinSize = new Vector2(12, 12),
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = CFColorPickerStyles.Border(Color.Black, thickness: 2),
        };
        var inner = new PanelContainer
        {
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = CFColorPickerStyles.Border(Color.White),
        };
        SetAnchorPreset(inner, LayoutPreset.Wide);
        outer.AddChild(inner);

        _marker = outer;
        AddChild(_marker);
    }

    /// <summary>
    /// Draws the gradient again at the next update, after what is allowed changed.
    /// </summary>
    public void Invalidate() => _hue = -1f;

    public void UpdateFor(float hue, float saturation, float value)
    {
        if (MathF.Abs(hue - _hue) > 0.0001f)
        {
            _hue = hue;
            _gradient.Texture = CFColorPickerTextures.SaturationValue(hue, Picker.AllowedPredicate);
        }

        SetPosition(_marker, new Vector2(saturation * Width - 6f, (1f - value) * Height - 6f));
    }

    protected override void HandleAt(Vector2 relative)
    {
        var s = Width > 0 ? Math.Clamp(relative.X / Width, 0f, 1f) : 0f;
        var v = Height > 0 ? 1f - Math.Clamp(relative.Y / Height, 0f, 1f) : 0f;
        Picker.SetSaturationValue(s, v);
    }
}

/// <summary>
/// The rainbow strip beside the square.
/// </summary>
internal sealed class CFHueBar : CFColorPickerSlider
{
    private readonly TextureRect _gradient;
    private readonly Control _marker;

    public CFHueBar(CFColorPicker picker, int width) : base(picker)
    {
        _gradient = new TextureRect
        {
            Texture = CFColorPickerTextures.Hue(Picker.AllowedPredicate),
            Stretch = TextureRect.StretchMode.Scale,
            MouseFilter = MouseFilterMode.Ignore,
        };
        SetAnchorPreset(_gradient, LayoutPreset.Wide);
        AddChild(_gradient);

        CFColorPickerStyles.BorderOverlay(this);

        _marker = new PanelContainer
        {
            MinSize = new Vector2(width + 4, 4),
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = CFColorPickerStyles.Filled(Color.White, Color.Black),
        };
        AddChild(_marker);
    }

    public void RefreshTexture() => _gradient.Texture = CFColorPickerTextures.Hue(Picker.AllowedPredicate);

    public void UpdateFor(float hue)
    {
        SetPosition(_marker, new Vector2(-2f, hue * Height - 2f));
    }

    protected override void HandleAt(Vector2 relative)
    {
        Picker.SetHue(Height > 0 ? Math.Clamp(relative.Y / Height, 0f, 1f) : 0f);
    }
}

/// <summary>
/// One slot of the saved colours grid. Click an empty one to save the picker's colour there, a filled one to
/// use its colour, and right-click a filled one to empty it.
/// </summary>
internal sealed class CFColorSwatch : PanelContainer
{
    private static readonly Color EmptyColor = new(0.15f, 0.15f, 0.15f);

    private readonly CFColorPicker _picker;
    private readonly int _slot;
    private Color? _color;
    private bool _allowed = true;

    public CFColorSwatch(CFColorPicker picker, int slot)
    {
        _picker = picker;
        _slot = slot;
        MinSize = new Vector2(18, 18);
        MouseFilter = MouseFilterMode.Stop;
        Set(null, true);
    }

    public void Set(Color? color, bool allowed)
    {
        _color = color;
        _allowed = allowed;

        if (color is not { } saved)
        {
            PanelOverride = CFColorPickerStyles.Filled(EmptyColor, new Color(0, 0, 0, 0.6f));
            ToolTip = Loc.GetString("cf-color-picker-empty-slot");
            return;
        }

        var shown = allowed ? saved : new Color(saved.R * 0.35f, saved.G * 0.35f, saved.B * 0.35f, 0.6f);
        PanelOverride = CFColorPickerStyles.Filled(shown, new Color(0, 0, 0, 0.6f));
        ToolTip = Loc.GetString(allowed ? "cf-color-picker-saved-slot" : "cf-color-picker-unavailable",
            ("hex", saved.ToHexNoAlpha()));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick)
        {
            if (_color is not { } saved)
                _picker.SaveTo(_slot);
            else if (_allowed)
                _picker.Use(saved);

            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick && _color != null)
        {
            _picker.ClearSlot(_slot);
            args.Handle();
        }
    }
}
